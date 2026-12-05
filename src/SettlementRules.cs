using System;
using System.Collections.Generic;
using System.Linq;
namespace ValheimNpcCompanions
{
    public sealed class SettlementChest
    {
        public string Id, Name;
        public float X, Y, Z;
        public bool Missing, Related;
    }
    public sealed class SettlementEntry
    {
        public string Id, Name, Activity, Problems, Cargo, Food;
        public float X, Y, Z, Health, MaxHealth;
        public bool HasHome;
        public List<SettlementChest> Chests = new List<SettlementChest>();
    }
    public static class SettlementRules
    {
        public static string Plain(string text, int limit = 160)
        {
            var clean = (text ?? "").Replace("<", "").Replace(">", "").Replace('\r', ' ');
            return clean.Length > limit ? clean.Substring(0, limit) : clean;
        }
        public static bool BlockedByTextInput(bool overviewOpen, bool textInputReportedVisible)
        { return !overviewOpen && textInputReportedVisible; }
        public static bool NeedsAttention(SettlementEntry entry)
        { return !entry.HasHome || !string.IsNullOrWhiteSpace(entry.Problems) || (entry.Activity ?? "").IndexOf("Blocked", StringComparison.OrdinalIgnoreCase) >= 0; }
        public static List<SettlementEntry> Order(IEnumerable<SettlementEntry> entries, string search, bool attentionOnly)
        {
            return entries.Where(e => e != null && (!attentionOnly || NeedsAttention(e)) &&
                (string.IsNullOrWhiteSpace(search) || (e.Name ?? "").IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0))
                .OrderByDescending(NeedsAttention).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Id, StringComparer.Ordinal).ToList();
        }
        public static bool Related(string problems, string name)
        { return !string.IsNullOrWhiteSpace(name) && name != "chest" && (problems ?? "").IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0; }
        public static bool Valid(SettlementEntry e)
        {
            return e != null && !string.IsNullOrWhiteSpace(e.Id) && e.Id.Length <= 80 &&
                Finite(e.X) && Finite(e.Y) && Finite(e.Z) && Finite(e.Health) && Finite(e.MaxHealth) &&
                e.Chests != null && e.Chests.All(c => c != null && Finite(c.X) && Finite(c.Y) && Finite(c.Z));
        }
        private static bool Finite(float n) { return !float.IsNaN(n) && !float.IsInfinity(n); }
    }
}

