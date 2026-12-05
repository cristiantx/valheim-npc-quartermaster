using System;
using System.Collections.Generic;
namespace ValheimNpcCompanions.Tests
{
    public static class SourceRulesTests
    {
        private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        public static void Run()
        {
            Check(SourceRules.CanCollect(true, false, true, 30, 30), "shared source includes home radius boundary");
            Check(!SourceRules.CanCollect(true, false, true, 31, 30), "outside home excluded");
            Check(!SourceRules.CanCollect(true, true, true, 5, 30), "private assignment excludes other workers");
            Check(!SourceRules.CanCollect(false, false, true, 5, 30), "ordinary unassigned chest excluded");
            Check(!SourceRules.CanCollect(true, false, false, 5, 30), "home required");
            Check(!SourceRules.CanCollect(true, false, true, float.NaN, 30), "invalid distance excluded");
            Check(SourceRules.CanChange(false, false, false, 3, 3), "unreserved current source may change");
            Check(!SourceRules.CanChange(true, false, false, 3, 3), "in-flight transfer blocks mode changes");
            Check(!SourceRules.CanChange(false, true, false, 3, 3), "unassign before sharing");
            Check(!SourceRules.CanChange(false, false, true, 3, 3), "configuration save blocks mode changes");
            Check(!SourceRules.CanChange(false, false, false, 2, 3), "stale editor rejected");
            var dump = new ChestRule { Id = "dump" };
            var wood = new ChestRule { Id = "wood", Categories = new List<ItemCategory> { ItemCategory.Wood } };
            var stone = new ChestRule { Id = "stone", Categories = new List<ItemCategory> { ItemCategory.Stone } };
            var workerA = new List<ChestRule> { wood };
            var workerB = new List<ChestRule> { stone };
            Check(RuleResolver.ShouldRelocate(dump, workerA, "Wood", ItemCategory.Wood), "worker A collects its configured items from shared source");
            Check(!RuleResolver.ShouldRelocate(dump, workerA, "Stone", ItemCategory.Stone), "unruled resources stay in shared source");
            Check(RuleResolver.ShouldRelocate(dump, workerB, "Stone", ItemCategory.Stone), "worker B independently collects its configured category");
            Check(RuleResolver.MatchingDestinations(workerA, "Wood", ItemCategory.Wood)[0].Id == "wood", "shared source is never a delivery destination");
        }
    }
}
