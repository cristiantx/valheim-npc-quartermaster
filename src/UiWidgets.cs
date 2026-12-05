using System;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNpcCompanions
{
    internal static class UiWidgets
    {
        internal static readonly Vector2 TopLeft = new Vector2(0, 1);
        internal static readonly Color Gold = new Color(1f, .86f, .64f);
        internal static GameObject Box(Transform parent, string name, float x, float y, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform)); go.layer = GUIManager.UILayer;
            go.transform.SetParent(parent, false); Place(go, x, y, w, h); return go;
        }
        internal static void Place(GameObject go, float x, float y, float w, float h)
        {
            var rect = go.GetComponent<RectTransform>(); rect.anchorMin = rect.anchorMax = rect.pivot = TopLeft;
            rect.anchoredPosition = new Vector2(x, -y); rect.sizeDelta = new Vector2(w, h);
        }
        internal static void Clear(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--) {
                var go = parent.GetChild(i).gameObject; go.SetActive(false); UnityEngine.Object.Destroy(go);
            }
        }
        internal static Text Label(Transform parent, string value, float x, float y, float w, float h, int size = 18)
        {
            var go = Box(parent, "Label", x, y, w, h); var text = go.AddComponent<Text>();
            GUIManager.Instance.ApplyTextStyle(text, Gold, size, false);
            text.text = value ?? ""; text.supportRichText = false; text.raycastTarget = false;
            text.alignment = TextAnchor.UpperLeft; text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate; return text;
        }
        internal static Button Button(Transform parent, string value, float x, float y, float w, float h, Action click)
        {
            var go = GUIManager.Instance.CreateButton(value, parent, TopLeft, TopLeft, Vector2.zero, w, h);
            Place(go, x, y, w, h); var button = go.GetComponent<Button>(); button.onClick.AddListener(() => click());
            foreach (var text in go.GetComponentsInChildren<Text>()) { text.supportRichText = false; text.fontSize = 16; }
            return button;
        }
        internal static InputField Field(Transform parent, string value, string placeholder, float x, float y, float w, float h)
        {
            var go = GUIManager.Instance.CreateInputField(parent, TopLeft, TopLeft, Vector2.zero,
                InputField.ContentType.Standard, placeholder, 16, w, h);
            Place(go, x, y, w, h); var input = go.GetComponent<InputField>();
            input.characterLimit = 32; if (input.textComponent) input.textComponent.supportRichText = false;
            input.text = value ?? ""; return input;
        }
        internal static void RoomyDropdown(Dropdown dropdown)
        {
            if (!dropdown || !dropdown.template || !dropdown.itemText) return;
            const float rowHeight = 44f;
            var item = dropdown.itemText.GetComponentInParent<Toggle>(true);
            if (!item) return;
            var itemRect = item.GetComponent<RectTransform>();
            var content = itemRect.parent as RectTransform;
            itemRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, rowHeight);
            itemRect.anchoredPosition = Vector2.zero;
            if (content) content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, rowHeight + 8);
            dropdown.template.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Clamp(dropdown.options.Count, 1, 6) * rowHeight + 8);
            // The whole 44px row receives input; inset its native highlight to add a visible gap.
            var hit = item.GetComponent<Image>();
            if (!hit) { hit = item.gameObject.AddComponent<Image>(); hit.color = Color.clear; }
            hit.raycastTarget = true;
            if (item.targetGraphic && item.targetGraphic != hit) {
                var background = item.targetGraphic.rectTransform;
                background.anchorMin = Vector2.zero; background.anchorMax = Vector2.one;
                background.offsetMin = new Vector2(0, 2); background.offsetMax = new Vector2(0, -2);
            }
            var text = dropdown.itemText;
            text.alignment = TextAnchor.MiddleLeft; text.supportRichText = false;
            text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(28, 4); text.rectTransform.offsetMax = new Vector2(-12, -4);
            if (dropdown.captionText) dropdown.captionText.supportRichText = false;
        }
        internal static Toggle Check(Transform parent, bool on, float x, float y, Action<bool> change)
        {
            var go = GUIManager.Instance.CreateToggle(parent, 26, 26); Place(go, x, y, 26, 26);
            var toggle = go.GetComponent<Toggle>(); toggle.isOn = on;
            foreach (var text in go.GetComponentsInChildren<Text>()) text.gameObject.SetActive(false);
            toggle.onValueChanged.AddListener(value => change(value)); return toggle;
        }
        internal static void Icon(Transform parent, Sprite sprite, float x, float y, float size)
        {
            if (!sprite) return;
            var image = Box(parent, "Icon", x, y, size, size).AddComponent<Image>();
            image.sprite = sprite; image.preserveAspect = true; image.raycastTarget = false;
        }
        // Keep native toggle navigation and make the whole labelled row clickable.
        internal static Toggle CheckRow(Transform parent, string label, bool on, float x, float y, float width, float height, Action<bool> change, Sprite icon = null, string detail = null)
        {
            var row = Box(parent, "RuleChoice", x, y, width, height);
            var background = row.AddComponent<Image>();
            var selected = new Color(.63f, .40f, .13f, .42f);
            var idle = new Color(.08f, .06f, .04f, .22f);
            background.color = on ? selected : idle;
            var button = row.AddComponent<Button>(); button.targetGraphic = background;
            var toggle = Check(row.transform, on, 4, (height - 32) / 2, value => {
                background.color = value ? selected : idle; change(value);
            });
            Place(toggle.gameObject, 4, (height - 32) / 2, 32, 32);
            float textX = icon ? 84 : 44;
            if (icon) Icon(row.transform, icon, 42, (height - 34) / 2, 34);
            Label(row.transform, label, textX, detail == null ? (height - 26) / 2 : 0, width - textX - 4, 25, 17);
            if (detail != null) Label(row.transform, detail, textX, 24, width - textX - 4, 20, 14);
            button.onClick.AddListener(() => { if (toggle && toggle.interactable) toggle.isOn = !toggle.isOn; });
            return toggle;
        }
        internal static void Line(Transform parent, float x, float y, float width)
        {
            var image = Box(parent, "Divider", x, y, width, 1).AddComponent<Image>();
            image.color = new Color(.80f, .59f, .30f, .55f); image.raycastTarget = false;
        }
        internal sealed class ListView
        {
            internal readonly ScrollRect Scroll;
            private readonly RectTransform content;
            private readonly float width, height, rowHeight;
            private int count, first = -1;
            private Action<Transform, int, float> draw;
            internal ListView(Transform parent, string name, float x, float y, float w, float h, float row)
            {
                width = w - 24; height = h; rowHeight = row;
                var go = GUIManager.Instance.CreateScrollView(parent, false, true, 10, 2,
                    GUIManager.Instance.ValheimScrollbarHandleColorBlock, new Color(.12f, .09f, .06f, .8f), w, h);
                go.name = name; Place(go, x, y, w, h);
                // Jotunn returns a Canvas wrapper; the ScrollRect is on its child Scroll View.
                Scroll = go.GetComponentInChildren<ScrollRect>(); content = Scroll.content;
                var scrollRect = Scroll.GetComponent<RectTransform>();
                scrollRect.anchorMin = Vector2.zero; scrollRect.anchorMax = Vector2.one;
                scrollRect.offsetMin = scrollRect.offsetMax = Vector2.zero;
                Scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
                Place(Scroll.viewport.gameObject, 0, 0, w - 20, h);
                foreach (var child in go.GetComponentsInChildren<Transform>()) child.gameObject.layer = GUIManager.UILayer;
                Scroll.horizontal = false; Scroll.vertical = true; Scroll.movementType = ScrollRect.MovementType.Clamped;
                Scroll.scrollSensitivity = 28; Scroll.inertia = false;
                // Position fixed-height pooled rows ourselves rather than laying out the entire item database.
                foreach (var layout in content.GetComponents<LayoutGroup>()) { layout.enabled = false; UnityEngine.Object.Destroy(layout); }
                var fitter = content.GetComponent<ContentSizeFitter>(); if (fitter) { fitter.enabled = false; UnityEngine.Object.Destroy(fitter); }
                content.anchorMin = content.anchorMax = content.pivot = TopLeft;
                content.anchoredPosition = Vector2.zero;
                var background = Scroll.GetComponent<Image>(); if (background) background.color = new Color(.12f,.10f,.08f,.72f);
                var mask = Scroll.GetComponent<Mask>(); if (mask) mask.showMaskGraphic = true;
                Scroll.onValueChanged.AddListener(value => Render(false));
            }
            internal void Set(int length, Action<Transform, int, float> renderer, bool reset = true)
            {
                count = length; draw = renderer; first = -1;
                content.sizeDelta = new Vector2(width, Math.Max(height, count * rowHeight));
                if (reset) { Scroll.StopMovement(); content.anchoredPosition = Vector2.zero; Scroll.verticalNormalizedPosition = 1; }
                else content.anchoredPosition = new Vector2(0, Mathf.Clamp(content.anchoredPosition.y, 0, Math.Max(0, count * rowHeight - height)));
                Render(true);
            }
            private void Render(bool force)
            {
                if (!content || draw == null) return;
                int start = Math.Max(0, Math.Min(Math.Max(0, count - 1), (int)(Math.Max(0, content.anchoredPosition.y) / rowHeight)));
                if (!force && start == first) return; first = start;
                Clear(content);
                int end = Math.Min(count, start + (int)Math.Ceiling(height / rowHeight) + 2);
                for (int i = start; i < end; i++) {
                    var row = Box(content, "Row " + i, 0, i * rowHeight, width, rowHeight);
                    draw(row.transform, i, width);
                }
            }
        }
    }
}
