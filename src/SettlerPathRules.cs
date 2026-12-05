using System;
namespace ValheimNpcCompanions
{
    public static class SettlerPathRules
    {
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
