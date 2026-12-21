using System;
namespace ValheimNpcCompanions.Tests
{
    public static class SettlerPathRulesTests
    {
        private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        public static void Run()
        {
            Check(!SettlerPathRules.CanAttemptDetour(2.9f, 0, true), "ordinary pauses must not trigger a detour");
            Check(SettlerPathRules.CanAttemptDetour(3f, 0, true), "a grounded stalled settler can try an escape");
            Check(!SettlerPathRules.CanAttemptDetour(5f, 3, true), "detours are bounded per obstacle");
            Check(!SettlerPathRules.CanAttemptDetour(5f, 0, false), "no detours while airborne, swimming or attached");
            Check(SettlerPathRules.ValidDetourEndpoint(1.2f, .1f, .2f), "a nearby reachable same-floor detour is valid");
            Check(!SettlerPathRules.ValidDetourEndpoint(1.2f, .1f, .8f), "a route on another floor is rejected");
            Check(!SettlerPathRules.ValidDetourEndpoint(1.2f, .7f, .2f), "a badly snapped navmesh endpoint is rejected");
            Check(!SettlerPathRules.ValidDetourEndpoint(.3f, .1f, .2f), "a tiny step is insufficient to clear the obstacle");
            Check(SettlerPathRules.DetourReached(.15f, .2f) && !SettlerPathRules.DetourReached(.15f, .6f), "detour arrival includes height");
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
