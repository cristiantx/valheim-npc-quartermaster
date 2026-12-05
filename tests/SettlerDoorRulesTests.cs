using System;
namespace ValheimNpcCompanions.Tests
{
    public static class SettlerDoorRulesTests
    {
        public static void Run()
        {
            Check(SettlerDoorRules.MayOpen(true, false, false, true, 0, 14, 14), "ordinary accessible closed door opens");
            Check(!SettlerDoorRules.MayOpen(true, false, false, true, 1, 15, 14), "second settler's delayed open cannot close the door");
            Check(!SettlerDoorRules.MayOpen(true, false, false, true, -1, 14, 14), "opposite swing direction still counts as open");
            Check(!SettlerDoorRules.MayOpen(true, false, false, true, 0, 17, 14), "player intervening makes queued request stale");
            Check(!SettlerDoorRules.MayOpen(false, false, false, true, 0, 14, 14), "world/dungeon door excluded");
            Check(!SettlerDoorRules.MayOpen(true, true, false, true, 0, 14, 14), "key doors excluded");
            Check(!SettlerDoorRules.MayOpen(true, false, true, true, 0, 14, 14), "one-way doors excluded");
            Check(!SettlerDoorRules.MayOpen(true, false, false, false, 0, 14, 14), "ward denial enforced");
            Check(SettlerDoorRules.MayClose(true, true, 4, true, 3, true), "settler crossed and doorway is clear");
            Check(!SettlerDoorRules.MayClose(false, true, 4, true, 3, true), "already open or manually operated door left alone");
            Check(!SettlerDoorRules.MayClose(true, false, 40, true, 8, true), "players or other settlers in doorway defer closing");
            Check(!SettlerDoorRules.MayClose(true, true, 1, true, 3, true), "door gets time to finish opening");
            Check(!SettlerDoorRules.MayClose(true, true, 4, false, 3, true), "approaching settler has not passed through");
            Check(!SettlerDoorRules.MayClose(true, true, 4, true, 1, true), "settler remains too close");
            Check(SettlerDoorRules.MayClose(true, true, 12, false, 8, true), "abandoned trip closes after safe delay");
            Check(!SettlerDoorRules.MayClose(true, true, 9, false, 0, false), "missing or dead opener gets a delay");
            Check(SettlerDoorRules.MayClose(true, true, 10, false, 0, false), "death, unload or disconnect can finish closing");
            Check(!SettlerDoorRules.MayClose(true, true, -1, true, 3, true), "clock reversal cannot immediately close");
            Check(!SettlerDoorRules.MayClose(true, true, double.NaN, true, 3, true), "invalid time rejected");
            Check(!SettlerDoorRules.MayClose(true, true, 4, true, float.NaN, true), "invalid distance rejected");
        }
        private static void Check(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
