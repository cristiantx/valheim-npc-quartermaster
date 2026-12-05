using System;

namespace ValheimNpcCompanions.Tests
{
    public static class NpcCareRulesTests
    {
        public static void Run()
        {
            SlotLayout();
            FoodRequiresFinitePositiveValues();
            EatingRequiresEligibleOwnerAndState();
            ElapsedTimeIsBoundedAndHasNoCatchUp();
            HealingUsesNativeTenSecondRegenAndRestMultiplier();
        }

        private static void SlotLayout()
        {
            Equal(2, NpcCareRules.FoodSlot, "food slot");
            Equal(3, NpcCareRules.CargoSlot, "cargo slot");
            Equal(4, NpcCareRules.Width, "inventory width");
        }

        private static void FoodRequiresFinitePositiveValues()
        {
            True(NpcCareRules.IsFood(1f, 2f, 3f), "positive finite food values accepted");
            False(NpcCareRules.IsFood(0f, 2f, 3f), "zero food health rejected");
            False(NpcCareRules.IsFood(1f, 0f, 3f), "zero regen rejected");
            False(NpcCareRules.IsFood(1f, 2f, 0f), "zero duration rejected");
            False(NpcCareRules.IsFood(-1f, 2f, 3f), "negative food health rejected");
            False(NpcCareRules.IsFood(1f, float.PositiveInfinity, 3f), "infinite regen rejected");
            False(NpcCareRules.IsFood(float.NaN, 2f, 3f), "NaN food health rejected");
            False(NpcCareRules.IsFood(1f, 2f, float.NegativeInfinity), "infinite duration rejected");
        }

        private static void EatingRequiresEligibleOwnerAndState()
        {
            True(NpcCareRules.ShouldEat(true, false, false, 50f, 100f, false, true), "eligible NPC eats");
            False(NpcCareRules.ShouldEat(false, false, false, 50f, 100f, false, true), "non-owner does not eat");
            False(NpcCareRules.ShouldEat(true, true, false, 50f, 100f, false, true), "busy NPC does not eat");
            False(NpcCareRules.ShouldEat(true, false, true, 50f, 100f, false, true), "NPC in combat does not eat");
            False(NpcCareRules.ShouldEat(true, false, false, 100f, 100f, false, true), "full-health NPC does not eat");
            False(NpcCareRules.ShouldEat(true, false, false, 99.995f, 100f, false, true), "health threshold prevents negligible heal");
            False(NpcCareRules.ShouldEat(true, false, false, 50f, 0f, false, true), "nonpositive max health rejected");
            False(NpcCareRules.ShouldEat(true, false, false, 50f, 100f, true, true), "active food buff prevents eating");
            False(NpcCareRules.ShouldEat(true, false, false, 50f, 100f, false, false), "missing food prevents eating");
        }

        private static void ElapsedTimeIsBoundedAndHasNoCatchUp()
        {
            Equal(2d, NpcCareRules.EffectiveDelta(10d, 12d), "ordinary elapsed time");
            Equal(0d, NpcCareRules.EffectiveDelta(12d, 10d), "clock moving backward yields no healing");
            Equal(0d, NpcCareRules.EffectiveDelta(10d, 10d), "no elapsed time yields no healing");
            Equal(5d, NpcCareRules.EffectiveDelta(10d, 100d), "offline or reload catch-up is capped at five seconds");
            Equal(0d, NpcCareRules.EffectiveDelta(double.NaN, 12d), "invalid saved time yields no catch-up");
        }

        private static void HealingUsesNativeTenSecondRegenAndRestMultiplier()
        {
            Equal(2f, NpcCareRules.HealAmount(4f, 5f, false), "regen is per ten seconds and elapsed caps at five seconds");
            Equal(4f, NpcCareRules.HealAmount(4f, 5f, true), "resting doubles healing");
            Equal(0f, NpcCareRules.HealAmount(4f, 0f, false), "zero elapsed yields no heal");
            Equal(0f, NpcCareRules.HealAmount(float.PositiveInfinity, 1f, false), "invalid regen yields no heal");
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            if (!object.Equals(expected, actual))
                throw new InvalidOperationException(message + ": expected " + expected + ", got " + actual + ".");
        }

        private static void True(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }

        private static void False(bool value, string message)
        {
            if (value) throw new InvalidOperationException(message);
        }
    }
}
