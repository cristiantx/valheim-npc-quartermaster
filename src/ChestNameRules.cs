using System;
using System.Collections.Generic;
using System.Linq;
namespace ValheimNpcCompanions
{
    public static class ChestNameRules
    {
        public static bool Ready(bool acknowledged, bool ownerMatches, string expectedName, string actualName, string operation, string savedOperation, uint committed, uint current)
        {
            return acknowledged && ownerMatches && !string.IsNullOrEmpty(operation) && operation == savedOperation &&
                string.Equals(expectedName, actualName, StringComparison.Ordinal) && unchecked((int)(current - committed)) >= 0;
        }
        public static bool MayApply(string before, string current, string operation, string savedOperation, string desired, int expectedRevision, int savedRevision)
        {
            return !string.IsNullOrEmpty(operation) && (operation == savedOperation
                ? string.Equals(desired, current, StringComparison.Ordinal)
                : expectedRevision == savedRevision && string.Equals(before, current, StringComparison.Ordinal));
        }
        // onValueChanged is the durable edit draft. A deactivated/rebuilt Unity
        // field can show its old value; it must not overwrite an already staged edit.
        public static string SaveValue(string visible, bool hasStaged, string staged)
        { return (hasStaged ? staged : visible) ?? ""; }
        public static List<KeyValuePair<string, string>> SnapshotRenames(IDictionary<string, string> staged, Func<string, string> currentName)
        {
            var pending = new List<KeyValuePair<string, string>>();
            foreach (var pair in staged) {
                var value = (pair.Value ?? "").Trim();
                if (!string.Equals(value, currentName(pair.Key), StringComparison.Ordinal))
                    pending.Add(new KeyValuePair<string, string>(pair.Key, value));
            }
            return pending;
        }
        public static bool ConfigurationChanged(QuartermasterConfig before, QuartermasterConfig after)
        {
            if (before == null || after == null) return before != after;
            if (before.Role != after.Role || before.SeedChest != after.SeedChest || before.Enabled != after.Enabled || before.HasHome != after.HasHome || before.HomeX != after.HomeX || before.HomeY != after.HomeY ||
                before.HomeZ != after.HomeZ || before.WorkRadius != after.WorkRadius || before.AccessPlayerId != after.AccessPlayerId || before.Chests.Count != after.Chests.Count) return true;
            return after.Chests.Any(rule => {
                var old = before.Chests.FirstOrDefault(c => c.Id == rule.Id);
                return old == null || !new HashSet<ItemCategory>(old.Categories).SetEquals(rule.Categories) || !new HashSet<string>(old.Items).SetEquals(rule.Items);
            }); // Legacy Labels never require a settler configuration write.
        }
        public static string Display(string stored, bool explicitlyNamed, string legacy, string fallback)
        { return !string.IsNullOrEmpty(stored) ? stored : explicitlyNamed ? fallback : string.IsNullOrEmpty(legacy) ? fallback : legacy; }
        public static bool Capture(string initial, string visible, bool alreadyStaged)
        { return alreadyStaged || !string.Equals(initial, visible, StringComparison.Ordinal); }
    }
}




