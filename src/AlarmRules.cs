using System;
using System.Collections.Generic;
using System.Linq;
namespace ValheimNpcCompanions
{
    public static class AlarmRules
    {
        public static string ActiveTokens(IEnumerable<string> active, IEnumerable<string> ignored)
        { var excluded = new HashSet<string>(ignored ?? new string[0], StringComparer.Ordinal); return string.Join("|", active.Where(t => !string.IsNullOrEmpty(t) && !excluded.Contains(t)).Distinct().OrderBy(t => t, StringComparer.Ordinal)); }
        public static bool CanStandDown(bool observed, bool enemy, float clearSince, float now)
        { return observed && !enemy && clearSince >= 0 && now - clearSince >= 10f; }
        public static bool CanApply(string current, string expected)
        { return string.Equals(current, expected, StringComparison.Ordinal); }
        public static bool SnapshotFresh(float received, float now)
        { return received >= 0 && now >= received && now - received <= 5f; }
    }
}
