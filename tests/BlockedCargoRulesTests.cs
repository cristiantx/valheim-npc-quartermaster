using System;
namespace ValheimNpcCompanions.Tests
{
    public static class BlockedCargoRulesTests
    {
        private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        public static void Run()
        {
            Check(BlockedCargoRules.MayReturn(true, true, false, true), "matching cargo may return to available source");
            Check(!BlockedCargoRules.MayReturn(false, true, false, true), "legacy or changed cargo cannot guess a source");
            Check(!BlockedCargoRules.MayReturn(true, false, false, true), "removed/private source cannot receive a return");
            Check(!BlockedCargoRules.MayReturn(true, true, true, true), "reassigned source cannot receive another settler's return");
            Check(!BlockedCargoRules.MayReturn(true, true, false, false), "source outside home radius rejected");
            Check(BlockedCargoRules.CoolingDown("Wood", "Wood", 105, 100), "returned item waits before another pickup");
            Check(!BlockedCargoRules.CoolingDown("Stone", "Wood", 105, 100), "other item jobs continue during cooldown");
            Check(!BlockedCargoRules.CoolingDown("Wood", "Wood", 105, 105), "returned item rechecked after five seconds");
            Check(!BlockedCargoRules.CoolingDown("Wood", "Wood", 105, 10), "world-clock rollback cannot create a long stale pause");
            Check(!BlockedCargoRules.CoolingDown("Wood", "Wood", double.NaN, 100), "invalid saved timer cannot freeze work");
        }
    }
}
