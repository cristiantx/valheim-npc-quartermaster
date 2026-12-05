using System;
using System.Collections.Generic;
namespace ValheimNpcCompanions.Tests
{
    public static class SettlementRulesTests
    {
        private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        public static void Run()
        {
            Check(SettlementRules.BlockedByTextInput(false, true), "Real text input prevents opening the overview");
            Check(!SettlementRules.BlockedByTextInput(true, true), "Jotunn synthetic text visibility from our own input block must not close the overview");
            Check(!SettlementRules.BlockedByTextInput(false, false), "No input dialog allows opening");
            Check(!SettlementRules.BlockedByTextInput(true, false), "Open overview remains stable without another dialog");
            var healthy = new SettlementEntry { Id = "1", Name = "Ingrid", HasHome = true, Activity = "Idle: storage organized", Health = 190, MaxHealth = 200 };
            var missingHome = new SettlementEntry { Id = "2", Name = "Testonio", Activity = "Paused" };
            var blocked = new SettlementEntry { Id = "3", Name = "Astrid", HasHome = true, Activity = "Blocked: carrying resources" };
            Check(!SettlementRules.NeedsAttention(healthy), "Ordinary idle is not a fault");
            Check(SettlementRules.NeedsAttention(missingHome), "Missing home is actionable even without storage problems");
            Check(SettlementRules.NeedsAttention(blocked), "Blocked transfer status remains visible without problem text");
            var all = new[] { healthy, missingHome, blocked };
            var sorted = SettlementRules.Order(all, "", false);
            Check(sorted[0] == blocked && sorted[1] == missingHome && sorted[2] == healthy, "Attention first with deterministic name order");
            Check(SettlementRules.Order(all, "GRI", false)[0] == healthy, "Search ignores case");
            Check(SettlementRules.Order(all, "", true).Count == 2, "Attention filter excludes ordinary idle");
            healthy.Problems = "Wood chest: full for this item";
            Check(SettlementRules.NeedsAttention(healthy), "Reported problem remains visible during transient scanning");
            Check(SettlementRules.Related(healthy.Problems, "Wood chest"), "Named problem links to its candidate chest");
            Check(!SettlementRules.Related(healthy.Problems, "chest") && !SettlementRules.Related(healthy.Problems, ""), "Generic chest labels cannot imply a reliable match");
            Check(!SettlementRules.Related(healthy.Problems, "Metals"), "Unrelated chest is not marked as mentioned");
            Check(SettlementRules.Valid(healthy), "Valid remote report accepted");
            healthy.X = float.NaN; Check(!SettlementRules.Valid(healthy), "Invalid coordinates rejected"); healthy.X = 0;
            healthy.Health = float.PositiveInfinity; Check(!SettlementRules.Valid(healthy), "Invalid health rejected"); healthy.Health = 100;
            healthy.Chests.Add(new SettlementChest { Name = "Missing", Missing = true });
            Check(SettlementRules.Valid(healthy), "Missing chest may be reported without inventing a location");
            healthy.Chests[0].Z = float.NegativeInfinity; Check(!SettlementRules.Valid(healthy), "Invalid chest coordinates rejected");
            Check(SettlementRules.Plain("<b>Hello</b>").IndexOf('<') < 0 && SettlementRules.Plain(new string('x', 500)).Length == 160, "Untrusted display text bounded and stripped of markup");
        }
    }
}

