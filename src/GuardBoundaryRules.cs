using System;
namespace ValheimNpcCompanions
{
    public static class GuardBoundaryRules
    {
        public static float AlertRange(float original, float homeRadius, bool guarding)
        {
            if (!guarding) return original;
            return float.IsNaN(homeRadius) || float.IsInfinity(homeRadius) ? original : Math.Max(10f, Math.Min(200f, homeRadius));
        }
    }
}
