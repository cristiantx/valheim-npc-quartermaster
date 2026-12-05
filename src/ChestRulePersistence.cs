using System.Collections.Generic;
using System;
using System.Linq;
namespace ValheimNpcCompanions
{
    public static class ChestRulePersistence
    {
        public static ChestRule Copy(ChestRule rule, string chest)
        {
            return new ChestRule { Id = chest, Label = rule == null ? "" : rule.Label,
                Categories = rule == null || rule.Categories == null ? new List<ItemCategory>() : new List<ItemCategory>(rule.Categories),
                Items = rule == null || rule.Items == null ? new List<string>() : new List<string>(rule.Items) };
        }
        public static bool MayApply(int incoming, int saved, string operation, string savedOperation)
        { return incoming > saved || incoming == saved && !string.IsNullOrEmpty(operation) && operation == savedOperation; }
        public static bool SameDefinition(ChestRule a, ChestRule b)
        { return a != null && b != null && a.Categories != null && b.Categories != null && a.Items != null && b.Items != null && a.Label == b.Label && a.Categories.SequenceEqual(b.Categories) && a.Items.SequenceEqual(b.Items); }
        public static ChestRule ResolveEdit(ChestRule canonical, ChestRule proposed, bool changed)
        { return Copy(changed ? proposed : canonical, proposed.Id); }
        public static List<ChestRule> RulesToPersist(QuartermasterConfig before, QuartermasterConfig after, Func<string, bool> exists)
        {
            var result = after.Chests.Select(c => Copy(c, c.Id)).ToList();
            var replacements = after.Chests.Where(c => !before.Chests.Any(old => old.Id == c.Id) && exists(c.Id)).ToList();
            foreach (var removed in before.Chests.Where(c => !after.Chests.Any(next => next.Id == c.Id))) {
                if (exists(removed.Id)) { result.Add(Copy(removed, removed.Id)); continue; }
                var replacement = replacements.FirstOrDefault(c => SameDefinition(removed, c));
                if (replacement != null) { replacements.Remove(replacement); continue; }
                if (removed.Categories.Count > 0 || removed.Items.Count > 0 || removed.Label != "") return null;
            }
            return result;
        }
    }
}
