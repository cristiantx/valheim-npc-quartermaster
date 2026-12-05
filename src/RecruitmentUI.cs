using System;
using System.Collections.Generic;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ValheimNpcCompanions
{
    // Recruitment actions are immediate host requests; this panel never changes offerings or visitor state locally.
    public static class RecruitmentUI
    {
        private static GameObject panel;
        private static RecruitmentBoard board;
        private static Quartermaster visitor;
        private static Text status, notice;
        private static Button recruitingButton;
        private static bool blocked, pending;
        private static bool awaitingConversion;
        private static float conversionDeadline;
        private static int generation, scene;
        private static float nextRefresh;
        private static Vector2 lastBounds;
        private static readonly Dictionary<Selectable, bool> priorControls = new Dictionary<Selectable, bool>();
        private const float Width = 640, Height = 480;
        public static bool IsOpen { get { return blocked; } }

        public static void Open(RecruitmentBoard current)
        {
            SettlementUI.Close(); SettlerFunUI.Close();
            Close();
            if (!current || !Player.m_localPlayer || GUIManager.CustomGUIFront == null) return;
            if (current.Id == "") { Message("Board identity is syncing with the host. Try again shortly."); return; }
            QuartermasterUI.Close(); NpcEquipment.CloseActive();
            if (InventoryGui.instance) InventoryGui.instance.Hide();
            board = current;
            try {
                Begin("RecruitmentNoticeboard");
                UiWidgets.Label(panel.transform, "RECRUITMENT NOTICEBOARD", 24, 20, 548, 38, 23);
                CloseButton();
                status = UiWidgets.Label(panel.transform, "", 24, 76, 592, 86, 18);
                UiWidgets.Line(panel.transform, 24, 174, 592);
                UiWidgets.Label(panel.transform,
                    "Food: 3 raspberries • Lit fire within 10 m\nArrival: 2–4 minutes with any player nearby\nCooldown: 10 minutes • Travellers wait 5 minutes\nRecruitment budget: 3 settlers per contributor",
                    24, 192, 592, 112, 18);
                UiWidgets.Label(panel.transform,
                    "Add food, close the offerings, then start. Pause keeps your paid invitation.\nOfferings lock while recruiting or while a traveller is waiting.",
                    24, 318, 592, 46, 15);
                notice = UiWidgets.Label(panel.transform, "", 24, 370, 592, 44, 15);
                UiWidgets.Button(panel.transform, "Food offerings", 24, 430, 184, 34, OpenOfferings);
                recruitingButton = UiWidgets.Button(panel.transform, "Start recruiting", 220, 430, 210, 34,
                    () => BoardAction(board && board.Recruiting ? "pause" : "start"));
                UiWidgets.Button(panel.transform, "Close", 442, 430, 174, 34, Close);
                Refresh();
            } catch (Exception ex) { Close(); Message("Cannot open recruitment: " + ex.Message); }
        }

        public static void OpenVisitor(Quartermaster current)
        {
            SettlementUI.Close(); SettlerFunUI.Close();
            Close();
            if (!current || !Player.m_localPlayer || GUIManager.CustomGUIFront == null || !RecruitmentService.IsVisitor(current)) return;
            QuartermasterUI.Close(); NpcEquipment.CloseActive();
            if (InventoryGui.instance) InventoryGui.instance.Hide();
            visitor = current;
            try {
                Begin("RecruitmentTraveller");
                UiWidgets.Label(panel.transform, current.DisplayName, 24, 20, 540, 38, 24);
                CloseButton();
                UiWidgets.Label(panel.transform, "A traveller at your settlement", 24, 64, 592, 28, 19);
                status = UiWidgets.Label(panel.transform, RecruitmentService.VisitorIntroduction(current), 24, 108, 592, 150, 19);
                UiWidgets.Line(panel.transform, 24, 270, 592);
                UiWidgets.Label(panel.transform,
                    "Any nearby player can Welcome or Decline this traveller.\nNot now leaves the invitation open while they wait.\nWelcome joins the base; recruitment attribution grants no command privileges.",
                    24, 288, 592, 76, 16);
                notice = UiWidgets.Label(panel.transform, "", 24, 372, 592, 42, 15);
                UiWidgets.Button(panel.transform, "Welcome", 24, 430, 184, 34, () => VisitorAction("welcome"));
                UiWidgets.Button(panel.transform, "Not now", 220, 430, 184, 34, Close);
                UiWidgets.Button(panel.transform, "Decline", 416, 430, 200, 34, () => VisitorAction("decline"));
            } catch (Exception ex) { Close(); Message("Cannot greet traveller: " + ex.Message); }
        }

        private static void Begin(string name)
        {
            scene = SceneManager.GetActiveScene().handle; blocked = true; GUIManager.BlockInput(true);
            panel = GUIManager.Instance.CreateWoodpanel(GUIManager.CustomGUIFront.transform,
                new Vector2(.5f,.5f), new Vector2(.5f,.5f), Vector2.zero, Width, Height, false);
            panel.name = name; lastBounds = Vector2.zero; nextRefresh = 0; Fit();
        }
        private static void CloseButton()
        { UiWidgets.Button(panel.transform, "X", 574, 20, 42, 34, Close); }

        private static void OpenOfferings()
        {
            if (pending || !board) return;
            var offerings = board.Offerings;
            if (!offerings) { Notice("Food offerings are unavailable. Please try again shortly."); return; }
            if (RecruitmentBoard.Locked(offerings)) { Notice("Pause recruitment first. While a traveller waits, welcome or decline them before opening offerings."); return; }
            // Native inventory owns its own input and transfers after the recruitment panel releases input.
            Close();
            if (InventoryGui.instance) InventoryGui.instance.Hide();
            try { if (Player.m_localPlayer) offerings.Interact(Player.m_localPlayer, false, false); }
            catch (Exception ex) { Message("Cannot open food offerings: " + ex.Message); }
        }
        private static void BoardAction(string action)
        {
            if (pending || !board) return;
            var current = board; int token = generation;
            Busy(true); Notice(action == "start" ? "Starting recruitment…" : "Pausing recruitment…");
            try {
                current.Request(action, error => {
                    if (!Current(token) || board != current) return;
                    Busy(false);
                    if (error != null) { Notice(error); return; }
                    Notice(action == "start" ? "Recruitment started." : "Recruitment paused.");
                    nextRefresh = 0; Refresh();
                });
            } catch (Exception ex) { if (Current(token)) { Busy(false); Notice(ex.Message); } }
        }
        private static void VisitorAction(string action)
        {
            if (pending || !visitor) return;
            var current = visitor; int token = generation;
            Busy(true); Notice(action == "welcome" ? "Welcoming traveller…" : "Declining invitation…");
            try {
                RecruitmentService.RequestVisitor(current, action, error => {
                    if (!Current(token) || visitor != current) return;
                    if (error != null) { Busy(false); Notice(error); return; }
                    if (action == "welcome" && current) {
                        awaitingConversion = true; conversionDeadline = Time.unscaledTime + 8f;
                        Notice("Welcomed to the settlement. Waiting for settler settings to synchronize…");
                    } else Close();
                });
            } catch (Exception ex) { if (Current(token)) { Busy(false); Notice(ex.Message); } }
        }
        private static bool Current(int token) { return blocked && panel && generation == token; }
        private static void Busy(bool value)
        {
            pending = value;
            if (value) {
                priorControls.Clear();
                foreach (var control in panel.GetComponentsInChildren<Selectable>()) { priorControls[control] = control.interactable; control.interactable = false; }
            } else {
                foreach (var pair in priorControls) if (pair.Key) pair.Key.interactable = pair.Value;
                priorControls.Clear();
            }
        }
        private static void Refresh()
        {
            if (!panel || !board) return;
            status.text = (board.Recruiting ? "Recruitment active" : "Recruitment paused") + "\n" + board.StatusText;
            if (recruitingButton) {
                var label = recruitingButton.GetComponentInChildren<Text>();
                if (label) label.text = board.Recruiting ? "Pause recruiting" : "Start recruiting";
            }
            nextRefresh = Time.unscaledTime + 1f;
        }
        private static void Fit()
        {
            if (!panel || GUIManager.CustomGUIFront == null) return;
            var parent = GUIManager.CustomGUIFront.GetComponent<RectTransform>(); if (!parent) return;
            var bounds = parent.rect.size; if (bounds == lastBounds) return; lastBounds = bounds;
            float scale = Mathf.Min(1f, Mathf.Min(Mathf.Max(1, bounds.x - 32) / Width, Mathf.Max(1, bounds.y - 32) / Height));
            panel.transform.localScale = Vector3.one * scale;
        }
        public static void Tick()
        {
            if (!blocked) return;
            if (!panel || SceneManager.GetActiveScene().handle != scene || !Player.m_localPlayer || Player.m_localPlayer.IsDead()) { Close(); return; }
            var actor = visitor ? visitor.transform : board ? board.transform : null;
            if (!actor || Vector3.Distance(actor.position, Player.m_localPlayer.transform.position) > 8f) { Close(); return; }
            if (visitor) { var character = visitor.GetComponent<Character>(); if (character && character.IsDead()) { Close(); return; } }
            if (visitor && !pending && !RecruitmentService.IsVisitor(visitor)) { Close(); return; }
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) { Close(); return; }
            if (awaitingConversion && visitor) {
                if (!RecruitmentService.IsVisitor(visitor)) { var joined = visitor; Close(); QuartermasterUI.Open(joined); return; }
                if (Time.unscaledTime >= conversionDeadline) { Close(); Message("Welcome succeeded. Open settler management with Shift+E after synchronization."); return; }
            }
            Fit();
            if (Time.unscaledTime >= nextRefresh) {
                if (board) Refresh();
                else if (visitor && status) { status.text = RecruitmentService.VisitorIntroduction(visitor); nextRefresh = Time.unscaledTime + 1f; }
            }
        }
        public static void Shutdown() { Close(); }
        public static void Close()
        {
            ++generation; pending = awaitingConversion = false; board = null; visitor = null;
            if (panel) { panel.SetActive(false); UnityEngine.Object.Destroy(panel); }
            panel = null; status = notice = null; recruitingButton = null; priorControls.Clear();
            if (blocked) { GUIManager.BlockInput(false); blocked = false; }
        }
        private static void Notice(string message) { if (notice) notice.text = message ?? ""; }
        private static void Message(string text)
        { if (Player.m_localPlayer && !string.IsNullOrEmpty(text)) Player.m_localPlayer.Message(MessageHud.MessageType.Center, text); }
    }
}

