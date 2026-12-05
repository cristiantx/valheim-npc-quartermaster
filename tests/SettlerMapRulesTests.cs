using System;
namespace ValheimNpcCompanions.Tests
{
    public static class SettlerMapRulesTests
    {
        private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        public static void Run()
        {
            var settler = new SettlerMapEntry { Id = "123:5", Name = "Ingrid", X = 10, Y = 2, Z = -12 };
            Check(SettlerMapRules.Valid(settler), "negative world coordinates accepted");
            Check(SettlerMapRules.Label(settler.Name) == "Settler · Ingrid", "settler identified separately from players");
            Check(SettlerMapRules.Label(null) == "Settler · Unnamed", "older unnamed settlers have a readable marker");
            Check(!SettlerMapRules.Label("<b>Ingrid</b>\nHello").Contains("<") && !SettlerMapRules.Label("<b>Ingrid</b>\nHello").Contains("\n"), "names cannot inject map markup or extra lines");
            Check(SettlerMapRules.Label(new string('a', 80)).Length == "Settler · ".Length + 32, "oversized historical names bounded");
            settler.X = float.NaN; Check(!SettlerMapRules.Valid(settler), "invalid position cannot create map pin");
            settler.X = 0; settler.Z = float.PositiveInfinity; Check(!SettlerMapRules.Valid(settler), "infinite position rejected");
            settler.Z = 0; settler.Id = " "; Check(!SettlerMapRules.Valid(settler), "missing identity rejected");
        }
    }
}
