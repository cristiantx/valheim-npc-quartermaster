using System;

namespace ValheimNpcCompanions.Tests
{
    public static class StableLinkRulesTests
    {
        public static void Run()
        {
            StoredIdentityIsStable();
            SessionScopedIdentity();
            BootstrapHintsAreSessionScoped();
            PruningRequiresPositiveEvidence();
            Assert(!StableLinkRules.SameAddress(1, 57636, 1, 98211, true), "A pooled object reused at a new native address must not inherit its old identity.");
            Assert(StableLinkRules.SameAddress(1, 57636, 1, 57636, true), "The same instance and captured address remain valid.");
            string id = StableLinkRules.Identity(null, 7001, "1:57636");
            Assert(!StableLinkRules.NativeConfirmed(true, 12, 11, id, id), "An ACK alone cannot promote an older native packet.");
            Assert(!StableLinkRules.NativeConfirmed(true, 12, 12, id, ""), "Native identity must actually reach the host before save succeeds.");
            Assert(StableLinkRules.NativeConfirmed(true, 12, 12, id, id), "Matching owner ACK and native identity confirm persistence.");
            Assert(!StableLinkRules.NativeConfirmed(false, 12, 13, id, id), "A pending identity still requires its correlated owner ACK.");
        }

        private static void StoredIdentityIsStable()
        {
            string stored = StableLinkRules.Identity(null, 7001, "57636");
            string afterRestart = StableLinkRules.Identity(stored, 9002, "98211");
            Assert(stored == afterRestart,
                "A stored persistent identity must survive a different session and changed runtime/raw ID.");
            Assert(StableLinkRules.IsPersistent(stored), "Generated identity must use the persistent format.");
        }

        private static void SessionScopedIdentity()
        {
            string peerA = StableLinkRules.Identity(null, 7001, "57636");
            string peerB = StableLinkRules.Identity(peerA, 7001, "57636");
            Assert(peerA == peerB, "Peers reuse the persistent identity provided by the host.");
            Assert(peerA != StableLinkRules.Identity(null, 7001, "57636"), "Reusing a native address cannot regenerate an old GUID, even in the same session.");

            string laterSession = StableLinkRules.Identity(null, 9002, "57636");
            Assert(peerA != laterSession,
                "A reused raw ID in a different session must derive a different persistent ID.");
        }

        private static void BootstrapHintsAreSessionScoped()
        {
            string created = StableLinkRules.Identity(null, 7001, "raw-player-id");
            Assert(StableLinkRules.BootstrapHint(created, 7001) == null,
                "A persisted GUID must never resolve by guessing its old native address, even in the creating session.");
            Assert(StableLinkRules.BootstrapHint(created, 9002) == null,
                "A bootstrap hint must not be reused in a later session.");
        }

        private static void PruningRequiresPositiveEvidence()
        {
            Assert(!StableLinkRules.IsPersistent("1:57636"),
                "Legacy session/raw IDs must never be treated as persistent IDs.");
            Assert(!StableLinkRules.CanPrune("1:57636", true, false),
                "Legacy IDs must never be eligible for pruning.");

            string stable = StableLinkRules.Identity(null, 7001, "57636");
            Assert(!StableLinkRules.CanPrune(stable, false, false),
                "An unresolved stable identity not seen in this world must be retained.");
            Assert(StableLinkRules.CanPrune(stable, true, false),
                "A stable identity seen in this world and confirmed missing may be pruned.");
            Assert(!StableLinkRules.CanPrune(stable, true, true),
                "An existing stable identity must not be pruned.");
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("StableLinkRulesTests: " + message);
        }
    }
}
