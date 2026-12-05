using System;
namespace ValheimNpcCompanions.Tests
{
    public static class SettlerPathRulesTests
    {
        private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        public static void Run()
        {
            Check(SettlerPathRules.CornerTolerance(false, .5f) == .5f, "ordinary walking creatures retain native corner threshold");
            Check(SettlerPathRules.CornerTolerance(false, 1) == 1, "ordinary running creatures retain native threshold");
            Check(SettlerPathRules.CornerTolerance(true, .5f) == .12f, "settler walking follows the corner closely");
            Check(SettlerPathRules.CornerTolerance(true, 1) == .12f, "running does not cut a one-metre corner");
            Check(SettlerPathRules.CornerTolerance(true, .08f) == .08f, "a tighter native threshold is never widened");
            Check(SettlerPathRules.StalledCornerTolerance(.5f, 9, .24f, .24f) == .30f, "Leif can advance from the intermediate corner recorded in the game log");
            Check(SettlerPathRules.StalledCornerTolerance(.5f, 1, .24f, .24f) == .12f, "a final corner stays tight");
            Check(SettlerPathRules.StalledCornerTolerance(.5f, 9, .24f, .6f) == .12f, "a corner on another level stays tight");
            Check(SettlerPathRules.StalledCornerTolerance(.5f, 9, .4f, .24f) == .12f, "a distant corner stays tight");
        }
    }
}
