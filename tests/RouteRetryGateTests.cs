using System;

namespace ValheimNpcCompanions.Tests
{
    public static class RouteRetryGateTests
    {
        public static void Run()
        {
            var gate = new RouteRetryGate();
            Check(!gate.Failed("chest-a", 0), "first missing navmesh must not warn");
            Check(!gate.Failed("chest-a", 5), "brief failure must not warn");
            gate.Resolved("chest-a");
            Check(!gate.Failed("chest-a", 6), "a successful query resets the next incident");
            Check(!gate.Failed("chest-a", 11), "reset grace lasts for the new incident");
            Check(gate.Failed("chest-a", 16), "repeated ten-second blockage warns");
            Check(!gate.Failed("chest-b", 16), "another chest has its own grace");
            Check(gate.Confirmed("chest-a", 16), "confirmed incident remains visible");
            gate.Resolved("chest-a");
            Check(!gate.Confirmed("chest-a", 16), "success immediately clears warning eligibility");
            Check(!gate.Failed("single", 20), "single observation pending");
            Check(!gate.Failed("single", 30), "two observations cannot establish persistent failure");
            Check(!gate.Failed("gap", 0), "new gap incident pending");
            Check(!gate.Failed("gap", 5), "second sample pending");
            Check(!gate.Failed("gap", 40), "idle, paused or unloaded gap must restart grace");
            Check(!gate.Failed("same-frame", 0), "first frame pending");
            gate.Failed("same-frame", 0); gate.Failed("same-frame", 0);
            Check(!gate.Failed("same-frame", 10), "multiple items in one scan do not count as retries");
            Check(!gate.Failed("rollback", 20), "clock test starts pending");
            gate.Failed("rollback", 25);
            Check(!gate.Failed("rollback", 5), "clock reset starts fresh");
            Check(!gate.Failed("invalid", double.NaN), "invalid clocks do not confirm");
            Check(!gate.Confirmed("chest-b", double.PositiveInfinity), "nonfinite read does not confirm");
            gate.Prune(100);
            Check(!gate.Failed("chest-b", 100), "expired records discarded");
            gate.Failed("chest-b", 105); gate.Clear();
            Check(!gate.Failed("chest-b", 110), "ownership or world reset starts fresh");
        }
        private static void Check(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
