using System;

namespace ValheimNpcCompanions
{
    public enum RecoveryDecision { ApplyAfter, AlreadyApplied, Conflict }

    public static class TransferRecovery
    {
        // Valheim upgraded its inventory header from 109 to 110. An empty inventory
        // has no item payload to migrate: both are a version Int32 and zero UInt16 count.
        // Do not normalize nonempty or unknown formats, which could conceal lost metadata.
        public static bool IsEmptySnapshot(string snapshot)
        {
            if (string.IsNullOrEmpty(snapshot)) return true;
            byte[] bytes;
            try { bytes = Convert.FromBase64String(snapshot); }
            catch (FormatException) { return false; }
            return bytes.Length == 6 && (bytes[0] == 109 || bytes[0] == 110) &&
                bytes[1] == 0 && bytes[2] == 0 && bytes[3] == 0 && bytes[4] == 0 && bytes[5] == 0;
        }
        public static bool Equivalent(string left, string right)
        { return left == right || (IsEmptySnapshot(left) && IsEmptySnapshot(right)); }
        public static bool Matches(string id, string npc, string chest, string requestedId, string requestedNpc, string requestedChest)
        { return !string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(npc) && !string.IsNullOrEmpty(chest) && id == requestedId && npc == requestedNpc && chest == requestedChest; }
        public static RecoveryDecision Decide(string currentChest, string currentCargo,
            string beforeChest, string afterChest, string beforeCargo, string afterCargo)
        {
            if (Equivalent(currentChest, afterChest) && Equivalent(currentCargo, afterCargo))
                return RecoveryDecision.AlreadyApplied;
            if ((Equivalent(currentChest, beforeChest) || Equivalent(currentChest, afterChest)) &&
                (Equivalent(currentCargo, beforeCargo) || Equivalent(currentCargo, afterCargo)))
                return RecoveryDecision.ApplyAfter;
            return RecoveryDecision.Conflict;
        }
    }
}
