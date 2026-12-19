using System;
namespace ValheimNpcCompanions.Tests
{
    public static class TransferProtocolRulesTests
    {
        public static void Run()
        {
            Check(!TransferProtocolRules.Prepared(true, true, false, 5, 5), "RPC alone cannot acknowledge missing inventory");
            Check(!TransferProtocolRules.Prepared(false, true, true, 5, 5), "ownership handoff must arrive");
            Check(!TransferProtocolRules.Prepared(true, false, true, 5, 5), "newer reservation cannot be inherited");
            Check(!TransferProtocolRules.Prepared(true, true, true, 4, 5), "stale native revision cannot acknowledge handoff");
            Check(TransferProtocolRules.Prepared(true, true, true, 5, 5), "actual native handoff permits transfer");
            Check(!TransferProtocolRules.CommitPair("tx", "tx", "old"), "NPC commit alone cannot finalize after reload");
            Check(!TransferProtocolRules.CommitPair("tx", "old", "tx"), "chest commit alone cannot finalize");
            Check(!TransferProtocolRules.CommitPair("", "", ""), "missing commit markers are not a committed pair");
            Check(TransferProtocolRules.CommitPair("tx", "tx", "tx"), "persisted matching pair can finalize after reload");
            for (int mask = 0; mask < 8; mask++) {
                bool pair = (mask & 1) != 0, chest = (mask & 2) != 0, cargo = (mask & 4) != 0;
                Check(TransferProtocolRules.Committed(pair, chest, cargo, 6, 6, 7, 7) == (mask == 7), "every RPC/native arrival permutation waits for complete state");
            }
            Check(!TransferProtocolRules.Committed(true, true, true, 5, 6, 7, 7), "old chest packet cannot commit");
            Check(!TransferProtocolRules.Committed(true, true, true, 6, 6, 6, 7), "old NPC packet cannot commit");
            Check(!TransferProtocolRules.MayUnlock("new", "old"), "delayed old unlock preserves new reservation");
            Check(TransferProtocolRules.MayUnlock("old", "old"), "matching unlock releases reservation");
            Check(TransferProtocolRules.MayUnlock(null, "old"), "matching durable marker can unlock after volatile leases disappear");
            Check(!TransferProtocolRules.MayUnlock("new", ""), "blank unlock cannot release reservation");
            Check(TransferProtocolRules.TryReadReservation("qm:farmer|old", out var worker, out var reservedToken) &&
                worker == "qm:farmer" && reservedToken == "old",
                "a seed chest reservation is discoverable without any current chest assignment");
            foreach (var invalid in new[] { null, "", "|token", "npc|", "npc|token|other", "npc" })
                Check(!TransferProtocolRules.TryReadReservation(invalid, out _, out _), "malformed reservations are ignored");
            Check(TransferProtocolRules.ClearOrphan(false, false, false, false), "pre-journal handoff lock can clear after reload");
            Check(TransferProtocolRules.ClearOrphan(false, false, true, true), "completed transfer lock can clear after reload");
            Check(!TransferProtocolRules.ClearOrphan(false, false, true, false), "ambiguous NPC-only commit remains protected");
            Check(!TransferProtocolRules.ClearOrphan(false, false, false, true), "ambiguous chest-only commit remains protected");
            Check(!TransferProtocolRules.ClearOrphan(true, false, false, false), "active handoff is never cleaned up");
            Check(!TransferProtocolRules.ClearOrphan(false, true, true, true), "unfinished journal is never discarded");
            Check(TransferProtocolRules.CanDiscardStaleJournal("old", "next", "next", "next", false, false),
                "Bulon's stale journal can be discarded while keeping both current inventories");
            Check(!TransferProtocolRules.CanDiscardStaleJournal("old", "old", "old", "old", false, false),
                "an already finalized journal must use ordinary receipt recovery");
            Check(!TransferProtocolRules.CanDiscardStaleJournal("old", "next", "next", "other", false, false),
                "a different chest commit cannot prove the old journal is stale");
            Check(!TransferProtocolRules.CanDiscardStaleJournal("old", "", "", "", false, false),
                "mismatching inventories with no completion receipt need manual review");
            Check(!TransferProtocolRules.CanDiscardStaleJournal("old", "next", "next", "next", true, false),
                "a matching cargo snapshot could still need replay");
            Check(!TransferProtocolRules.CanDiscardStaleJournal("old", "next", "next", "next", false, true),
                "a matching chest snapshot could still need replay");
            Check(!TransferRecovery.Matches("next", "npc", "chest", "old", "npc", "chest") &&
                !TransferRecovery.Matches(null, "npc", "chest", "old", "npc", "chest"),
                "a late reply must ignore a cleared or replaced journal");
            Check(!TransferProtocolRules.MayIssueReceipt(false, true), "conflicting commit pair cannot issue a completion receipt");
            Check(!TransferProtocolRules.MayIssueReceipt(true, false), "conflicting cargo cannot issue a completion receipt");
            Check(TransferProtocolRules.MayIssueReceipt(true, true), "canonical pair and cargo authorize owner receipt");
            Check(!TransferProtocolRules.ReceiptConfirmed("tx", "", 12, 12), "finalize RPC cannot unlock before native receipt arrives");
            Check(!TransferProtocolRules.ReceiptConfirmed("tx", "tx", 11, 12), "receipt must include the acknowledged native revision");
            Check(TransferProtocolRules.ReceiptConfirmed("tx", "tx", 12, 12), "native receipt permits host release");
            Check(!TransferProtocolRules.HasReceipt("new", "old", "npc", "npc"), "old receipt never clears a newer journal");
            Check(!TransferProtocolRules.HasReceipt("old", "old", "other", "npc"), "foreign journal cannot inherit a receipt");
            Check(!TransferProtocolRules.HasReceipt("", "", "npc", "npc"), "missing receipt is never completion proof");
            // Simulate a lost finalize reply, another worker committing to the shared
            // chest, and the original owner's reload/ownership handoff. Old snapshots
            // now conflict; only the durable NPC receipt can finish the old journal.
            var oldTransaction = "worker-a-tx"; var reloadedReceipt = oldTransaction;
            Check(!TransferProtocolRules.CommitPair(oldTransaction, oldTransaction, "worker-b-tx"), "newer chest transaction replaces the old pair");
            Check(TransferRecovery.Decide("newer-chest", "after-cargo", "before-chest", "after-chest", "before-cargo", "after-cargo") == RecoveryDecision.Conflict,
                "ordinary snapshot recovery would stall after a newer valid chest write");
            Check(TransferProtocolRules.HasReceipt(oldTransaction, reloadedReceipt, "npc-a", "npc-a"), "persisted receipt bypasses obsolete chest recovery after ownership/reload");
            Check(TransferProtocolRules.ReceiptConfirmed(oldTransaction, reloadedReceipt, 30, 30), "replayed finalize acknowledges already durable completion");
            Check(!TransferProtocolRules.MayUnlock("worker-b-tx", oldTransaction), "replayed old finalize preserves newer worker lease");
            Check(!TransferProtocolRules.HasReceipt("worker-a-next", reloadedReceipt, "npc-a", "npc-a"), "next transaction still requires its own completion proof");
        }
        private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    }
}
