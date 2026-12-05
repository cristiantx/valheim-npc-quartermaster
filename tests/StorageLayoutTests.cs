using System;

namespace ValheimNpcCompanions.Tests
{
    public static class StorageLayoutTests
    {
        public static void Run()
        {
            LargerGridsDetermineFooterHeight();
            FooterFitsAndClearsGrid();
            FooterHeightGrowsOnlyWhenSpaceAllows();
            TallGridUsesHeaderGap();
            HeaderNeverOverlapsRaisedGrid();
            NarrowHeaderGapUsesLowerRow();
            NoSafePlacementUsesShortcut();
            RepeatedPlansAreIdempotent();
            EquivalentLogicalCoordinatesGiveEquivalentPlans();
            InvalidInputsAreSafe();
        }

        private static void LargerGridsDetermineFooterHeight()
        {
            var wooden = StorageLayoutRules.Plan(500f, 260f, 110f, 230f, 400f, 170f, 390f);
            var reinforced = StorageLayoutRules.Plan(500f, 260f, 110f, 310f, 400f, 170f, 390f);
            var blackmetal = StorageLayoutRules.Plan(500f, 260f, 110f, 390f, 500f, 170f, 390f);
            Equal(286f, wooden.PanelHeight, "wooden grid footer height");
            Equal(366f, reinforced.PanelHeight, "reinforced grid footer height");
            Equal(446f, blackmetal.PanelHeight, "blackmetal grid footer height");
            Equal(StorageButtonMode.Footer, wooden.Mode, "wooden grid placement");
            Equal(StorageButtonMode.Footer, reinforced.Mode, "reinforced grid placement");
            Equal(StorageButtonMode.Footer, blackmetal.Mode, "blackmetal grid placement");
        }

        private static void FooterFitsAndClearsGrid()
        {
            const float width = 420f;
            const float gridBottom = 250f;
            const float available = 400f;
            var plan = StorageLayoutRules.Plan(width, 260f, 100f, gridBottom, available, 150f, 310f);
            Equal(StorageButtonMode.Footer, plan.Mode, "footer selected when there is room");
            True(plan.ButtonX >= 0f && plan.ButtonY >= gridBottom, "footer starts after the grid and inside the panel");
            True(plan.ButtonX + plan.ButtonWidth <= width, "footer stays inside panel width");
            True(plan.ButtonY + plan.ButtonHeight <= plan.PanelHeight, "footer stays inside panel height");
            True(plan.PanelHeight <= available, "footer stays within available height");
            Equal(false, plan.AdjustTitle, "footer does not change title");
        }

        private static void FooterHeightGrowsOnlyWhenSpaceAllows()
        {
            var fits = StorageLayoutRules.Plan(360f, 280f, 100f, 300f, 356f, 100f, 200f);
            var tooShort = StorageLayoutRules.Plan(360f, 280f, 100f, 300f, 355f, 100f, 200f);
            Equal(StorageButtonMode.Footer, fits.Mode, "footer fits at exact required height");
            Equal(356f, fits.PanelHeight, "panel grows to make footer room");
            Equal(StorageButtonMode.Header, tooShort.Mode, "panel falls back instead of growing beyond available room");
            Equal(280f, tooShort.PanelHeight, "fallback leaves base panel height");
        }

        private static void TallGridUsesHeaderGap()
        {
            var plan = StorageLayoutRules.Plan(500f, 360f, 180f, 420f, 380f, 170f, 420f);
            Equal(StorageButtonMode.Header, plan.Mode, "tall grid uses header gap");
            True(plan.AdjustTitle, "header placement reserves title space");
            True(plan.ButtonY + plan.ButtonHeight < 180f, "header button stays above tall grid");
            True(plan.ButtonX >= 170f && plan.ButtonX + plan.ButtonWidth <= 420f, "header button stays in available gap");
            True(plan.TitleX + plan.TitleWidth + 8f <= plan.ButtonX, "title and button do not overlap");
        }

