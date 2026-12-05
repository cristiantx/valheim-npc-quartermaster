using System;
namespace ValheimNpcCompanions.Tests
{
    public static class GuardBoundaryRulesTests
    {
        private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        public static void Run()
        {
            Check(GuardBoundaryRules.AlertRange(20, 30, true) == 30, "Default home radius cannot be cut off by the skeleton patrol leash");
            Check(GuardBoundaryRules.AlertRange(20, 100, true) == 100, "Configured larger bases retain patrol targets");
            Check(GuardBoundaryRules.AlertRange(20, 10, true) == 10, "A smaller boundary is respected");
            Check(GuardBoundaryRules.AlertRange(20, 200, false) == 20, "Stand-down restores native range");
            Check(GuardBoundaryRules.AlertRange(35, 100, false) == 35, "Restore preserves the actual original value");
            Check(GuardBoundaryRules.AlertRange(20, float.NaN, true) == 20, "Malformed radius does not poison native AI");
            Check(GuardBoundaryRules.AlertRange(20, 1000, true) == 200, "Guard range bounded to supported home radius");
        }
    }
}
