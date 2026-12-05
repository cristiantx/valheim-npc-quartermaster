using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
namespace ValheimNpcCompanions
{
    internal static class NpcInventoryLabels
    {
        private static GameObject root;
        private static Text detail, equipmentTitle;
        private static readonly List<Text> labels = new List<Text>();
        private static readonly Dictionary<RectTransform, Vector2> originals = new Dictionary<RectTransform, Vector2>();
        private static InventoryGrid activeGrid;
        private static readonly System.Reflection.FieldInfo Grid = AccessTools.Field(typeof(InventoryGui), "m_containerGrid");
        private static readonly System.Reflection.FieldInfo Elements = AccessTools.Field(typeof(InventoryGrid), "m_elements");
        private static readonly System.Reflection.FieldInfo Spacing = AccessTools.Field(typeof(InventoryGrid), "m_elementSpace");
        internal static void Show(Quartermaster npc, bool ready)
        {
            if (!InventoryGui.instance) return;
            var grid = Grid.GetValue(InventoryGui.instance) as InventoryGrid;
            if (!grid || !grid.m_gridRoot) return;
            if (activeGrid && activeGrid != grid) Hide();
            activeGrid = grid;
            if (!root) {
                root = UiWidgets.Box(grid.m_gridRoot, "QuartermasterInventoryGroups", 0, 0, 1, 1);
                foreach (var name in new[] { "Weapon", "Shield", "Food", "Cargo" })
                    labels.Add(UiWidgets.Label(root.transform, name, 0, 0, 70, 22, 14));
                equipmentTitle = UiWidgets.Label(root.transform, "Equipment", 0, 0, 140, 22, 16);
                detail = UiWidgets.Label(root.transform, "", 0, 0, 400, 64, 14);
            }
            detail.text = ready ? NpcCare.Summary(npc) + "\nTake cargo out to cancel its delivery." : "Syncing inventory… please wait.";
            Apply(grid);
        }
        internal static void Apply(InventoryGrid grid)
        {
            if (!root || grid != activeGrid) return;
            var elements = Elements.GetValue(grid) as IList;
            if (elements == null || elements.Count != 4) return;
            var slots = new RectTransform[4];
            for (int i = 0; i < 4; i++) {
                var element = elements[i] as Component;
                if (!element || !(element.transform is RectTransform)) return;
                slots[i] = (RectTransform)element.transform;
                if (!originals.ContainsKey(slots[i])) originals.Add(slots[i], slots[i].anchoredPosition);
            }
            var space = (float)Spacing.GetValue(grid);
            var gap = space * .45f;
            // Keep native element order and coordinates. Hit testing uses element
            // rectangles, so moving the buttons preserves native drag/drop.
            var center = (originals[slots[0]].x + originals[slots[3]].x) * .5f;
            var left = center - (3 * space + 2 * gap) * .5f;
            for (int i = 0; i < 4; i++) {
                var position = originals[slots[i]];
                position.x = left + i * space + (i >= 2 ? gap : 0) + (i >= 3 ? gap : 0);
                slots[i].anchoredPosition = position;
                var bounds = Bounds(slots[i]);
                UiWidgets.Place(labels[i].gameObject, bounds.xMin, bounds.yMin - 25, bounds.width, 22);
                labels[i].alignment = TextAnchor.MiddleCenter;
            }
            var first = Bounds(slots[0]); var second = Bounds(slots[1]); var last = Bounds(slots[3]);
            UiWidgets.Place(equipmentTitle.gameObject, first.xMin, first.yMin - 49, second.xMax - first.xMin, 22);
            equipmentTitle.alignment = TextAnchor.MiddleCenter;
            // Status spans the actual grouped row, with enough height for wrapping.
            UiWidgets.Place(detail.gameObject, first.xMin, first.yMax + 16, last.xMax - first.xMin, 64);
        }
        private static Rect Bounds(RectTransform slot)
        {
            var corners = new Vector3[4]; slot.GetWorldCorners(corners);
            var topLeft = root.transform.InverseTransformPoint(corners[1]);
            var bottomRight = root.transform.InverseTransformPoint(corners[3]);
            return Rect.MinMaxRect(topLeft.x, -topLeft.y, bottomRight.x, -bottomRight.y);
        }
        internal static void Hide()
        {
            foreach (var pair in originals) if (pair.Key) pair.Key.anchoredPosition = pair.Value;
            originals.Clear(); labels.Clear(); activeGrid = null;
            if (root) { root.SetActive(false); Object.Destroy(root); }
            root = null; detail = equipmentTitle = null;
        }
    }
    [HarmonyPatch(typeof(InventoryGrid), "UpdateGui")]
    internal static class NpcInventoryGroupedLayout
    {
        private static void Postfix(InventoryGrid __instance) { NpcInventoryLabels.Apply(__instance); }
    }
}
