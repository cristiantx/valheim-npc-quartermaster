using System;
namespace ValheimNpcCompanions
{
    public static class SettlerPathRules
    {
        public const int MaxDetourAttempts = 3;
        public const float DetourStallSeconds = 3f;
        public static bool CanAttemptDetour(float stalledFor, int attempts, bool grounded)
        { return grounded && stalledFor >= DetourStallSeconds && attempts < MaxDetourAttempts; }

        public static bool ValidDetourEndpoint(float distance, float horizontalError, float heightDifference)
        { return distance >= .65f && distance <= 2.25f && horizontalError <= .35f && Math.Abs(heightDifference) <= .35f; }

        public static bool DetourReached(float horizontalDistance, float heightDifference)
        { return horizontalDistance <= .20f && Math.Abs(heightDifference) <= .35f; }

        public static float CornerTolerance(bool settler, float nativeTolerance)
        { return settler && !float.IsNaN(nativeTolerance) && !float.IsInfinity(nativeTolerance) ? Math.Min(nativeTolerance, .12f) : nativeTolerance; }

        public static float StalledCornerTolerance(float nativeTolerance, int remainingCorners, float horizontal, float vertical)
        {
            // A stalled settler can clear a nearby intermediate corner without
            // treating another floor or the final endpoint as reached.
            if (remainingCorners > 1 && horizontal >= .12f && horizontal < .30f && Math.Abs(vertical) <= .35f &&
                !float.IsNaN(nativeTolerance) && !float.IsInfinity(nativeTolerance))
                return Math.Min(nativeTolerance, .30f);

            return CornerTolerance(true, nativeTolerance);
        }
    }
}
