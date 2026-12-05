using System;
namespace ValheimNpcCompanions
{
    public static class SourceRules
    {
        public static bool CanCollect(bool shared, bool assigned, bool hasHome, float distance, float radius)
        { return shared && !assigned && hasHome && !float.IsNaN(distance) && !float.IsInfinity(distance) && radius >= 10 && radius <= 200 && distance >= 0 && distance <= radius; }
        public static bool CanChange(bool reserved, bool assigned, bool configSaving, int expectedRevision, int actualRevision)
        { return !reserved && !assigned && !configSaving && expectedRevision == actualRevision; }
    }
}
