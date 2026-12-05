using System;

namespace ValheimNpcCompanions
{
    /// <summary>Pure policy for NPC food selection and passive healing.</summary>
    public static class NpcCareRules
    {
        public const int FoodSlot = 2;
        public const int CargoSlot = 3;
        public const int Width = 4;

        public static bool IsFood(float foodHealth, float regen, float duration)
        {
            return IsFinite(foodHealth) && foodHealth > 0f &&
                IsFinite(regen) && regen > 0f &&
                IsFinite(duration) && duration > 0f;
        }

        public static bool ShouldEat(bool owner, bool busy, bool inCombat,
            float health, float maxHealth, bool buffActive, bool hasFood)
        {
            return owner && !busy && !inCombat && health < maxHealth - 0.01f &&
                maxHealth > 0f && !buffActive && hasFood;
        }

        /// <summary>Caps a live update interval at five seconds. The component resets its clock on load and ownership changes.</summary>
        public static double EffectiveDelta(double last, double now)
        {
            if (double.IsNaN(last) || double.IsInfinity(last) ||
                double.IsNaN(now) || double.IsInfinity(now))
                return 0d;
            return Math.Max(0d, Math.Min(5d, now - last));
        }

        /// <summary>Calculates healing from the native food regen value, which is expressed per ten seconds.</summary>
        public static float HealAmount(float regen, float elapsed, bool resting)
        {
            if (!IsFinite(regen) || regen <= 0f || !IsFinite(elapsed) || elapsed <= 0f)
                return 0f;
            var cappedElapsed = Math.Min(5f, elapsed);
            return regen * cappedElapsed / 10f * (resting ? 2f : 1f);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
