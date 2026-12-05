namespace ValheimNpcCompanions
{
    public static class TransferProtocolRules
    {
        public const string FinalizedKey = "npcqm_finalized_transfer_v1";
        public static bool HasReceipt(string transaction, string receipt, string journalNpc, string currentNpc)
        { return !string.IsNullOrEmpty(transaction) && transaction == receipt && !string.IsNullOrEmpty(currentNpc) && journalNpc == currentNpc; }
        public static bool MayIssueReceipt(bool commitPair, bool cargoMatches)
        { return commitPair && cargoMatches; }
        public static bool ReceiptConfirmed(string transaction, string receipt, uint nativeRevision, uint expectedRevision)
        { return !string.IsNullOrEmpty(transaction) && transaction == receipt && nativeRevision >= expectedRevision; }
        public static bool Prepared(bool ownerMatches, bool lockMatches, bool inventoryMatches, uint nativeRevision, uint acknowledgedRevision)
        { return ownerMatches && lockMatches && inventoryMatches && nativeRevision >= acknowledgedRevision; }
        public static bool CommitPair(string transaction, string npcCommit, string chestCommit)
        { return !string.IsNullOrEmpty(transaction) && npcCommit == transaction && chestCommit == transaction; }
        public static bool Committed(bool pair, bool chestMatches, bool cargoMatches, uint nativeChest, uint expectedChest, uint nativeNpc, uint expectedNpc)
        { return pair && chestMatches && cargoMatches && nativeChest >= expectedChest && nativeNpc >= expectedNpc; }
        public static bool MayUnlock(string activeToken, string incomingToken)
        { return !string.IsNullOrEmpty(incomingToken) && (string.IsNullOrEmpty(activeToken) || activeToken == incomingToken); }
        public static bool ClearOrphan(bool liveLease, bool journalPresent, bool npcCommitted, bool chestCommitted)
        { return !liveLease && !journalPresent && npcCommitted == chestCommitted; }
    }
}