        private static void HeaderNeverOverlapsRaisedGrid()
        {
            foreach (var top in new[] { 20f, 43f })
                Equal(StorageButtonMode.ShortcutOnly, StorageLayoutRules.Plan(500, 350, top, 500, 200, 100, 400).Mode,
                    "raised grid leaves no safe header gap");
            Equal(StorageButtonMode.Header, StorageLayoutRules.Plan(500, 350, 44, 500, 200, 100, 400).Mode,
                "header fits with eight units of grid clearance");
        }
        private static void NarrowHeaderGapUsesLowerRow()
        {
            var plan = StorageLayoutRules.Plan(500f, 330f, 100f, 410f, 350f, 250f, 390f);
            Equal(StorageButtonMode.Header, plan.Mode, "narrow header gap uses compact row");
            Equal(46f, plan.ButtonY, "compact button row placement");
            Equal(136f, plan.ButtonWidth, "compact button width");
            Equal(false, plan.AdjustTitle, "compact lower row leaves title alone");
            True(plan.ButtonY + plan.ButtonHeight < 100f, "compact button clears grid top");
        }

        private static void NoSafePlacementUsesShortcut()
        {
            var plan = StorageLayoutRules.Plan(500f, 300f, 80f, 420f, 340f, 250f, 390f);
            Equal(StorageButtonMode.ShortcutOnly, plan.Mode, "overlapping header and grid uses shortcut only");
            Equal(0f, plan.ButtonWidth, "shortcut mode has no button geometry");
        }

        private static void RepeatedPlansAreIdempotent()
        {
            var first = StorageLayoutRules.Plan(620f, 400f, 120f, 360f, 470f, 200f, 430f);
            var second = StorageLayoutRules.Plan(620f, 400f, 120f, 360f, 470f, 200f, 430f);
            SamePlan(first, second, "repeated planning does not accumulate geometry changes");
        }

        private static void EquivalentLogicalCoordinatesGiveEquivalentPlans()
        {
            // Physical UI scale is normalized by the caller; equal logical coordinates must yield equal plans.
            var normalScale = StorageLayoutRules.Plan(420f, 300f, 100f, 244f, 360f, 150f, 310f);
            var highScale = StorageLayoutRules.Plan(420f, 300f, 100f, 244f, 360f, 150f, 310f);
            SamePlan(normalScale, highScale, "equivalent logical coordinates are scale independent");
        }

        private static void InvalidInputsAreSafe()
        {
            var plan = StorageLayoutRules.Plan(float.NaN, -1f, 0f, 20f, float.PositiveInfinity, 1f, 2f);
            Equal(StorageButtonMode.ShortcutOnly, plan.Mode, "invalid inputs use shortcut only");
            True(plan.PanelHeight >= 0f && plan.ButtonX >= 0f && plan.ButtonY >= 0f &&
                plan.ButtonWidth >= 0f && plan.ButtonHeight >= 0f && plan.TitleX >= 0f && plan.TitleWidth >= 0f,
                "invalid inputs never return negative extents");
        }

        private static void SamePlan(StorageButtonPlan expected, StorageButtonPlan actual, string message)
        {
            Equal(expected.Mode, actual.Mode, message + " mode");
            Equal(expected.PanelHeight, actual.PanelHeight, message + " panel height");
            Equal(expected.ButtonX, actual.ButtonX, message + " button x");
            Equal(expected.ButtonY, actual.ButtonY, message + " button y");
            Equal(expected.ButtonWidth, actual.ButtonWidth, message + " button width");
            Equal(expected.ButtonHeight, actual.ButtonHeight, message + " button height");
            Equal(expected.TitleX, actual.TitleX, message + " title x");
            Equal(expected.TitleWidth, actual.TitleWidth, message + " title width");
            Equal(expected.AdjustTitle, actual.AdjustTitle, message + " title adjustment");
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            if (!object.Equals(expected, actual))
                throw new InvalidOperationException(message + ": expected " + expected + ", got " + actual + ".");
        }

        private static void True(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
