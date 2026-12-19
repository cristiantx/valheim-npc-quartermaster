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
    // Config, global chest names and guard orders are sent only by Save.
    public static class QuartermasterUI
    {
        private enum Behaviour { Sorting, Paused, Defend }
        private sealed class PickerItem { internal string Id, Name; internal ItemCategory Category; internal Sprite Icon; }
        private sealed class NpcChoice { internal string Id, Label; internal Quartermaster Npc; }
        private static GameObject panel, ruleBody, footer;
        private static Quartermaster target;
        private static QuartermasterConfig draft;
        private static QuartermasterConfig savedDraft;
        private static Quartermaster setupNpc;
        private static string savedNpcName;
        private static string editorError;
        private static Behaviour savedBehaviour;
        private static Container openedChest;
        private static string chestOnly, originalAssignment, selectedId, pendingRebindId, itemSearch = "", chestSearch = "";
        private static bool acquiring, saving, blocked, editorHeld, nearbyTab, equipmentOpen;
        private const string SharedChoice = "@shared-source";
        private static bool savedSharedSource;
        private static int sourceRevision;
        private static bool SharedChosen { get { return chosenNpc >= 0 && chosenNpc < choices.Count && choices[chosenNpc].Id == SharedChoice; } }
        private static int generation, sceneHandle, chosenNpc;
        private static float openedAt, refreshedAt, panelWidth, panelHeight;
        private static Vector2 lastBounds;
        private static InputField nameInput, chestNameInput, radiusInput;
        private static InputField activeChestNameInput;
        private static string activeChestNameId, initialChestName;
        private static Dropdown npcDropdown, seedDropdown;
        private static Button roleButton;
        private static Text status, home, notice, chestCount, itemCount, choiceHint;
        private static UiWidgets.ListView chestList, itemList;
        private static readonly List<PickerItem> catalog = new List<PickerItem>();
        private static readonly List<NpcChoice> choices = new List<NpcChoice>();
        private static readonly Dictionary<string, string> stagedNames = new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly HashSet<string> editedRuleIds = new HashSet<string>(StringComparer.Ordinal);
        private static readonly List<Button> behaviourButtons = new List<Button>();
        private static List<ChestOption> chestOptions = new List<ChestOption>();
        private static readonly Dictionary<Selectable, bool> enabledBeforeSave = new Dictionary<Selectable, bool>();
        private static Behaviour behaviour;
        public static bool IsOpen { get { return blocked; } }

        public static void Open(Quartermaster npc, string chest = null)
        {
            SettlementUI.Close(); SettlerFunUI.Close();
            if (npc && RecruitmentService.IsVisitor(npc)) { RecruitmentUI.OpenVisitor(npc); return; }
            RecruitmentUI.Close();
            if (!string.IsNullOrEmpty(chest)) { var container = WorldAccess.Chest(chest); if (container) OpenChest(container); return; }
            NpcEquipment.CloseActive(); ChestStorageUI.Close(); Close();
            if (!npc || GUIManager.CustomGUIFront == null) return;
            if (npc.Id == "") { ShowMessage("Settler identity is syncing with the host. Try again shortly."); return; }
            try {
                StartSession(); target = npc;
                if (npc.HasJournal && ZNet.instance && ZNet.instance.LocalPlayerIsAdminOrHost()) {
                    BuildTransferRecovery(npc);
                    return;
                }
                Acquire(npc, () => { behaviour = npc.Guarding ? Behaviour.Defend : draft.Enabled ? Behaviour.Sorting : Behaviour.Paused; savedBehaviour = behaviour; BuildFull(); NpcSpeech.ExplainSetup(npc); });
            } catch (Exception ex) { ShowMessage("Cannot open quartermaster: " + ex.Message); Close(); }
        }

        public static void OpenChest(Container current)
        {
            SettlementUI.Close(); SettlerFunUI.Close();
            RecruitmentUI.Close();
            NpcEquipment.CloseActive(); ChestStorageUI.Close(); Close();
            string reason;
            if (!current || !Player.m_localPlayer || GUIManager.CustomGUIFront == null ||
                !WorldAccess.Eligible(current, Player.m_localPlayer.GetPlayerID(), out reason)) return;
            try {
                var persistentId = WorldAccess.Key(current);
                if (persistentId == "") { ShowMessage("Chest identity is syncing with the host. Try again shortly."); return; }
                StartSession(); openedChest = current; chestOnly = persistentId; selectedId = chestOnly;
                WorldAccess.RefreshAssignments(true);
                originalAssignment = WorldAccess.AssignedNpc(chestOnly);
                // Do not mistake an unresolved persisted NPC marker for an unassigned chest.
                var chestData = WorldAccess.Data(chestOnly);
                savedSharedSource = chestData != null && chestData.GetBool(WorldAccess.SharedSourceKey, false);
                sourceRevision = chestData == null ? 0 : chestData.GetInt(WorldAccess.SourceRevisionKey, 0);
                var marker = chestData == null ? "" : chestData.GetString(WorldAccess.AssignmentKey, "");
                if (originalAssignment == "" && WorldAccess.IsPersistentKey(marker) && WorldAccess.Data(marker) == null) originalAssignment = marker;
                var assignedData = WorldAccess.Data(originalAssignment);
                if (assignedData == null && !WorldAccess.IsPersistentKey(originalAssignment)) originalAssignment = "";
                if (assignedData != null && !WorldAccess.IsNpc(assignedData)) originalAssignment = "";
                LoadChoices(); BuildChest();
                if (chosenNpc > 0 && choices[chosenNpc].Npc) SelectNpc(chosenNpc);
            } catch (Exception ex) { ShowMessage("Cannot open chest storage: " + ex.Message); Close(); }
        }
        private static void StartSession()
        {
            editedRuleIds.Clear();
            blocked = true; GUIManager.BlockInput(true); sceneHandle = SceneManager.GetActiveScene().handle;
            itemSearch = chestSearch = ""; selectedId = pendingRebindId = null; nearbyTab = false;
            openedAt = Time.unscaledTime; refreshedAt = -100;
            try { LoadCatalog(); } catch { Close(); throw; }
        }
        private static void Acquire(Quartermaster npc, Action ready)
        {
            editedRuleIds.Clear();
            target = npc; acquiring = true; editorHeld = false; editorError = null; openedAt = Time.unscaledTime;
            int token = ++generation; if (npcDropdown) npcDropdown.interactable = false;
            try {
                npc.BeginEdit((ok, message) => {
                    if (token != generation || target != npc || !blocked) return; // Runtime token cancellation handles late replies.
                    acquiring = false;
                    if (!ok) {
                        editorError = string.IsNullOrEmpty(message) ? "Editing request failed. Try again." : message;
                        target = null; editorHeld = false; draft = null;
                        if (chestOnly == null) { ShowMessage(message); Close(); }
                        else { if (npcDropdown) npcDropdown.interactable = true; DrawRules(); SetNotice(message); }
                        return;
                    }
                    try {
                        editorHeld = true; draft = Copy(npc.ReadEditConfig()); savedDraft = Copy(draft); savedNpcName = npc.DisplayName;
                        if (chestOnly != null && chosenNpc > 0 && !draft.Chests.Any(c => c.Id == chestOnly))
                            draft.Chests.Add(RestoredChestRule(chestOnly));
                        if (npcDropdown) npcDropdown.interactable = true;
                        ready();
                    } catch (Exception ex) { ShowMessage("Cannot open editor: " + ex.Message); Close(); }
                }, chestOnly);
            } catch (Exception ex) { ShowMessage(ex.Message); Close(); }
        }
        public static void Close()
        {
            ++generation;
            if (equipmentOpen) { equipmentOpen = false; NpcEquipment.CloseActive(); }
            var previous = target; target = null;
            acquiring = saving = editorHeld = false; draft = savedDraft = null; openedChest = null; setupNpc = null; savedNpcName = editorError = null;
            chestOnly = originalAssignment = selectedId = pendingRebindId = null;
            if (panel) { panel.SetActive(false); UnityEngine.Object.Destroy(panel); }
            panel = ruleBody = footer = null; npcDropdown = seedDropdown = null; roleButton = null; radiusInput = chestNameInput = nameInput = null;
            activeChestNameInput = null; activeChestNameId = initialChestName = null;
            status = home = notice = chestCount = itemCount = choiceHint = null;
            chestList = itemList = null; choices.Clear(); stagedNames.Clear(); editedRuleIds.Clear(); behaviourButtons.Clear(); enabledBeforeSave.Clear();
            try { if (previous) previous.ReleaseEdit(); }
            finally { if (blocked) { GUIManager.BlockInput(false); blocked = false; } }
        }
        public static void Shutdown() { Close(); }
        public static void Tick()
        {
            if (!blocked) return;
            if (SceneManager.GetActiveScene().handle != sceneHandle || !Player.m_localPlayer || Player.m_localPlayer.IsDead() ||
                ((editorHeld || acquiring || chestOnly == null) && !target) || (!acquiring && !panel)) { Close(); return; }
            if (target) { var actor = target.GetComponent<Character>(); if (actor && actor.IsDead()) { Close(); return; } }
            if (chestOnly != null) {
                if (!openedChest || Vector3.Distance(openedChest.transform.position, Player.m_localPlayer.transform.position) > 8f) { Close(); return; }
            } else if (Vector3.Distance(target.transform.position, Player.m_localPlayer.transform.position) > 8f) { Close(); return; }
            if (equipmentOpen) return; // Native inventory handles Escape and input until it closes.
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) {
                Close();
                return;
            }
            if (acquiring && Time.unscaledTime - openedAt > 12f) { ShowMessage("Editor request timed out. Please reopen."); Close(); return; }
            Fit();
            if (panel && Time.unscaledTime - refreshedAt >= 1f) {
                refreshedAt = Time.unscaledTime;
                if (status) status.text = target ? "Cargo: " + target.CargoSummary + "\n" + target.StatusText + (string.IsNullOrEmpty(target.ProblemText) ? "" : " • " + target.ProblemText) : "";
            }
        }
        private static void NewPanel(string name, float width, float height)
        {
            panelWidth = width; panelHeight = height;
            panel = GUIManager.Instance.CreateWoodpanel(GUIManager.CustomGUIFront.transform,
                new Vector2(.5f,.5f), new Vector2(.5f,.5f), Vector2.zero, width, height, false);
            panel.name = name; lastBounds = Vector2.zero; Fit();
        }
        private static void Fit()
        {
            if (!panel || GUIManager.CustomGUIFront == null) return;
            var parent = GUIManager.CustomGUIFront.GetComponent<RectTransform>();
            if (!parent) return; var bounds = parent.rect.size;
            if (bounds == lastBounds) return; lastBounds = bounds;
            float scale = Math.Min(1f, Math.Min(Math.Max(1, bounds.x - 32) / panelWidth, Math.Max(1, bounds.y - 32) / panelHeight));
            panel.transform.localScale = Vector3.one * scale;
        }
        private static void BuildTransferRecovery(Quartermaster npc)
        {
            NewPanel("QuartermasterTransferRecovery", 540, 230);
            UiWidgets.Label(panel.transform, "Transfer recovery", 25, 20, 490, 36, 26);
            UiWidgets.Label(panel.transform, "Clear a stale transfer record only if the server can verify it. The settler's cargo and chest contents are kept intact.",
                25, 68, 490, 64, 17);
            notice = UiWidgets.Label(panel.transform, "", 25, 135, 490, 34, 16);
            Button recover = null;
            recover = B(panel.transform, "Recover Transfer", 25, 175, 230, 34, () => {
                recover.interactable = false;
                SetNotice("Checking saved transfer…");
                var session = generation;
                QuartermasterNetwork.RequestTransferRepair(npc.Id, reply => {
                    if (session != generation || target != npc) return;
                    SetNotice(reply.Error ?? "Transfer record cleared. Reopen to manage the settler.");
                    recover.interactable = reply.Error != null;
                });
            });
            B(panel.transform, "Close", 365, 175, 150, 34, Close);
        }
        private static void BuildFull()
        {
            NewPanel("QuartermasterManagement", 1040, 820);
            VikingSilhouette.Create(panel.transform, 24, 22, 72);
            float nameX = 112;
            nameInput = UiWidgets.Field(panel.transform, target.DisplayName, "Quartermaster name", nameX, 20, 650, 36);
            nameInput.onValueChanged.AddListener(value => PendingNotice());
            roleButton = B(panel.transform, "", nameX, 64, 168, 30, () => {
                draft.Role = draft.Role == SettlerRole.Sorter ? SettlerRole.Farmer : SettlerRole.Sorter;
                RefreshFarmControls(); DrawBehaviour(); PendingNotice();
            });
            var seedObject = GUIManager.Instance.CreateDropDown(panel.transform, UiWidgets.TopLeft, UiWidgets.TopLeft, Vector2.zero, 16, 472, 30);
            UiWidgets.Place(seedObject, 286, 64, 472, 30);
            seedDropdown = seedObject.GetComponent<Dropdown>();
            seedDropdown.onValueChanged.AddListener(value => {
                if (saving || value < 0 || value >= seedChoices.Count) return;
                draft.SeedChest = seedChoices[value];
                if (draft.SeedChest != "") target.HighlightChest(draft.SeedChest);
                DrawChests(); PendingNotice();
            });
            B(panel.transform, "Inventory & care", 770, 64, 244, 30, OpenEquipment);
            B(panel.transform, "X", 972, 20, 42, 36, Close);
            UiWidgets.Line(panel.transform, 24, 106, 992);
            UiWidgets.Label(panel.transform, "Behaviour", 24, 121, 122, 30, 20);
            behaviourButtons.Add(B(panel.transform, "", 150, 117, 164, 36, () => SetBehaviour(Behaviour.Sorting)));
            behaviourButtons.Add(B(panel.transform, "", 326, 117, 150, 36, () => SetBehaviour(Behaviour.Paused)));
            behaviourButtons.Add(B(panel.transform, "", 488, 117, 188, 36, () => SetBehaviour(Behaviour.Defend)));
            UiWidgets.Label(panel.transform, "Editing pauses work. Save applies your changes.", 150, 158, 526, 24, 16);
            status = UiWidgets.Label(panel.transform, "", 700, 115, 312, 72, 16);
            var homeBanner = UiWidgets.Box(panel.transform, "HomeSetup", 24, 188, 766, 44).AddComponent<Image>();
            homeBanner.color = new Color(.10f, .07f, .04f, .48f); homeBanner.raycastTarget = false;
            home = UiWidgets.Label(panel.transform, "", 24, 194, 360, 36, 19);
            UiWidgets.Label(panel.transform, "Radius (m)", 400, 194, 118, 32, 18);
            radiusInput = UiWidgets.Field(panel.transform, draft.WorkRadius.ToString("0", System.Globalization.CultureInfo.InvariantCulture), "30", 520, 194, 90, 32);
            radiusInput.contentType = InputField.ContentType.IntegerNumber; radiusInput.characterLimit = 3;
            radiusInput.interactable = !target.Guarding;
            UiWidgets.Label(panel.transform, "10–200 m", 624, 194, 150, 32, 16);
            radiusInput.onValueChanged.AddListener(value => {
                int radius;
                if (!int.TryParse(value, out radius) || radius < 10 || radius > 200) { SetNotice("Home radius must be 10–200 metres."); return; }
                draft.WorkRadius = radius; UpdateHome(); RefreshChests(); DrawRules(); PendingNotice();
            });
            var setHome = B(panel.transform, "Set home here", 808, 190, 206, 38, () => {
                var p = target.transform.position; draft.HasHome = true; draft.HomeX = p.x; draft.HomeY = p.y; draft.HomeZ = p.z; UpdateHome(); DrawBehaviour(); RefreshChests(); DrawRules();
                SetNotice("Home selected. Click Save changes to make it permanent.");
            });
            setHome.interactable = !target.Guarding;
            UiWidgets.Line(panel.transform, 24, 238, 992);
            UiWidgets.Label(panel.transform, "Chests", 24, 252, 250, 30, 21);
            B(panel.transform, "Refresh", 296, 250, 108, 30, RefreshChests);
            var search = UiWidgets.Field(panel.transform, "", "Search chests…", 24, 288, 380, 32); search.characterLimit = 80;
            search.onValueChanged.AddListener(value => { chestSearch = value; DrawChests(); });
            B(panel.transform, "Assigned", 24, 332, 184, 32, () => { nearbyTab = false; DrawChests(); });
            B(panel.transform, "Nearby", 220, 332, 184, 32, () => { nearbyTab = true; DrawChests(); });
            chestList = new UiWidgets.ListView(panel.transform, "Chests", 24, 376, 380, 328, 64);
            chestCount = UiWidgets.Label(panel.transform, "", 24, 710, 380, 24, 14);
            ruleBody = UiWidgets.Box(panel.transform, "SelectedChestRules", 442, 250, 574, 482);
            Footer(false); UpdateHome(); DrawBehaviour(); RefreshChests();
            selectedId = draft.Chests.Count > 0 ? draft.Chests[0].Id : null; DrawRules(); refreshedAt = -100;
        }
        private static void BuildChest()
        {
            NewPanel("ChestStorageManagement", 660, 820);
            UiWidgets.Label(panel.transform, "CHEST STORAGE", 24, 20, 540, 38, 24);
            B(panel.transform, "X", 594, 20, 42, 36, Close);
            UiWidgets.Label(panel.transform, "Name", 24, 78, 140, 32, 18);
            chestNameInput = UiWidgets.Field(panel.transform, WorldAccess.ChestName(chestOnly), "Chest name", 168, 74, 468, 34);
            activeChestNameInput = chestNameInput; activeChestNameId = chestOnly; initialChestName = chestNameInput.text;
            var editedChest = chestOnly;
            chestNameInput.onValueChanged.AddListener(value => { if (blocked && !saving) { stagedNames[editedChest] = value; PendingNotice(); } });
            VikingSilhouette.Create(panel.transform, 24, 123, 28);
            UiWidgets.Label(panel.transform, "Used by", 58, 124, 108, 32, 15);
            var go = GUIManager.Instance.CreateDropDown(panel.transform, UiWidgets.TopLeft, UiWidgets.TopLeft, Vector2.zero, 17, 468, 36);
            UiWidgets.Place(go, 168, 120, 468, 36); npcDropdown = go.GetComponent<Dropdown>();
            npcDropdown.ClearOptions(); npcDropdown.AddOptions(choices.Select(c => c.Label).ToList());
            UiWidgets.RoomyDropdown(npcDropdown);
            npcDropdown.SetValueWithoutNotify(chosenNpc);
            if (WorldAccess.IsSeedSupply(chestOnly)) npcDropdown.interactable = false;
            npcDropdown.onValueChanged.AddListener(SelectNpc);
            choiceHint = UiWidgets.Label(panel.transform,
                WorldAccess.IsSeedSupply(chestOnly) ? "Seed supply • linked from settler management." :
                originalAssignment != "" && WorldAccess.Data(originalAssignment) == null ? "Assigned settler unavailable. Its assignment is retained; reassignment is locked." :
                originalAssignment != "" ? "To switch settlers or make it shared, choose Unassigned and Save first." : "Choose Shared source / dump for any settler, or one quartermaster for private rules.",
                24, 166, 612, 42, 16);
            UiWidgets.Line(panel.transform, 24, 216, 612);
            ruleBody = UiWidgets.Box(panel.transform, "ChestRules", 24, 230, 612, 446);
            status = UiWidgets.Label(panel.transform, "", 24, 688, 612, 44, 14);
            Footer(true); DrawRules(); refreshedAt = -100;
        }
        private static void Footer(bool chest)
        {
            float width = chest ? 612 : 992;
            footer = UiWidgets.Box(panel.transform, "EditorFooter", 24, panelHeight - 78, width, 68);
            UiWidgets.Line(footer.transform, 0, 0, width);
            notice = UiWidgets.Label(footer.transform, "No pending changes", 0, 6, width, 30, 16);
            B(footer.transform, "Cancel", chest ? 266 : 626, 38, 144, 30, Close);
            B(footer.transform, "Save changes", chest ? 422 : 782, 38, chest ? 190 : 210, 30, Save);
        }
        private static void LoadChoices()
        {
            choices.Clear(); choices.Add(new NpcChoice { Id = "", Label = "Unassigned" }); chosenNpc = 0;
            var workers = UnityEngine.Object.FindObjectsByType<Quartermaster>(FindObjectsSortMode.None);
            if (originalAssignment != "") {
                var assigned = workers.FirstOrDefault(q => q.Id == originalAssignment);
                choices.Add(new NpcChoice { Id = originalAssignment, Npc = assigned, Label = assigned ? assigned.DisplayName : "Assigned settler (unavailable)" });
                chosenNpc = 1;
            } else {
                choices.Add(new NpcChoice { Id = SharedChoice, Label = "Shared source / dump • Any settler" });
                if (savedSharedSource) chosenNpc = 1;
                foreach (var worker in workers.Where(q => q.Id != "" && !RecruitmentService.IsVisitor(q) &&
                    (q.GetConfig().HasHome ? Vector3.Distance(WorldAccess.Home(q.GetConfig()), openedChest.transform.position) <= q.GetConfig().WorkRadius :
                    Vector3.Distance(q.transform.position, openedChest.transform.position) <= 30f)).OrderBy(q => q.DisplayName))
                    choices.Add(new NpcChoice { Id = worker.Id, Npc = worker, Label = worker.DisplayName + (worker.GetConfig().HasHome ? "" : " • Set home first") });
            }
            setupNpc = choices.Where(c => c.Npc && !c.Npc.GetConfig().HasHome).Select(c => c.Npc).FirstOrDefault();
        }
        private static void SelectNpc(int index)
        {
            if (saving || acquiring || index < 0 || index >= choices.Count) return;
            var candidate = choices[index].Npc;
            if (candidate && !candidate.GetConfig().HasHome) {
                npcDropdown.SetValueWithoutNotify(chosenNpc);
                setupNpc = candidate; DrawRules();
                var hint = candidate.DisplayName + ": " + NpcDialogueRules.Message(NpcSetupNeed.Home);
                SetNotice("Set a home and save it before assigning this chest."); if (choiceHint) choiceHint.text = hint;
                NpcSpeech.ExplainSetup(candidate); return;
            }
            if (originalAssignment != "" && index > 0 && choices[index].Id != originalAssignment) {
                npcDropdown.SetValueWithoutNotify(chosenNpc); SetNotice("Choose Unassigned and Save before assigning another settler."); return;
            }
            if (index == 0 && originalAssignment != "" && !target) {
                npcDropdown.SetValueWithoutNotify(chosenNpc); SetNotice("Assigned settler is unavailable. Reopen when it is loaded to unassign it."); return;
            }
            chosenNpc = index;
            if (index == 0 && originalAssignment != "") { DrawRules(); PendingNotice(); return; }
            var next = choices[index].Npc;
            if (next == target && editorHeld) {
                // An unassignment may already have saved before a later rename failed.
                // Selecting this NPC again must stage the assignment again, even with the same lease.
                if (!draft.Chests.Any(c => c.Id == chestOnly)) draft.Chests.Add(RestoredChestRule(chestOnly));
                DrawRules(); PendingNotice(); return;
            }
            ++generation; if (target) target.ReleaseEdit(); target = null; draft = savedDraft = null; editorHeld = false;
            if (!next) { DrawRules(); PendingNotice(); return; }
            Acquire(next, () => { DrawRules(); PendingNotice();
                if (choiceHint) choiceHint.text = string.Format("Home distance: {0:0.0} m • Work pauses while editing.\n{1}", Vector3.Distance(WorldAccess.Home(draft), openedChest.transform.position),
                    originalAssignment != "" ? "To switch settlers, choose Unassigned and Save first." : "Changing settler discards its staged rules; names stay staged."); });
            DrawRules();
        }
        private static bool CanOrder()
        {
            if (!target || !Player.m_localPlayer) return false;
            return NpcCommandRules.CanOrder(Player.m_localPlayer.GetPlayerID(), Vector3.Distance(target.transform.position, Player.m_localPlayer.transform.position) <= 30f);
        }
        private static void SetBehaviour(Behaviour next)
        {
            if (next == Behaviour.Sorting && !draft.HasHome) { SetNotice("Set a home, then Save changes before sorting."); return; }
            if (next == Behaviour.Defend && !CanOrder()) { SetNotice("Move closer to give the order."); return; }
            if (target.Guarding && next == Behaviour.Paused) { SetNotice("Defending home. Choose Sorting to Continue first."); return; }
            if (target.Guarding && next == Behaviour.Sorting && !CanOrder()) { SetNotice("Move closer to Continue from Defend Home."); return; }
            behaviour = next; DrawBehaviour();
            PendingNotice();
        }
        private static void DrawBehaviour()
        {
            string[] labels = { draft.Role == SettlerRole.Farmer ? "Farming" : "Sorting", "Paused", "Defend Home" };
            for (int i = 0; i < behaviourButtons.Count; i++) {
                var text = behaviourButtons[i].GetComponentInChildren<Text>(); if (text) text.text = ((int)behaviour == i ? "● " : "○ ") + labels[i];
                behaviourButtons[i].interactable = i == 2 ? draft.HasHome && CanOrder() : i == 0 ? draft.HasHome && (!target.Guarding || CanOrder()) : !target.Guarding;
            }
        }
        private static void UpdateHome()
        {
            if (!home) return;
            var saved = target.GetConfig();
            var staged = draft.HasHome != saved.HasHome || Vector3.Distance(WorldAccess.Home(draft), WorldAccess.Home(saved)) > .1f;
            home.text = !draft.HasHome ? "Set home to enable sorting →" : staged ? "Home selected • Save to confirm" : "Home set • " + draft.WorkRadius.ToString("0") + " m radius";
            home.color = !draft.HasHome || staged ? new Color(1f, .76f, .36f) : UiWidgets.Gold;
        }
        private static string ChestLabel(string id, string fallback = "Chest")
        {
            string staged; if (stagedNames.TryGetValue(id, out staged)) return string.IsNullOrWhiteSpace(staged) ? fallback : staged;
            var global = WorldAccess.ChestName(id); if (global != "") return global;
            if (WorldAccess.HasExplicitChestName(id)) return "Chest";
            var rule = draft == null ? null : draft.Chests.FirstOrDefault(r => r.Id == id);
            return rule != null && !string.IsNullOrEmpty(rule.Label) ? rule.Label : fallback;
        }
        private static void RefreshChests()
        {
            chestOptions = target.NearbyChests(draft) ?? new List<ChestOption>();
            chestOptions = chestOptions.Where(c => c != null && !string.IsNullOrEmpty(c.Id)).GroupBy(c => c.Id).Select(g => g.First()).ToList();
            foreach (var rule in draft.Chests)
                if (!chestOptions.Any(c => c.Id == rule.Id)) chestOptions.Add(new ChestOption { Id = rule.Id, Label = rule.Label, Reason = "Unavailable / outside loaded area", Distance = float.PositiveInfinity });
            DrawChests(); RefreshFarmControls();
        }
        private static readonly List<string> seedChoices = new List<string>();
        private static void RefreshFarmControls()
        {
            if (!roleButton || !seedDropdown || draft == null) return;
            roleButton.GetComponentInChildren<Text>().text = "Role: " + draft.Role;
            roleButton.interactable = !target.Guarding;
            seedDropdown.gameObject.SetActive(draft.Role == SettlerRole.Farmer || draft.SeedChest != "");
            seedChoices.Clear(); seedChoices.Add("");
            var labels = new List<string> { "Seed supply: none" };
            foreach (var option in chestOptions.Where(c => !c.Assigned && string.IsNullOrEmpty(c.Reason) &&
                !WorldAccess.SharedSource(c.Id) && !draft.Chests.Any(r => r.Id == c.Id)).OrderBy(c => c.Distance)) {
                seedChoices.Add(option.Id);
                labels.Add("Seed supply: " + ChestLabel(option.Id, option.Label) + " (" + option.Distance.ToString("0") + " m)");
            }
            if (draft.SeedChest != "" && !seedChoices.Contains(draft.SeedChest)) {
                seedChoices.Add(draft.SeedChest);
                labels.Add("Seed supply: " + ChestLabel(draft.SeedChest) + " (linked)");
            }
            seedDropdown.ClearOptions(); seedDropdown.AddOptions(labels); UiWidgets.RoomyDropdown(seedDropdown);
            seedDropdown.SetValueWithoutNotify(Math.Max(0, seedChoices.IndexOf(draft.SeedChest)));
            seedDropdown.interactable = !target.Guarding;
        }
        private static void BeginRelink(string id)
        {
            if (draft == null || WorldAccess.Data(id) != null || !draft.Chests.Any(c => c.Id == id)) return;
            pendingRebindId = id; nearbyTab = true;
            RefreshChests(); DrawRules();
            SetNotice("Relink mode • Choose Link beside an eligible Nearby chest. Nothing changes until Save.");
        }
        private static void CancelRelink()
        {
            pendingRebindId = null; DrawChests(); DrawRules(); PendingNotice();
        }
        private static string ChestRowLabel(ChestOption option)
        {
            var rule = draft.Chests.FirstOrDefault(c => c.Id == option.Id);
            if (rule == null || WorldAccess.Data(rule.Id) != null) return ChestLabel(option.Id, option.Label);
            var descriptions = rule.Categories.Select(c => c.ToString()).ToList();
            foreach (var id in rule.Items) {
                var item = catalog.FirstOrDefault(i => i.Id == id);
                var label = item == null ? id : item.Name;
                if (!descriptions.Contains(label)) descriptions.Add(label);
            }
            var description = descriptions.Count == 0 ? "Mixed source" : string.Join(", ", descriptions.Take(2).ToArray());
            var parts = (rule.Id ?? "").Split(':'); var identifier = parts[parts.Length - 1];
            if (identifier.Length > 10) identifier = identifier.Substring(identifier.Length - 8);
            return "Unlinked · " + description + " [" + identifier + "]";
        }
        private static ChestRule RestoredChestRule(string id)
        {
            // The chest owns the saved snapshot; never replace a rule already being edited in this draft.
            var restored = (target ? target.ReadEditChestRule(id) : null) ?? WorldAccess.SavedChestRule(id) ?? new ChestRule();
            restored.Id = id;
            if (restored.Categories == null) restored.Categories = new List<ItemCategory>();
            if (restored.Items == null) restored.Items = new List<string>();
            return restored;
        }
        private static string RetainedRuleCounts(string id)
        {
            var retained = WorldAccess.SavedChestRule(id);
            return retained == null ? "0 categories • 0 items" : (retained.Categories == null ? 0 : retained.Categories.Count) + " categories • " + (retained.Items == null ? 0 : retained.Items.Count) + " items";
        }
        private static void DrawChests()
        {
            if (chestList == null || draft == null) return;
            var rows = chestOptions.Where(c => draft.Chests.Any(r => r.Id == c.Id) || WorldAccess.Data(c.Id) != null)
                .Where(c => nearbyTab ? !draft.Chests.Any(r => r.Id == c.Id) : draft.Chests.Any(r => r.Id == c.Id))
                .Where(c => (ChestRowLabel(c) + " " + ChestLabel(c.Id, c.Label)).IndexOf(chestSearch, StringComparison.OrdinalIgnoreCase) >= 0).OrderBy(c => c.Distance).ToList();
            chestCount.text = draft.Chests.Count + "/" + ChestAssignments.MaximumAssignedChests + " assigned chests • " +
                rows.Count + (nearbyTab ? " nearby matches" : " assigned matches") + (pendingRebindId != null ? " • Relink mode" : "");
            chestList.Set(Math.Max(1, rows.Count), (parent, index, width) => {
                if (rows.Count == 0) { UiWidgets.Label(parent, nearbyTab ? "No nearby eligible chests. Set home and refresh." : "No assigned chests. Choose Nearby to add one.", 8, 6, width - 16, 56, 15); return; }
                var option = rows[index]; var rule = draft.Chests.FirstOrDefault(r => r.Id == option.Id);
                float actionWidth = rule == null && pendingRebindId != null ? 68 : 40;
                B(parent, (selectedId == option.Id ? "► " : "") + ChestRowLabel(option), 4, 3, width - actionWidth - 12, 30, () => {
                    selectedId = option.Id; itemSearch = ""; target.HighlightChest(option.Id); DrawChests(); DrawRules();
                });
                var assign = B(parent, rule == null ? pendingRebindId != null ? "Link" : "+" : "−", width - actionWidth - 4, 3, actionWidth, 30, () => {
                    if (rule == null && pendingRebindId != null) {
                        var orphan = draft.Chests.FirstOrDefault(c => c.Id == pendingRebindId);
                        if (orphan == null || WorldAccess.Data(orphan.Id) != null) {
                            CancelRelink(); SetNotice("Original chest is available again or its rule was removed. Relink cancelled."); return;
                        }
                        if (!string.IsNullOrEmpty(option.Reason) || WorldAccess.Data(option.Id) == null || draft.Chests.Any(c => c.Id == option.Id)) {
                            SetNotice("Choose a different eligible, unassigned Nearby chest."); return;
                        }
                        var oldId = orphan.Id; orphan.Id = option.Id; // Keep its label, categories and explicit item rules intact.
                        if (editedRuleIds.Remove(oldId)) editedRuleIds.Add(option.Id);
                        string stagedName;
                        if (stagedNames.TryGetValue(oldId, out stagedName)) {
                            stagedNames.Remove(oldId);
                            if (!stagedNames.ContainsKey(option.Id)) stagedNames[option.Id] = stagedName;
                        }
                        pendingRebindId = null; nearbyTab = false;
                    } else if (rule == null) draft.Chests.Add(RestoredChestRule(option.Id));
                    else { draft.Chests.Remove(rule); editedRuleIds.Remove(rule.Id); if (pendingRebindId == rule.Id) pendingRebindId = null; }
                    selectedId = option.Id; DrawChests(); DrawRules(); PendingNotice();
                });
                var sharedSource = WorldAccess.SharedSource(option.Id);
                var seedSupply = option.Id == draft.SeedChest || WorldAccess.IsSeedSupply(option.Id);
                assign.interactable = !seedSupply && !sharedSource && (rule != null || string.IsNullOrEmpty(option.Reason));
                var summary = rule != null && WorldAccess.Data(rule.Id) == null ? "Rules retained • " + rule.Categories.Count + " categories • " + rule.Items.Count + " items" : !string.IsNullOrEmpty(option.Reason) ? option.Reason :
                    (draft.HasHome && !float.IsInfinity(DraftDistance(option)) ? DraftDistance(option).ToString("0.0") + " m • " : "") +
                    (seedSupply ? "Seed supply • reserved for farming" : sharedSource ? "Shared source • used automatically" : rule == null ? WorldAccess.HasSavedChestRules(option.Id) ? "Retained: " + RetainedRuleCounts(option.Id) : "Ready to assign" : rule.Categories.Count + " categories • " + rule.Items.Count + " items" + (RuleChanged(rule) ? " • Pending" : ""));
                UiWidgets.Label(parent, summary, 9, 38, width - 15, 23, 14); UiWidgets.Line(parent, 4, 63, width - 8);
            }, false);
        }
        private static void DrawRules()
        {
            if (chestOnly == null) { activeChestNameInput = null; activeChestNameId = initialChestName = null; }
            if (!ruleBody) return; UiWidgets.Clear(ruleBody.transform); itemList = null; itemCount = null;
            var rule = draft == null ? null : draft.Chests.FirstOrDefault(r => r.Id == selectedId);
            bool isChest = chestOnly != null;
            if (isChest) {
                bool expanded = rule != null && chosenNpc > 0;
                panelHeight = expanded ? 820 : 600;
                panel.GetComponent<RectTransform>().sizeDelta = new Vector2(panelWidth, panelHeight);
                UiWidgets.Place(footer, 24, panelHeight - 78, 612, 68);
                if (status) status.gameObject.SetActive(expanded);
                lastBounds = Vector2.zero; Fit();
            }
            float width = isChest ? 612 : 574;
            if (rule == null || (isChest && chosenNpc == 0)) {
                if (isChest && SharedChosen || !isChest && selectedId != null && WorldAccess.SharedSource(selectedId)) {
                    UiWidgets.Label(ruleBody.transform, "Shared source / dump chest", 0, 12, width, 36, 22);
                    UiWidgets.Label(ruleBody.transform, "Every sorting settler whose home radius covers this chest can collect from it.\n\nNPCs take only items they have a destination rule for.\nThis chest receives no automatic deliveries.\n\nUse the chest's Manage storage menu to make it private or unassigned.", 0, 58, width, 220, 18);
                } else if (!isChest && pendingRebindId != null) {
                    UiWidgets.Label(ruleBody.transform, "Relink saved chest rules", 0, 8, width - 142, 34, 22);
                    B(ruleBody.transform, "Cancel relink", width - 136, 4, 136, 34, CancelRelink);
                    UiWidgets.Label(ruleBody.transform,
                        "Choose Link beside an eligible chest in Nearby.\nThe unavailable chest's categories, items and label will be kept.\nSave applies the new link; Cancel discards the staged change.",
                        0, 58, width, 150, 19);
                } else if (isChest && originalAssignment != "" && WorldAccess.Data(originalAssignment) == null) {
                    UiWidgets.Label(ruleBody.transform, "Assigned settler unavailable", 0, 12, width, 36, 22);
                    UiWidgets.Label(ruleBody.transform,
                        "The saved assignment is retained. Reassignment is locked until the original settler can be resolved.\n\nYou can save this chest's name without changing its assignment.",
                        0, 58, width, 150, 19);
                } else if (isChest && !acquiring && chosenNpc > 0 && editorError != null) {
                    UiWidgets.Label(ruleBody.transform, "Cannot edit " + choices[chosenNpc].Label, 0, 12, width, 36, 22);
                    UiWidgets.Label(ruleBody.transform, editorError, 0, 58, width, 96, 18);
                    B(ruleBody.transform, "Retry editing", 0, 170, 220, 40, () => SelectNpc(chosenNpc));
                } else if (isChest && !acquiring && originalAssignment == "" && WorldAccess.HasSavedChestRules(chestOnly)) {
                    UiWidgets.Label(ruleBody.transform, "Chest rules retained", 0, 12, width, 36, 22);
                    var needsHome = setupNpc && !setupNpc.GetConfig().HasHome;
                    UiWidgets.Label(ruleBody.transform,
                        RetainedRuleCounts(chestOnly) + " saved on this chest.\n\nChoose a replacement settler above to restore these rules on Save. Contents stay in place." +
                        (needsHome ? "\nSet a settler home and a radius that covers this chest first." : ""),
                        0, 58, width, 124, 18);
                    if (needsHome) {
                        B(ruleBody.transform, "Open settler management", 0, 190, 260, 40, OpenSetupNpc);
                        UiWidgets.Label(ruleBody.transform, "Opening management discards pending chest edits.\nThe retained chest rules stay saved.", 0, 238, width, 48, 16);
                    }
                } else if (isChest && !acquiring && originalAssignment == "" && setupNpc && !setupNpc.GetConfig().HasHome) {
                    UiWidgets.Label(ruleBody.transform, setupNpc.DisplayName + " needs a home", 0, 12, width, 36, 22);
                    UiWidgets.Label(ruleBody.transform, "Set a home and save it, then return here to assign this chest.\nIts configured home radius must cover this chest.", 0, 58, width, 64, 18);
                    B(ruleBody.transform, "Open settler management", 0, 140, 260, 40, OpenSetupNpc);
                    UiWidgets.Label(ruleBody.transform, "Opening management discards pending chest edits.\nYou can save the chest name separately first.", 0, 192, width, 60, 16);
                } else {
                    UiWidgets.Label(ruleBody.transform, acquiring ? "Requesting exclusive editor…" : isChest ?
                        originalAssignment != "" ? "No quartermaster selected\n\nSave to remove this chest assignment. Contents stay in place." : choices.Count == 1 ?
                        "No eligible quartermaster nearby\n\nSet a settler home and a radius that covers this chest.\nYou can still name this chest and save." :
                        "Choose a quartermaster above\n\nThen choose what belongs in this chest.\nYou can also save its name without assigning a settler." :
                        !draft.HasHome ? "Set a home first\n\nUse Set home here above, then Save changes.\nReturn to assign nearby chests." :
                        "Select an assigned chest\n\nChoose Nearby to add a chest.\nItems without a matching rule stay in place.", 0, 12, width, 200, 19);
                }
                return;
            }
            float categoryY;
            if (!isChest) {
                var option = chestOptions.FirstOrDefault(c => c.Id == selectedId);
                bool unresolved = WorldAccess.Data(rule.Id) == null;
                var input = UiWidgets.Field(ruleBody.transform, ChestLabel(selectedId, option == null ? "Chest" : option.Label), "Chest name", 0, 0, width - 148, 34);
                activeChestNameInput = input; activeChestNameId = selectedId; initialChestName = input.text;
                var id = selectedId;
                input.onValueChanged.AddListener(value => {
                    if (saving) return;
                    if (unresolved) stagedNames.Remove(id); else stagedNames[id] = value;
                    // Names are chest metadata, not category/item rule edits.
                    DrawChests(); PendingNotice();
                });
                input.onEndEdit.AddListener(value => DrawChests());
                if (pendingRebindId != null) B(ruleBody.transform, "Cancel relink", width - 136, 0, 136, 34, CancelRelink);
                else if (unresolved) B(ruleBody.transform, "Relink chest", width - 136, 0, 136, 34, () => BeginRelink(id));
                else B(ruleBody.transform, "Locate chest", width - 136, 0, 136, 34, () => target.HighlightChest(id));
                var location = UiWidgets.Label(ruleBody.transform, pendingRebindId != null ? "RELINK MODE • Choose Link on an eligible Nearby chest" :
                    unresolved ? "CHEST UNAVAILABLE • Rules retained. Relink to recover them." : option == null ? "Assigned chest" :
                    !draft.HasHome ? "Set a home to calculate work distance" : !string.IsNullOrEmpty(option.Reason) ? option.Reason : DraftDistance(option).ToString("0.0") + " m from home", 0, 42, width, 26, 16);
                if (unresolved || pendingRebindId != null) location.color = new Color(1f, .76f, .36f);
                UiWidgets.Line(ruleBody.transform, 0, 72, width); categoryY = 84;
            } else categoryY = 0;
            UiWidgets.Label(ruleBody.transform, "Store by category", 0, categoryY, width, 28, 21);
            var categories = (ItemCategory[])Enum.GetValues(typeof(ItemCategory));
            for (int i = 0; i < categories.Length; i++) {
                var category = categories[i]; float x = (i % 3) * (width / 3); float y = categoryY + 36 + (i / 3) * 40;
                UiWidgets.CheckRow(ruleBody.transform, category.ToString(), rule.Categories.Contains(category), x, y, width / 3 - 6, 36, value => {
                    if (saving || rule.Categories.Contains(category) == value) return;
                    if (value) rule.Categories.Add(category); else rule.Categories.Remove(category);
                    editedRuleIds.Add(rule.Id);
                    DrawChests(); PendingNotice();
                });
            }
            float itemY = categoryY + 166;
            UiWidgets.Line(ruleBody.transform, 0, itemY - 8, width);
            UiWidgets.Label(ruleBody.transform, "Specific items", 0, itemY, 230, 28, 21);
            UiWidgets.Label(ruleBody.transform, "Overrides categories", width - 240, itemY + 3, 240, 24, 16);
            var search = UiWidgets.Field(ruleBody.transform, itemSearch, "Search items… Selected items stay at top", 0, itemY + 36, width, 32); search.characterLimit = 80;
            search.onValueChanged.AddListener(value => { itemSearch = value; DrawItems(); });
            float listHeight = isChest ? 166 : 116;
            itemList = new UiWidgets.ListView(ruleBody.transform, "SpecificItems", 0, itemY + 78, width, listHeight, 48);
            itemCount = UiWidgets.Label(ruleBody.transform, "", 0, itemY + 82 + listHeight, width, 25, 15);
            DrawItems();
        }
        private static void DrawItems(bool reset = true)
        {
            if (itemList == null || draft == null) return;
            var rule = draft.Chests.FirstOrDefault(r => r.Id == selectedId); if (rule == null) return;
            var rows = new List<PickerItem>(catalog);
            foreach (var id in rule.Items)
                if (!rows.Any(i => i.Id == id)) rows.Add(new PickerItem { Id = id, Name = id + " (unavailable)", Category = ItemCategory.Other });
            rows = rows.Where(i => rule.Items.Contains(i.Id) || (i.Name + " " + i.Id + " " + i.Category).IndexOf(itemSearch, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderByDescending(i => rule.Items.Contains(i.Id)).ThenBy(i => i.Name).ToList();
            Action updateCount = () => { if (itemCount) itemCount.text = rule.Items.Count + " selected (shown first) • " + rows.Count(i => !rule.Items.Contains(i.Id)) + " other matches"; };
            updateCount();
            itemList.Set(Math.Max(1, rows.Count), (parent, index, width) => {
                if (rows.Count == 0) { UiWidgets.Label(parent, "No matching items. Search name, prefab or category.", 8, 8, width - 16, 36, 15); return; }
                var item = rows[index];
                UiWidgets.CheckRow(parent, item.Name, rule.Items.Contains(item.Id), 0, 2, width, 44, value => {
                    if (saving || rule.Items.Contains(item.Id) == value) return;
                    if (value) rule.Items.Add(item.Id); else rule.Items.Remove(item.Id);
                    editedRuleIds.Add(rule.Id);
                    DrawChests(); PendingNotice(); DrawItems(false);
                }, item.Icon, item.Category.ToString());
                UiWidgets.Line(parent, 5, 47, width - 10);
            }, reset);
        }
        private static void OpenSetupNpc()
        {
            var npc = setupNpc;
            if (!npc || !Player.m_localPlayer) { SetNotice("Settler is no longer nearby. Reopen this chest to refresh."); return; }
            if (Vector3.Distance(npc.transform.position, Player.m_localPlayer.transform.position) > 8f) {
                SetNotice("Move within 8 m of " + npc.DisplayName + " to open management."); return;
            }
            Open(npc);
        }
        private static bool RuleChanged(ChestRule rule)
        {
            var saved = savedDraft == null ? null : savedDraft.Chests.FirstOrDefault(c => c.Id == rule.Id);
            return saved == null || saved.Label != rule.Label || !new HashSet<ItemCategory>(saved.Categories).SetEquals(rule.Categories) ||
                !new HashSet<string>(saved.Items).SetEquals(rule.Items);
        }
        private static float DraftDistance(ChestOption option)
        {
            var chest = WorldAccess.Chest(option.Id);
            return chest && draft != null && draft.HasHome ? Vector3.Distance(chest.transform.position, WorldAccess.Home(draft)) : float.PositiveInfinity;
        }
        private static void PendingNotice()
        {
            bool changed = stagedNames.Any(p => p.Value.Trim() != WorldAccess.ChestName(p.Key));
            if (draft != null && savedDraft != null) {
                changed |= draft.Role != savedDraft.Role || draft.SeedChest != savedDraft.SeedChest || draft.WorkRadius != savedDraft.WorkRadius || draft.HasHome != savedDraft.HasHome || draft.HomeX != savedDraft.HomeX || draft.HomeY != savedDraft.HomeY || draft.HomeZ != savedDraft.HomeZ ||
                    draft.Chests.Count != savedDraft.Chests.Count || draft.Chests.Any(RuleChanged);
                if (chestOnly == null) changed |= behaviour != savedBehaviour || nameInput && nameInput.text.Trim() != savedNpcName;
            }
            if (chestOnly != null) changed |= (chosenNpc > 0 && !SharedChosen ? choices[chosenNpc].Id : "") != originalAssignment || SharedChosen != savedSharedSource;
            SetNotice(changed ? "Pending changes • Save to apply · Cancel to discard" : "No pending changes");
        }
        private static void LoadCatalog()
        {
            catalog.Clear(); if (!ObjectDB.instance) return;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var prefab in ObjectDB.instance.m_items) {
                if (!prefab || !seen.Add(prefab.name)) continue;
                var drop = prefab.GetComponent<ItemDrop>(); if (!drop || drop.m_itemData == null || drop.m_itemData.m_shared == null) continue;
                var shared = drop.m_itemData.m_shared;
                catalog.Add(new PickerItem { Id = prefab.name,
                    Name = Localization.instance != null ? Localization.instance.Localize(shared.m_name) : shared.m_name,
                    Category = CategoryCatalog.Classify(prefab.name, shared.m_itemType.ToString()), Icon = drop.m_itemData.GetIcon() });
            }
        }
        private static void OpenEquipment()
        {
            if (!target || !editorHeld || equipmentOpen || acquiring || saving) return;
            if (target.Guarding) { SetNotice("Choose Sorting and Save to Continue before changing equipment."); return; }
            if (NpcEquipment.Busy(target)) { SetNotice("Settler is finishing an inventory transfer. Try again shortly."); return; }
            var npc = target; int token = generation;
            equipmentOpen = true; panel.SetActive(false); GUIManager.BlockInput(false);
            Action restore = () => {
                if (generation != token || target != npc || !blocked || !equipmentOpen) return;
                equipmentOpen = false;
                if (!panel || !Player.m_localPlayer || Player.m_localPlayer.IsDead() || !npc ||
                    SceneManager.GetActiveScene().handle != sceneHandle || Vector3.Distance(npc.transform.position, Player.m_localPlayer.transform.position) > 8f) { Close(); return; }
                if (InventoryGui.instance) InventoryGui.instance.Hide();
                panel.SetActive(true); GUIManager.BlockInput(true);
                SetNotice("Inventory changes apply immediately. Your management edits are still staged.");
            };
            try {
                if (!NpcEquipment.Open(npc, error => { restore(); if (Current(token)) SetNotice(error); }, restore)) restore();
            } catch (Exception ex) { restore(); if (Current(token)) SetNotice(ex.Message); }
        }
        private static void Save()
        {
            if (saving || acquiring) return;
            // Capture the visible field before disabling controls or replacing the
            // draft. Do not depend on focus/end-edit event ordering for a rename.
            if (activeChestNameInput && activeChestNameId != null &&
                ChestNameRules.Capture(initialChestName, activeChestNameInput.text, stagedNames.ContainsKey(activeChestNameId))) {
                string staged;
                bool hasStaged = stagedNames.TryGetValue(activeChestNameId, out staged);
                var value = ChestNameRules.SaveValue(activeChestNameInput.text, hasStaged, staged);
                stagedNames[activeChestNameId] = value;
            }
            if (chestOnly != null && SharedChosen != savedSharedSource) {
                SetBusy(true); SetNotice("Saving source mode…"); var sourceToken = generation; var desired = SharedChosen;
                QuartermasterNetwork.Request(new QuartermasterMessage { Kind = "source", Chest = chestOnly, Data = desired ? "shared" : "private", Revision = sourceRevision }, reply => {
                    if (!Current(sourceToken)) return;
                    SetBusy(false);
                    if (reply.Error != null) { SetNotice(reply.Error); return; }
                    savedSharedSource = desired; int revision;
                    sourceRevision = int.TryParse(reply.Data, out revision) ? revision : sourceRevision + 1;
                    Save();
                });
                return;
            }
            int radius;
            if (radiusInput && (!int.TryParse(radiusInput.text, out radius) || radius < 10 || radius > 200)) {
                SetNotice("Home radius must be 10–200 metres."); return;
            }
            if (chestOnly != null && chosenNpc > 0 && choices[chosenNpc].Npc && !editorHeld) {
                SetNotice(editorError ?? "Editing session is unavailable. Use Retry editing or reopen."); return;
            }
            if (chestOnly == null && (!target || !editorHeld || draft == null)) return;
            if (chestOnly != null && chosenNpc == 0 && originalAssignment != "" && !editorHeld) {
                SetNotice("Assigned settler is unavailable; unassignment has not been saved."); return;
            }
            if (chestOnly == null && (behaviour == Behaviour.Defend && !target.Guarding || target.Guarding && behaviour == Behaviour.Sorting) && !CanOrder()) {
                SetNotice("Move closer to give the order."); return;
            }
            bool? guardOrder = null;
            if (chestOnly == null) {
                if (behaviour == Behaviour.Defend) { draft.Enabled = false; if (!target.Guarding) guardOrder = true; }
                else if (behaviour == Behaviour.Sorting) { draft.Enabled = !target.Guarding; if (target.Guarding) guardOrder = false; }
                else { draft.Enabled = false; if (target.Guarding) { SetNotice("Choose Sorting to Continue before leaving Defend Home."); return; } }
            }
            // Freeze rename operations before disabling fields or saving rules.
            // Never rebuild this list from mutable UI state after a network callback.
            var namesToSave = ChestNameRules.SnapshotRenames(stagedNames, WorldAccess.ChestName);
            Plugin.Log.LogInfo("Chest rename save: captured " + namesToSave.Count + " changed name(s).");
            SetBusy(true); SetNotice("Saving changes…"); int token = generation;
            var snapshot = draft == null ? null : Copy(draft); var npc = target;
            // A rejected save must preserve the current rule draft for reselecting this NPC.
            if (chestOnly != null && chosenNpc == 0 && snapshot != null) snapshot.Chests.RemoveAll(c => c.Id == chestOnly);
            bool configSaved = false;
            Action finishNames = () => SaveNames(token, configSaved, guardOrder, npc, namesToSave);
            bool configurationChanged = ChestNameRules.ConfigurationChanged(savedDraft, snapshot) ||
                (chestOnly == null && (behaviour != savedBehaviour || nameInput && nameInput.text.Trim() != savedNpcName));
            if (!npc || snapshot == null || !editorHeld || !configurationChanged) { finishNames(); return; }
            try {
                npc.CommitEdit(snapshot, chestOnly != null ? npc.DisplayName : nameInput.text.Trim(), (ok, message) => {
                    if (!Current(token)) return;
                    if (!ok) { Plugin.Log.LogWarning("Configuration save failed before chest rename: " + message); SetBusy(false); SetNotice(string.IsNullOrEmpty(message) ? "Save failed. Your staged changes are still here." : message); return; }
                    configSaved = true;
                    editedRuleIds.Clear();
                    // Server revision increments once; replication may arrive after its acknowledgement.
                    draft = Copy(snapshot);
                    savedDraft = Copy(snapshot); savedNpcName = chestOnly == null ? nameInput.text.Trim() : npc.DisplayName;
                    draft.SchemaVersion = savedDraft.SchemaVersion = 2;
                    // A guard order still waits for successful chest renames below.
                    if (!guardOrder.HasValue) savedBehaviour = behaviour;
                    draft.Revision = Math.Max(snapshot.Revision + 1, npc.GetConfig().Revision);
                    if (chestOnly != null) originalAssignment = chosenNpc == 0 ? "" : npc.Id;
                    finishNames();
                }, editedRuleIds.ToArray());
            } catch (Exception ex) { if (Current(token)) { SetBusy(false); SetNotice(ex.Message); } }
        }
        private static void SaveNames(int token, bool configSaved, bool? guardOrder, Quartermaster npc, List<KeyValuePair<string, string>> pending)
        {

            var errors = new List<string>(); int index = 0;
            Action next = null;
            next = () => {
                if (!Current(token)) return;
                if (index >= pending.Count) {
                    if (errors.Count > 0) {
                        SetBusy(false);
                        ShowMessage((configSaved ? "Rules saved, but rename failed: " : "Rename failed: ") + errors[0]);
                        SetNotice(configSaved ? "Rules saved, but rename failed. Retry Save for pending names, or Cancel to close." : "Rename failed. Retry Save, or Cancel to close.");
                        if (chestOnly == null) DrawChests();
                        // Config success installs the committed snapshot; rebind controls to its rule objects.
                        if (configSaved) DrawRules();
                        return;
                    }
                    Close();
                    if (guardOrder.HasValue && npc) {
                        try { npc.OrderGuard(guardOrder.Value, (ok, message) => {
                            ShowMessage(message);
                        }); }
                        catch (Exception ex) { ShowMessage("Rules saved, but the guard order failed: " + ex.Message); }
                    }
                    return;
                }
                var rename = pending[index++];
                try {
                    QuartermasterNetwork.Request(new QuartermasterMessage { Kind = "chestname", Chest = rename.Key,
                        Name = rename.Value.Trim(), Npc = npc ? npc.Id : null }, reply => {
                        if (!Current(token)) return;
                        if (reply.Error != null) {
                            errors.Add(reply.Error); Plugin.Log.LogWarning("Chest rename failed for " + rename.Key + ": " + reply.Error);
                            if (activeChestNameId == rename.Key && activeChestNameInput) activeChestNameInput.SetTextWithoutNotify(rename.Value);
                        } else {
                            stagedNames.Remove(rename.Key); Plugin.Log.LogInfo("Chest rename confirmed for " + rename.Key + ".");
                        }
                        next();
                    });
                } catch (Exception ex) { errors.Add(ex.Message); next(); }
            };
            next();
        }
        private static bool Current(int token) { return blocked && panel && token == generation; }
        private static void SetBusy(bool busy)
        {
            saving = busy;
            if (busy) {
                enabledBeforeSave.Clear();
                foreach (var control in panel.GetComponentsInChildren<Selectable>()) { enabledBeforeSave[control] = control.interactable; control.interactable = false; }
            } else {
                foreach (var pair in enabledBeforeSave) if (pair.Key) pair.Key.interactable = pair.Value;
                // Re-enabling Unity controls must not expose a reset field after
                // any failed save (configuration, source mode, or rename).
                string stagedName;
                if (activeChestNameInput && activeChestNameId != null && stagedNames.TryGetValue(activeChestNameId, out stagedName))
                    activeChestNameInput.SetTextWithoutNotify(stagedName);
                enabledBeforeSave.Clear();
            }
            foreach (var scroll in panel.GetComponentsInChildren<ScrollRect>()) scroll.enabled = !busy;
        }
        private static QuartermasterConfig Copy(QuartermasterConfig source)
        {
            if (source == null) source = new QuartermasterConfig();
            return new QuartermasterConfig { SchemaVersion = source.SchemaVersion, Revision = source.Revision, Enabled = source.Enabled, Role = source.Role, SeedChest = source.SeedChest,
                HasHome = source.HasHome, HomeX = source.HomeX, HomeY = source.HomeY, HomeZ = source.HomeZ, WorkRadius = source.WorkRadius, AccessPlayerId = source.AccessPlayerId,
                Chests = (source.Chests ?? new List<ChestRule>()).Where(r => r != null).Select(r => new ChestRule { Id = r.Id, Label = r.Label,
                    Categories = new List<ItemCategory>(r.Categories ?? new List<ItemCategory>()), Items = new List<string>(r.Items ?? new List<string>()) }).ToList() };
        }
        private static Button B(Transform parent, string label, float x, float y, float w, float h, Action click)
        { return UiWidgets.Button(parent, label, x, y, w, h, () => { if (blocked && !saving && !acquiring) click(); }); }
        private static void SetNotice(string message) { if (notice) notice.text = message ?? ""; }
        private static void ShowMessage(string message)
        { if (Player.m_localPlayer && !string.IsNullOrEmpty(message)) Player.m_localPlayer.Message(MessageHud.MessageType.Center, message); }
    }
}








