using System;
using System.Linq;
using System.Globalization;

namespace ValheimNpcCompanions
{
    public static class StableLinkRules
    {
        public static bool IsPersistent(string id)
        { Guid guid; return id != null && id.Length > 36 && id.StartsWith("qm:", StringComparison.Ordinal) && id.IndexOf('@') == 35 && Guid.TryParseExact(id.Substring(3, 32), "N", out guid); }
        public static string Identity(string stored, long session, string runtime)
        {
            if (IsPersistent(stored)) return stored;
            return "qm:" + Guid.NewGuid().ToString("N") + "@" + runtime;
        }
        public static string BootstrapHint(string id, long session)
        {
            // The suffix is diagnostic only. Even a reused session/native address is never
            // evidence that it identifies the object carrying a saved persistent GUID.
            return null;
        }
        public static bool CanPrune(string id, bool seenInThisWorld, bool exists)
        { return IsPersistent(id) && seenInThisWorld && !exists; }
        public static bool SameAddress(long capturedUser, uint capturedId, long currentUser, uint currentId, bool sameInstance)
        { return sameInstance && capturedUser == currentUser && capturedId == currentId; }
        public static bool NativeConfirmed(bool acknowledged, uint requiredRevision, uint nativeRevision, string expected, string nativeIdentity)
        { return acknowledged && nativeRevision >= requiredRevision && IsPersistent(expected) && expected == nativeIdentity; }
    }
}
