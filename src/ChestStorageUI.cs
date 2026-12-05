using System;
using System.Linq;
using HarmonyLib;
using Jotunn.Managers;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNpcCompanions
{
    internal static class ChestStorageUI
    {
        private static InventoryGui gui;
        private static Container chest;
        private static RectTransform parent;
        private static GameObject button, frame, summary;
        private static Image originalFrame;
        private static bool originalEnabled, adjustedTitle, titleRichText;
        private static TMP_Text title;
        private static Vector2 titleMin, titleMax, titlePivot, titlePosition, titleSize;
        private static TextOverflowModes titleOverflow;
        private static float summaryAt;
        private static readonly Vector2 TopLeft = new Vector2(0, 1);

        internal static void InventoryShown(InventoryGui currentGui, Container current)
        {
            ClearInventory();
            string reason;
            if (!current || !Player.m_localPlayer || GUIManager.Instance == null ||
                !WorldAccess.Eligible(current, Player.m_localPlayer.GetPlayerID(), out reason)) return;
            gui = currentGui; chest = current;
            parent = AccessTools.Field(typeof(InventoryGui), "m_container").GetValue(gui) as RectTransform;
            if (!parent) { ClearInventory(); return; }
            title = gui.m_containerName;
            if (title) {
                var r = title.rectTransform;
                titleMin = r.anchorMin; titleMax = r.anchorMax; titlePivot = r.pivot;
                titlePosition = r.anchoredPosition; titleSize = r.sizeDelta; titleOverflow = title.overflowMode; titleRichText = title.richText;
            }
            // LateUpdate observes final grid dimensions, including changes by inventory mods.
            var updater = parent.GetComponent<StorageInventoryLayout>() ?? parent.gameObject.AddComponent<StorageInventoryLayout>();
            updater.enabled = true;
        }
        internal static void Open(Container current) { QuartermasterUI.OpenChest(current); }
        internal static void Close() { } // QuartermasterUI exclusively owns editor input.
        internal static void Shutdown() { ClearInventory(); }
        internal static void Tick()
        {
            if (gui && (!chest || !parent || !parent.gameObject.activeInHierarchy || !Player.m_localPlayer ||
                (AccessTools.Field(typeof(InventoryGui), "m_currentContainer").GetValue(gui) as Container) != chest)) ClearInventory();
        }
        private static bool Bounds(RectTransform rect, out Rect bounds)
        {
            bounds = default(Rect);
            if (!rect || !parent) return false;
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            float left = float.MaxValue, right = float.MinValue, top = float.MinValue, bottom = float.MaxValue;
            foreach (var world in corners) {
                var p = parent.InverseTransformPoint(world);
                left = Mathf.Min(left, p.x); right = Mathf.Max(right, p.x);
                top = Mathf.Max(top, p.y); bottom = Mathf.Min(bottom, p.y);
            }
            bounds = new Rect(left - parent.rect.xMin, parent.rect.yMax - top, right - left, top - bottom);
            return true;
        }
        private static void Place(GameObject obj, float x, float y, float w, float h)
        {
            var r = obj.GetComponent<RectTransform>(); r.anchorMin = r.anchorMax = r.pivot = TopLeft;
            r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
        }
        private static float AvailableHeight()
        {
            var canvas = parent.GetComponentInParent<Canvas>();
            var camera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            var point = new Vector3(parent.rect.xMin, parent.rect.yMax, 0);
            var top = RectTransformUtility.WorldToScreenPoint(camera, parent.TransformPoint(point));
            var down = RectTransformUtility.WorldToScreenPoint(camera, parent.TransformPoint(point + Vector3.down));
            var scale = Mathf.Abs(top.y - down.y);
            return scale > .001f ? Mathf.Max(0, (top.y - Screen.safeArea.yMin - 12) / scale) : 0;
        }
        private static bool EnsureFrame(InventoryGrid grid)
        {
            if (frame && originalFrame) return true;
            foreach (var candidate in parent.GetComponentsInChildren<Image>(true)) {
                if (!candidate.enabled || !candidate.gameObject.activeInHierarchy || candidate.transform.IsChildOf(grid.transform)) continue;
                Rect bounds;
                if (!Bounds(candidate.rectTransform, out bounds) || bounds.width < parent.rect.width * .9f || bounds.height < parent.rect.height * .8f) continue;
                originalFrame = candidate; originalEnabled = candidate.enabled;
                frame = new GameObject("QuartermasterChestFrame", typeof(RectTransform), typeof(Image));
                frame.layer = GUIManager.UILayer; frame.transform.SetParent(parent, false); frame.transform.SetAsFirstSibling();
                var image = frame.GetComponent<Image>(); image.sprite = candidate.sprite; image.type = candidate.type;
                image.material = candidate.material; image.color = candidate.color; image.raycastTarget = false;
                image.pixelsPerUnitMultiplier = candidate.pixelsPerUnitMultiplier;
                return true;
            }
            return false;
        }
        internal static void UpdateLayout()
        {
            if (!gui || !chest || !parent || !parent.gameObject.activeInHierarchy) return;
            var grid = AccessTools.Field(typeof(InventoryGui), "m_containerGrid").GetValue(gui) as InventoryGrid;
            if (!grid || !grid.m_gridRoot) return;
            Rect gridBounds, takeBounds, stackBounds;
            if (!Bounds(grid.m_gridRoot, out gridBounds) || !Bounds(gui.m_takeAllButton.GetComponent<RectTransform>(), out takeBounds) ||
                !Bounds(gui.m_stackAllButton.GetComponent<RectTransform>(), out stackBounds)) return;
            var width = parent.rect.width; var height = parent.rect.height; var available = AvailableHeight();
            bool clipped = parent.GetComponentInParent<RectMask2D>() || parent.GetComponentInParent<Mask>();
            if (clipped && gridBounds.yMax + 56 > height) available = Mathf.Min(available, height - 1);
            var plan = StorageLayoutRules.Plan(width, height, gridBounds.yMin, gridBounds.yMax, available, takeBounds.xMax, stackBounds.xMin);
            if (plan.Mode == StorageButtonMode.Footer && !EnsureFrame(grid))
                plan = StorageLayoutRules.Plan(width, height, gridBounds.yMin, gridBounds.yMax, Mathf.Min(available, height - 1), takeBounds.xMax, stackBounds.xMin);
            if (!button) {
                button = GUIManager.Instance.CreateButton("Manage storage", parent, TopLeft, TopLeft, Vector2.zero, 176, 32);
                button.name = "QuartermasterStorageButton";
                button.GetComponent<Button>().onClick.AddListener(() => { var selected = chest; if (!selected) return; gui.Hide(); Open(selected); });
            }
            button.SetActive(plan.Mode != StorageButtonMode.ShortcutOnly);
            if (plan.Mode != StorageButtonMode.ShortcutOnly) Place(button, plan.ButtonX, plan.ButtonY, plan.ButtonWidth, plan.ButtonHeight);
            foreach (var text in button.GetComponentsInChildren<Text>()) { text.fontSize = plan.Mode == StorageButtonMode.Footer ? 16 : 13; text.supportRichText = false; }
            if (frame) frame.SetActive(plan.Mode == StorageButtonMode.Footer);
            if (originalFrame) originalFrame.enabled = plan.Mode == StorageButtonMode.Footer ? false : originalEnabled;
            if (plan.Mode == StorageButtonMode.Footer) {
                // Extend only the decorative frame; never resize the native container or move slots.
                Place(frame, 0, 0, width, plan.PanelHeight);
                if (!summary) {
                    summary = new GameObject("QuartermasterAssignment", typeof(RectTransform), typeof(Text)); summary.layer = GUIManager.UILayer;
                    summary.transform.SetParent(parent, false);
                    var text = summary.GetComponent<Text>(); GUIManager.Instance.ApplyTextStyle(text, new Color(1, .86f, .64f), 15, false);
                    text.supportRichText = false; text.raycastTarget = false; text.alignment = TextAnchor.MiddleLeft;
                    text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Truncate;
                }
                if (Time.unscaledTime >= summaryAt) {
                    summaryAt = Time.unscaledTime + 1f;
                    var assigned = WorldAccess.AssignedNpc(WorldAccess.Key(chest));
                    var obj = WorldAccess.Object(assigned); var npc = obj ? obj.GetComponent<Quartermaster>() : null;
                    var npcData = WorldAccess.Data(assigned);
                    string worker = npc ? npc.DisplayName : "Quartermaster";
                    var config = WorldAccess.IsNpc(npcData) ? WorldAccess.Config(npcData) : null;
                    var rule = config == null ? null : config.Chests.FirstOrDefault(r => r.Id == WorldAccess.Key(chest));
                    string rules = "Mixed source";
                    if (rule != null && rule.Categories.Count > 0) {
                        int extra = rule.Categories.Count - 1 + rule.Items.Count;
                        rules = rule.Categories[0].ToString() + (extra > 0 ? " + " + extra + " rules" : "");
                    } else if (rule != null && rule.Items.Count > 0) rules = rule.Items.Count + " specific items";
                    summary.GetComponent<Text>().text = WorldAccess.IsSeedSupply(WorldAccess.Key(chest)) ? "Seed supply · Reserved for farming" : config != null ? worker + " · " + rules : WorldAccess.SharedSource(WorldAccess.Key(chest)) ? "Shared source · Any settler" : "Unassigned · Manage to set up";
                }
                Place(summary, 16, plan.ButtonY, Mathf.Max(0, plan.ButtonX - 28), 32);
            }
            if (summary) summary.SetActive(plan.Mode == StorageButtonMode.Footer);
            RestoreTitle();
            if (title && plan.AdjustTitle) { Place(title.gameObject, plan.TitleX, 5, plan.TitleWidth, 32); title.overflowMode = TextOverflowModes.Ellipsis; adjustedTitle = true; }
            var name = WorldAccess.ChestName(WorldAccess.Key(chest));
            if (title && name.Length > 0) { title.richText = false; title.text = name; }
        }
        private static void RestoreTitle()
        {
            if (!adjustedTitle || !title) return;
            var r = title.rectTransform; r.anchorMin = titleMin; r.anchorMax = titleMax; r.pivot = titlePivot;
            r.anchoredPosition = titlePosition; r.sizeDelta = titleSize; title.overflowMode = titleOverflow; adjustedTitle = false;
        }
        private static void ClearInventory()
        {
            RestoreTitle(); if (title) title.richText = titleRichText;
            if (originalFrame) originalFrame.enabled = originalEnabled;
            foreach (var obj in new[] { button, summary, frame }) if (obj) { obj.SetActive(false); UnityEngine.Object.Destroy(obj); }
            if (parent) { var updater = parent.GetComponent<StorageInventoryLayout>(); if (updater) updater.enabled = false; }
            button = summary = frame = null; originalFrame = null; title = null; parent = null; chest = null; gui = null;
            summaryAt = 0;
        }
    }
    public sealed class StorageInventoryLayout : MonoBehaviour
    {
        private void LateUpdate() { ChestStorageUI.UpdateLayout(); }
    }
    [HarmonyPatch(typeof(InventoryGui), "Show")]
    internal static class ChestStorageButton
    {
        private static void Postfix(InventoryGui __instance, Container container) { ChestStorageUI.InventoryShown(__instance, container); }
    }
}

