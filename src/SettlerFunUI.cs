using System;
using System.Collections.Generic;
using System.Linq;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ValheimNpcCompanions
{
    // Deliberately discoverable only through the host shortcut; never adds hover text.
    internal static class SettlerFunUI
    {
        private const float Width = 660, Height = 534;
        private static GameObject panel;
        private static Quartermaster target;
        private static Dropdown players;
        private static InputField phrase;
        private static Text status;
        private static readonly List<long> playerIds = new List<long>();
        private static readonly List<Button> actions = new List<Button>();
        private static long selectedPlayer;
        private static int generation, sceneHandle;
        private static bool blocked, busy;
        private static float requestedAt;
        private static Vector2 lastBounds;
        internal static bool IsOpen { get { return blocked; } }

        private static bool Eligible(Quartermaster npc)
        {
            var local = Player.m_localPlayer;
            if (!ZNet.instance || !ZNet.instance.IsServer() || !local || local.IsDead() ||
                !npc || RecruitmentService.IsVisitor(npc) || string.IsNullOrEmpty(npc.Id) ||
                Vector3.Distance(local.transform.position, npc.transform.position) > 8f) return false;
            var character = npc.GetComponent<Character>();
            return !character || !character.IsDead();
        }

        internal static void Open(Quartermaster npc)
        {
            if (!Eligible(npc) || GUIManager.CustomGUIFront == null) return;
            SettlementUI.Close(); QuartermasterUI.Close(); RecruitmentUI.Close(); ChestStorageUI.Close(); NpcEquipment.CloseActive(); Close();
            if (OtherMenu()) return;
            try {
                target = npc; blocked = true; sceneHandle = SceneManager.GetActiveScene().handle;
                GUIManager.BlockInput(true);
                panel = GUIManager.Instance.CreateWoodpanel(GUIManager.CustomGUIFront.transform,
                    new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, Width, Height, false);
                panel.name = "SettlerFun"; lastBounds = Vector2.zero;
                UiWidgets.Label(panel.transform, "Settler antics", 24, 20, 500, 36, 26);
                UiWidgets.Label(panel.transform, npc.DisplayName, 24, 60, 600, 30, 18);
                UiWidgets.Button(panel.transform, "Close", 526, 22, 108, 34, Close);
                UiWidgets.Line(panel.transform, 24, 100, 612);
                UiWidgets.Label(panel.transform, "Choose a player", 24, 116, 400, 26);
                var go = GUIManager.Instance.CreateDropDown(panel.transform, UiWidgets.TopLeft, UiWidgets.TopLeft,
                    Vector2.zero, 17, 446, 40);
                UiWidgets.Place(go, 24, 150, 446, 40); players = go.GetComponent<Dropdown>();
                players.onValueChanged.AddListener(index => {
                    selectedPlayer = index >= 0 && index < playerIds.Count ? playerIds[index] : 0;
                });
                actions.Add(UiWidgets.Button(panel.transform, "Refresh players", 482, 150, 152, 40, RefreshPlayers));
                UiWidgets.Label(panel.transform, "What should they say?", 24, 208, 500, 26);
                phrase = UiWidgets.Field(panel.transform, "", "Your phrase (up to 120 characters)", 24, 242, 610, 42);
                phrase.characterLimit = 120; phrase.lineType = InputField.LineType.SingleLine;
                actions.Add(UiWidgets.Button(panel.transform, "Follow & say", 24, 302, 190, 42, () => Request("follow")));
                actions.Add(UiWidgets.Button(panel.transform, "Say phrase", 226, 302, 190, 42, () => Request("say")));
                actions.Add(UiWidgets.Button(panel.transform, "Stop & resume", 428, 302, 206, 42, () => Request("stop")));
                actions.Add(UiWidgets.Button(panel.transform, "Dance (8 seconds)", 24, 356, 292, 42, () => Request("dance")));
                actions.Add(UiWidgets.Button(panel.transform, "Cheer", 328, 356, 306, 42, () => Request("cheer")));
                UiWidgets.Label(panel.transform, "Follow act lasts 60 seconds; normal orders or defense interrupt it.", 24, 418, 610, 42, 16);
                status = UiWidgets.Label(panel.transform, "Stop & resume ends antics and resumes storage. A home must be set.", 24, 474, 610, 42, 16);
                RefreshPlayers(); Fit();
            } catch (Exception ex) {
                Close();
                if (Player.m_localPlayer) Player.m_localPlayer.Message(MessageHud.MessageType.Center, "Cannot open settler antics: " + ex.Message);
            }
        }

        private static void RefreshPlayers()
        {
            if (!players || busy) return;
            var all = Player.GetAllPlayers().Where(p => p && !p.IsDead() && p.GetPlayerID() != 0)
                .GroupBy(p => p.GetPlayerID()).Select(g => g.First())
                .OrderBy(p => p.GetPlayerName(), StringComparer.OrdinalIgnoreCase).ToList();
            var local = Player.m_localPlayer;
            if (local && local.GetPlayerID() != 0 && !all.Any(p => p.GetPlayerID() == local.GetPlayerID())) all.Add(local);
            playerIds.Clear(); playerIds.AddRange(all.Select(p => p.GetPlayerID()));
            if (!playerIds.Contains(selectedPlayer)) selectedPlayer = local && playerIds.Contains(local.GetPlayerID())
                ? local.GetPlayerID() : playerIds.FirstOrDefault();
            players.ClearOptions();
            players.AddOptions(all.Count == 0 ? new List<string> { "No players available" } : all.Select(p => {
                var name = p.GetPlayerName();
                return name + (p == local ? " (you)" : "") +
                    (all.Count(other => other.GetPlayerName() == name) > 1 ? " • " + (all.IndexOf(p) + 1) : "");
            }).ToList());
            players.SetValueWithoutNotify(Math.Max(0, playerIds.IndexOf(selectedPlayer)));
            UiWidgets.RoomyDropdown(players); players.interactable = all.Count > 0;
        }

        private static void Request(string action)
        {
            if (busy || !Eligible(target)) return;
            if (action == "follow" &&
                !Player.GetAllPlayers().Any(p => p && p.GetPlayerID() == selectedPlayer && !p.IsDead())) {
                Notice("That player is unavailable. Refresh players and choose an available player."); return;
            }
            string text = phrase ? phrase.text.Trim() : "";
            text = new string(text.Where(c => !char.IsControl(c)).Take(120).ToArray());
            if ((action == "follow" || action == "say") && string.IsNullOrWhiteSpace(text)) {
                Notice("Enter a phrase first."); return;
            }
            int token = ++generation; var npc = target;
            Busy(true); requestedAt = Time.unscaledTime; Notice("Asking the settler…");
            try {
                QuartermasterNetwork.RequestFun(npc, action, selectedPlayer, text, reply => {
                    if (token != generation || !blocked || target != npc) return;
                    Busy(false);
                    if (reply == null || !string.IsNullOrEmpty(reply.Error)) {
                        Notice(reply == null ? "No reply. Try again." : reply.Error); return;
                    }
                    Notice(action == "follow" ? "Following the chosen player and saying your phrase." :
                        action == "say" ? "Phrase delivered." : action == "stop" ? "Antics stopped; returning to storage work." :
                        action == "dance" ? "Dance started." : "Cheer started.");
                });
            } catch (Exception ex) {
                if (token == generation && blocked) { Busy(false); Notice(ex.Message); }
            }
        }

        private static void Notice(string value) { if (status) status.text = value; }
        private static void Busy(bool value)
        {
            busy = value;
            foreach (var button in actions) if (button) button.interactable = !value;
            if (players) players.interactable = !value && playerIds.Count > 0;
            if (phrase) phrase.interactable = !value;
        }

        private static bool OtherMenu()
        {
            return QuartermasterUI.IsOpen || RecruitmentUI.IsOpen || Menu.IsVisible() || Console.IsVisible() ||
                (Chat.instance && Chat.instance.HasFocus()) || (InventoryGui.instance && InventoryGui.IsVisible());
        }

        internal static void Tick()
        {
            if (!blocked) return;
            if (!panel || !Eligible(target) || SceneManager.GetActiveScene().handle != sceneHandle || OtherMenu() ||
                (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)) { Close(); return; }
            if (busy && Time.unscaledTime - requestedAt > 15f) {
                ++generation; Busy(false); Notice("Request timed out. Check the settler before trying again.");
            }
            Fit();
        }

        private static void Fit()
        {
            if (!panel || GUIManager.CustomGUIFront == null) return;
            var parent = GUIManager.CustomGUIFront.GetComponent<RectTransform>();
            if (!parent || parent.rect.size == lastBounds) return;
            lastBounds = parent.rect.size;
            panel.transform.localScale = Vector3.one * Math.Min(1f,
                Math.Min(Math.Max(1, lastBounds.x - 32) / Width, Math.Max(1, lastBounds.y - 32) / Height));
        }

        internal static void Close()
        {
            ++generation; busy = false; target = null;
            if (players) players.Hide();
            if (panel) { panel.SetActive(false); UnityEngine.Object.Destroy(panel); }
            panel = null; players = null; phrase = null; status = null; playerIds.Clear(); actions.Clear();
            if (blocked) { blocked = false; GUIManager.BlockInput(false); }
        }
    }
}

