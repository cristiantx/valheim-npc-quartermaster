using System;

namespace ValheimNpcCompanions.Tests
{
    // Recovery decisions must never replace state that changed outside this transfer.
    public static class TransferRecoveryTests
    {
        public static void Run()
        {
            BeforePairAppliesAfter();
            EitherRecognizedMixedPairAppliesAfter();
            AfterPairIsAlreadyApplied();
            UnknownChestConflicts();
            UnknownCargoConflicts();
            EqualSnapshotsAreNoOp();
            RecoveryRequiresExactTransactionIdentity();
            EmptyVersionMigrationRecovers();
        }
        private static void EmptyVersionMigrationRecovers()
        {
            const string oldEmpty = "bQAAAAAA", currentEmpty = "bgAAAAAA";
            Equal(true, TransferRecovery.Equivalent(oldEmpty, currentEmpty), "109 and 110 empty inventories are equivalent");
            Equal(true, TransferRecovery.Equivalent("", currentEmpty), "uninitialized empty inventory is equivalent");
            Equal(RecoveryDecision.ApplyAfter, TransferRecovery.Decide("source", oldEmpty, "source", "destination", currentEmpty, "cargo-after"),
                "saved version109 empty cargo must not block version110 pickup");
            Equal(RecoveryDecision.AlreadyApplied, TransferRecovery.Decide("destination", oldEmpty, "source", "destination", "cargo-before", currentEmpty),
                "empty cargo version difference does not repeat a completed deposit");
            Equal(false, TransferRecovery.IsEmptySnapshot("bgAAAAEAECcAAAAAAEkMANvKJlUA"), "actual nonempty cargo is never normalized");
            Equal(false, TransferRecovery.IsEmptySnapshot("bwAAAAAA"), "unknown future versions stay distinct");
            Equal(false, TransferRecovery.IsEmptySnapshot("bgAAAAAAAAA="), "extra payload cannot masquerade as empty");
            Equal(false, TransferRecovery.IsEmptySnapshot("not base64"), "malformed snapshots are not empty");
            Equal(RecoveryDecision.Conflict, TransferRecovery.Decide("changed-source", oldEmpty, "source", "destination", currentEmpty, "cargo-after"),
                "empty migration never masks real chest edits");
        }

        private static void RecoveryRequiresExactTransactionIdentity()
        {
            Equal(true, TransferRecovery.Matches("tx", "npc", "chest", "tx", "npc", "chest"), "matching persisted operation may recover");
            Equal(false, TransferRecovery.Matches("tx", "npc", "chest", "new", "npc", "chest"), "new transaction cannot inherit recovery access");
            Equal(false, TransferRecovery.Matches("tx", "npc", "chest", "tx", "other", "chest"), "different NPC cannot inherit recovery access");
            Equal(false, TransferRecovery.Matches("tx", "npc", "chest", "tx", "npc", "other"), "different chest cannot inherit recovery access");
            Equal(false, TransferRecovery.Matches("", "npc", "chest", "", "npc", "chest"), "empty token is not a recovery operation");
        }
        private static void BeforePairAppliesAfter()
        {
            Equal(RecoveryDecision.ApplyAfter,
                TransferRecovery.Decide("chest-before", "cargo-before", "chest-before", "chest-after", "cargo-before", "cargo-after"),
                "unchanged before pair applies destination state");
        }

        private static void EitherRecognizedMixedPairAppliesAfter()
        {
            Equal(RecoveryDecision.ApplyAfter,
                TransferRecovery.Decide("chest-after", "cargo-before", "chest-before", "chest-after", "cargo-before", "cargo-after"),
                "chest applied first is recoverable");
            Equal(RecoveryDecision.ApplyAfter,
                TransferRecovery.Decide("chest-before", "cargo-after", "chest-before", "chest-after", "cargo-before", "cargo-after"),
                "cargo applied first is recoverable");
        }

        private static void AfterPairIsAlreadyApplied()
        {
            Equal(RecoveryDecision.AlreadyApplied,
                TransferRecovery.Decide("chest-after", "cargo-after", "chest-before", "chest-after", "cargo-before", "cargo-after"),
                "fully applied pair is idempotent");
        }

        private static void UnknownChestConflicts()
        {
            Equal(RecoveryDecision.Conflict,
                TransferRecovery.Decide("chest-external", "cargo-before", "chest-before", "chest-after", "cargo-before", "cargo-after"),
                "unknown chest snapshot is preserved");
        }

        private static void UnknownCargoConflicts()
        {
            Equal(RecoveryDecision.Conflict,
                TransferRecovery.Decide("chest-before", "cargo-external", "chest-before", "chest-after", "cargo-before", "cargo-after"),
                "unknown cargo snapshot is preserved");
        }

        private static void EqualSnapshotsAreNoOp()
        {
            Equal(RecoveryDecision.AlreadyApplied,
                TransferRecovery.Decide("same", "same-cargo", "same", "same", "same-cargo", "same-cargo"),
                "no state delta needs no recovery");
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            if (!object.Equals(expected, actual))
                throw new InvalidOperationException(message + ": expected " + expected + ", got " + actual + ".");
        }
    }
}
