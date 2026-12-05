using System;
namespace ValheimNpcCompanions
{
    public static class BlockedCargoRules
    {
        public static bool MayReturn(bool provenanceMatches, bool sourceAvailable, bool assignedToAnother, bool inRange)
        { return provenanceMatches && sourceAvailable && !assignedToAnother && inRange; }
        public static bool CoolingDown(string prefab, string returnedPrefab, double until, double now)
        {
            return !string.IsNullOrEmpty(prefab) && prefab == returnedPrefab && !double.IsNaN(until) && !double.IsInfinity(until) &&
                !double.IsNaN(now) && !double.IsInfinity(now) && until > now && until - now <= 5.5;
        }
    }
}
