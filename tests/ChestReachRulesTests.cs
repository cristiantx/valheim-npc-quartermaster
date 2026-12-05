using System;
namespace ValheimNpcCompanions.Tests
{
    public static class ChestReachRulesTests
    {
        private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
        public static void Run()
        {
            Check(ChestReachRules.InReach(2.8f), "reachable chest need not be immediately beside settler");
            Check(ChestReachRules.InReach(3.5f), "interaction boundary included");
            Check(!ChestReachRules.InReach(3.51f), "outside interaction reach rejected");
            Check(ChestReachRules.ValidEndpoint(2.8f), "navmesh endpoints outside old 1.65m limit accepted");
            Check(ChestReachRules.ValidEndpoint(3f), "route boundary included");
            Check(!ChestReachRules.ValidEndpoint(3.01f), "endpoint preserves native stopping margin");
            Check(ChestReachRules.InReach(ChestReachRules.EndpointRange + .5f), "movement stopping short still within interaction range");
            Check(!ChestReachRules.InReach(float.NaN) && !ChestReachRules.InReach(float.PositiveInfinity) && !ChestReachRules.InReach(-1), "invalid distance rejected");
            var verticalAndHorizontal = (float)Math.Sqrt(3 * 3 + 2 * 2);
            Check(!ChestReachRules.InReach(verticalAndHorizontal), "full 3D reach cannot be replaced by horizontal-only distance");
        }
    }
}
