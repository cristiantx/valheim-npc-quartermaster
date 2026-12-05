using System;

namespace ValheimNpcCompanions
{
    public enum StorageButtonMode
    {
        Footer, Header, ShortcutOnly
    }

    public sealed class StorageButtonPlan
    {
        public StorageButtonMode Mode;
        public float PanelHeight;
        public float ButtonX, ButtonY, ButtonWidth, ButtonHeight;
        public float TitleX, TitleWidth;
        public bool AdjustTitle;
    }

    public static class StorageLayoutRules
    {
        private const float PanelPadding = 12f;

        public static StorageButtonPlan Plan(float width, float baseHeight, float gridTop, float gridBottom,
            float availableHeight, float headerLeft, float headerRight)
        {
            if (!Finite(width) || !Finite(baseHeight) || !Finite(gridTop) || !Finite(gridBottom) ||
                !Finite(availableHeight) || !Finite(headerLeft) || !Finite(headerRight) ||
                width <= 0f || baseHeight <= 0f || gridTop < 0f || gridBottom < gridTop || availableHeight <= 0f)
                return ShortcutOnly(0f);

            var neededHeight = Math.Max(baseHeight, gridBottom + 56f);
            if (width >= 260f && neededHeight <= availableHeight)
            {
                return new StorageButtonPlan
                {
                    Mode = StorageButtonMode.Footer,
                    PanelHeight = neededHeight,
                    ButtonX = width - 188f,
                    ButtonY = neededHeight - 44f,
                    ButtonWidth = 176f,
                    ButtonHeight = 32f,
                    AdjustTitle = false
                };
            }

            var left = Clamp(headerLeft, PanelPadding, Math.Max(PanelPadding, width - PanelPadding));
            var right = Clamp(headerRight, PanelPadding, Math.Max(PanelPadding, width - PanelPadding));
            var gapLeft = left + 8f;
            var gapRight = right - 8f;
            var usableGap = Math.Max(0f, gapRight - gapLeft);
            if (width >= 164f && usableGap >= 148f && gridTop >= 44f)
            {
                var buttonWidth = Math.Min(136f, usableGap - 72f);
                var buttonX = gapRight - buttonWidth;
                var titleWidth = Math.Max(0f, buttonX - 8f - gapLeft);
                if (buttonWidth > 0f && titleWidth >= 56f)
                {
                    return new StorageButtonPlan
                    {
                        Mode = StorageButtonMode.Header,
                        PanelHeight = baseHeight,
                        ButtonX = buttonX,
                        ButtonY = 8f,
                        ButtonWidth = buttonWidth,
                        ButtonHeight = 28f,
                        TitleX = gapLeft,
                        TitleWidth = titleWidth,
                        AdjustTitle = true
                    };
                }
            }

            if (gridTop >= 88f && width >= 136f)
            {
                const float compactWidth = 136f;
                return new StorageButtonPlan
                {
                    Mode = StorageButtonMode.Header,
                    PanelHeight = baseHeight,
                    ButtonX = (width - compactWidth) * 0.5f,
                    ButtonY = 46f,
                    ButtonWidth = compactWidth,
                    ButtonHeight = 28f,
                    AdjustTitle = false
                };
            }

            return ShortcutOnly(baseHeight);
        }

        private static StorageButtonPlan ShortcutOnly(float panelHeight)
        {
            return new StorageButtonPlan
            {
                Mode = StorageButtonMode.ShortcutOnly,
                PanelHeight = NonNegative(panelHeight),
                ButtonX = 0f,
                ButtonY = 0f,
                ButtonWidth = 0f,
                ButtonHeight = 0f,
                TitleX = 0f,
                TitleWidth = 0f,
                AdjustTitle = false
            };
        }

        private static float Clamp(float value, float min, float max)
        {
            return value < min ? min : (value > max ? max : value);
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static float NonNegative(float value)
        {
            return Finite(value) && value > 0f ? value : 0f;
        }
    }
}
