using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using Jotunn.Managers;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
namespace ValheimNpcCompanions
{
    internal static class SettlementUI
    {
        private const float Width = 1000, Height = 650;
        private const int PageSize = 5;
        private static GameObject panel, rows, details;
        private static Text notice, count;
        private static UiWidgets.ListView problemList;
        private static string problemSettler;
        private static List<SettlementEntry> entries = new List<SettlementEntry>();
        private static string selected, search = "";
        private static bool blocked, pending, attentionOnly;
        private static int epoch, scene, network, page, chestPage;
        private static float nextRequest, receivedAt;
        private static ConfigEntry<Key> shortcut;
        private static ZDOMan world;
        internal static bool IsOpen { get { return blocked; } }
        internal static void Configure(ConfigFile config)
        { shortcut = config.Bind("Interface", "SettlementOverviewKey", Key.F7, "Open the read-only settlement overview outside other menus."); }
        // Jotunn patches TextInput.IsVisible to true while OUR input block is held.
        // It is an opening guard only; observing it after Open would immediately close us.
        private static bool OtherMenu()
        {
            return QuartermasterUI.IsOpen || RecruitmentUI.IsOpen || SettlerFunUI.IsOpen || Menu.IsVisible() || Console.IsVisible() ||
                (Chat.instance && Chat.instance.HasFocus()) || (InventoryGui.instance && InventoryGui.IsVisible()) ||
                (Minimap.instance && Minimap.IsOpen()) || SettlementRules.BlockedByTextInput(blocked, TextInput.instance && TextInput.IsVisible());
        }
        internal static void Open()
        {
            if (blocked) { Close(); return; }
            if (!Player.m_localPlayer || Player.m_localPlayer.IsDead() || ZDOMan.instance == null || GUIManager.CustomGUIFront == null || OtherMenu()) return;
            try {
                world = ZDOMan.instance; scene = SceneManager.GetActiveScene().handle; network = QuartermasterNetwork.Generation;
                blocked = true; GUIManager.BlockInput(true); epoch++; entries.Clear(); selected = null; page = chestPage = 0;
                search = ""; attentionOnly = false; receivedAt = 0; nextRequest = 0;
                panel = GUIManager.Instance.CreateWoodpanel(GUIManager.CustomGUIFront.transform, new Vector2(.5f,.5f), new Vector2(.5f,.5f), Vector2.zero, Width, Height, false);
                panel.name = "SettlementOverview";
                UiWidgets.Label(panel.transform, "SETTLEMENT", 24, 18, 800, 36, 25);
                UiWidgets.Button(panel.transform, "X", 934, 18, 42, 34, Close);
                UiWidgets.Label(panel.transform, "Live reports • Viewing this panel does not pause work", 24, 58, 940, 26, 16);
                var field = UiWidgets.Field(panel.transform, "", "Search settlers…", 24, 96, 360, 34);
                field.onValueChanged.AddListener(value => { search = value; page = 0; Draw(); });
                UiWidgets.CheckRow(panel.transform, "Needs attention", false, 406, 94, 260, 38, value => { attentionOnly = value; page = 0; Draw(); });
                count = UiWidgets.Label(panel.transform, "", 24, 144, 940, 26, 16);
                rows = UiWidgets.Box(panel.transform, "Settlers", 24, 180, 420, 375);
                details = UiWidgets.Box(panel.transform, "Details", 466, 180, 510, 375);
                UiWidgets.Line(panel.transform, 24, 568, 952);
                notice = UiWidgets.Label(panel.transform, "Requesting reports from the host…", 24, 582, 940, 24, 15);
                UiWidgets.Button(panel.transform, "Previous", 24, 610, 110, 30, () => { page = Math.Max(0, page - 1); Draw(); });
                UiWidgets.Button(panel.transform, "Next", 144, 610, 110, 30, () => { page++; Draw(); });
                UiWidgets.Button(panel.transform, "Close", 806, 610, 170, 30, Close);
                Draw(); Fit();
            } catch (Exception ex) { Close(); Plugin.Log.LogError("Settlement overview: " + ex); }
        }
        internal static void Tick()
        {
            var keyboard = Keyboard.current;
            if (shortcut != null && shortcut.Value != Key.None && keyboard != null && keyboard[shortcut.Value].wasPressedThisFrame) {
                if (blocked) Close(); else Open(); return;
            }
            if (!blocked) return;
            if (!panel || !Player.m_localPlayer || Player.m_localPlayer.IsDead() || world != ZDOMan.instance ||
                network != QuartermasterNetwork.Generation || scene != SceneManager.GetActiveScene().handle || OtherMenu()) { Close(); return; }
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) { Close(); return; }
            Fit();
            if (receivedAt > 0 && Time.realtimeSinceStartup - receivedAt > 15f) {
                entries.Clear(); selected = null; receivedAt = 0; Draw(); notice.text = "Reports expired. Reconnecting to the host…";
            }
            if (pending || Time.realtimeSinceStartup < nextRequest) return;
            pending = true; nextRequest = Time.realtimeSinceStartup + 3f; int token = epoch;
            QuartermasterNetwork.Request(new QuartermasterMessage { Kind = "settlement_status" }, reply => {
                if (!blocked || token != epoch) return;
                pending = false;
                if (reply.Error != null) { notice.text = "Report unavailable: " + reply.Error; return; }
                try {
                    var snapshot = JsonConvert.DeserializeObject<List<SettlementEntry>>(reply.Data ?? "");
                    if (snapshot == null || snapshot.Any(e => !SettlementRules.Valid(e))) { notice.text = "Invalid report; retrying…"; return; }
                    entries = snapshot.GroupBy(e => e.Id).Select(g => g.First()).ToList(); receivedAt = Time.realtimeSinceStartup;
                    notice.text = "Updated just now • Distant settlers show their last reported state • F7 / Esc closes"; Draw();
                } catch (Exception) { notice.text = "Report could not be read; retrying…"; }
            });
        }
        private static void Draw()
        {
            if (!panel) return;
            float problemScroll = problemList != null && problemList.Scroll ? problemList.Scroll.verticalNormalizedPosition : 1;
            UiWidgets.Clear(rows.transform); UiWidgets.Clear(details.transform);
            var visible = SettlementRules.Order(entries, search, attentionOnly);
            page = Math.Min(Math.Max(0, page), Math.Max(0, (visible.Count - 1) / PageSize));
            count.text = entries.Count + " settlers • " + entries.Count(SettlementRules.NeedsAttention) + " need attention • Page " + (page + 1) + "/" + Math.Max(1, (visible.Count + PageSize - 1) / PageSize);
            if (visible.Count == 0) UiWidgets.Label(rows.transform, receivedAt > 0 ? "No settlers match this view." : "Waiting for settler reports…", 0, 12, 408, 70, 18);
            if (!visible.Any(e => e.Id == selected)) { selected = visible.FirstOrDefault()?.Id; chestPage = 0; }
            int row = 0;
            foreach (var entry in visible.Skip(page * PageSize).Take(PageSize)) {
                var current = entry; float y = row++ * 74;
                UiWidgets.Button(rows.transform, (selected == entry.Id ? "▶ " : "") + entry.Name + (SettlementRules.NeedsAttention(entry) ? " • !" : ""), 0, y, 402, 32,
                    () => { selected = current.Id; chestPage = 0; Draw(); });
                UiWidgets.Label(rows.transform, entry.Activity, 8, y + 36, 394, 32, 15);
            }
            var chosen = entries.FirstOrDefault(e => e.Id == selected); if (chosen == null) return;
            UiWidgets.Label(details.transform, chosen.Name, 0, 0, 330, 32, 22);
            UiWidgets.Button(details.transform, "Locate settler", 342, 0, 166, 32, () => Locate(chosen.Name, chosen.X, chosen.Y, chosen.Z));
            var report = "Health: " + chosen.Health.ToString("0") + "/" + chosen.MaxHealth.ToString("0") + "\nFood: " + chosen.Food + "\nCargo: " + chosen.Cargo;
            UiWidgets.Label(details.transform, report, 0, 42, 508, 110, 17);
            var problems = (!chosen.HasHome ? "Set a home in settler management.\n" : "") + chosen.Problems;
            if (problems.Length == 0) { UiWidgets.Label(details.transform, "No storage problems reported.", 0, 160, 508, 94, 16); problemList = null; }
            else {
                var lines = problems.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                problemList = new UiWidgets.ListView(details.transform, "Problems", 0, 160, 508, 94, 100);
                problemList.Set(lines.Length, (row, index, width) => UiWidgets.Label(row, lines[index], 4, 4, width - 8, 92, 16));
                if (problemSettler == chosen.Id) problemList.Scroll.verticalNormalizedPosition = problemScroll;
            }
            problemSettler = chosen.Id;
            var chests = chosen.Chests.OrderByDescending(c => c.Related).ThenBy(c => c.Name).ToList();
            chestPage = Math.Min(Math.Max(0, chestPage), Math.Max(0, (chests.Count - 1) / 2));
            UiWidgets.Label(details.transform, "Assigned chests • ! marks a name mentioned in the report", 0, 262, 508, 22, 14);
            int i = 0;
            foreach (var chest in chests.Skip(chestPage * 2).Take(2)) {
                var current = chest;
                var button = UiWidgets.Button(details.transform, (chest.Related ? "! " : "") + chest.Name + (chest.Missing ? " • unavailable" : " • Locate"), 0, 288 + i++ * 36, 508, 32,
                    () => Locate(current.Name, current.X, current.Y, current.Z, current.Id));
                button.interactable = !chest.Missing;
            }
            if (chests.Count > 2) {
                UiWidgets.Button(details.transform, "‹ Chests", 0, 360, 116, 26, () => { chestPage = Math.Max(0, chestPage - 1); Draw(); });
                UiWidgets.Button(details.transform, "Chests ›", 126, 360, 116, 26, () => { chestPage++; Draw(); });
            }
        }
        private static Minimap.PinData locator;
        private static Minimap locatorMap;
        private static float locateUntil;
        internal static void TickLocator()
        {
            if (locator != null && (!Player.m_localPlayer || Minimap.instance != locatorMap || Time.realtimeSinceStartup >= locateUntil)) ClearLocator();
        }
        private static void ClearLocator()
        { if (locatorMap && locator != null) locatorMap.RemovePin(locator); locator = null; locatorMap = null; }
        private static void Locate(string name, float x, float y, float z, string chestId = null)
        {
            if (!Minimap.instance) return;
            var worker = Character.GetAllCharacters().Select(c => c ? c.GetComponent<Quartermaster>() : null).FirstOrDefault(q => q && q.GetComponent<ZNetView>() && q.GetComponent<ZNetView>().IsValid() && q.GetComponent<ZNetView>().GetZDO().m_uid.ToString() == selected);
            if (chestId != null && worker) worker.HighlightChest(chestId);
            var pos = new Vector3(x, y, z);
            if (chestId == null && worker) pos = worker.transform.position;
            Close(); ClearLocator(); locatorMap = Minimap.instance;
            locator = locatorMap.AddPin(pos, Minimap.PinType.Icon3, "Locate · " + SettlementRules.Plain(name, 64), false, false);
            locateUntil = Time.realtimeSinceStartup + 20f; locatorMap.ShowPointOnMap(pos);
        }
        private static void Fit()
        {
            var parent = GUIManager.CustomGUIFront ? GUIManager.CustomGUIFront.GetComponent<RectTransform>() : null;
            if (!panel || !parent) return;
            panel.transform.localScale = Vector3.one * Mathf.Min(1, Mathf.Min(Mathf.Max(1, parent.rect.width - 32) / Width, Mathf.Max(1, parent.rect.height - 32) / Height));
        }
        internal static void Close()
        {
            epoch++; pending = false;
            if (panel) { panel.SetActive(false); UnityEngine.Object.Destroy(panel); }
            panel = rows = details = null; problemList = null; problemSettler = null; entries.Clear(); selected = null; world = null;
            if (blocked) { GUIManager.BlockInput(false); blocked = false; }
        }
        internal static void Shutdown() { Close(); ClearLocator(); }
    }
}




