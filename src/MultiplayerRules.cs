using System;

namespace ValheimNpcCompanions
{
    public static class MultiplayerRules
    {
        public static bool EditPreparationSnapshotMatches(string requestedConfig, string currentConfig, string requestedAct, string currentAct)
        { return requestedConfig != null && requestedAct != null && requestedConfig == currentConfig && requestedAct == currentAct; }

        public static bool AcceptEditPreparation(string expectedAttempt, string actualAttempt, long expectedOwner, long sender,
            long currentOwner, ushort expectedOwnerRevision, ushort actualOwnerRevision, ushort currentOwnerRevision)
        {
            return !string.IsNullOrEmpty(expectedAttempt) && expectedAttempt == actualAttempt && expectedOwner != 0 &&
                expectedOwner == sender && sender == currentOwner && expectedOwnerRevision == actualOwnerRevision &&
                actualOwnerRevision == currentOwnerRevision;
        }

        public static bool EditPreparationReady(bool acknowledged, long expectedOwner, long currentOwner, uint requiredRevision, uint nativeRevision,
            string expectedConfig, string nativeConfig, string acknowledgedAct, string nativeAct)
        {
            return acknowledged && expectedOwner != 0 && expectedOwner == currentOwner && nativeRevision >= requiredRevision &&
                expectedConfig == nativeConfig && acknowledgedAct == "" && nativeAct == "";
        }
        public static uint PublishRevision(uint localRevision, uint acknowledgedRevision)
        { return unchecked(Math.Max(localRevision, acknowledgedRevision) + 1u); }
        public static bool NativeSaveReady(string expected, string native, uint acknowledgedRevision, uint nativeRevision, bool nameMatches)
        { return !string.IsNullOrEmpty(expected) && expected == native && nativeRevision >= acknowledgedRevision && nameMatches; }
        public static bool ExpireEditor(bool server, bool connected, bool expired)
        { return expired || server && !connected; }
        public static bool AcceptConfiguration(string expectedNpc, string actualNpc, string expectedConfig, string actualConfig, int expectedRevision, int currentRevision)
        {
            return expectedNpc == actualNpc && expectedConfig == actualConfig && expectedRevision >= currentRevision;
        }
        public static bool AcceptMarker(string expectedRequest, string actualRequest, string expectedNpc, string actualNpc, long expectedOwner, long sender, long currentOwner)
        { return expectedRequest == actualRequest && expectedNpc == actualNpc && expectedOwner == sender && sender == currentOwner; }
        public static bool ConfirmWelcome(bool visitor, long expectedPlayer, long actualPlayer, string expectedConfig, string actualConfig)
        { return !visitor && expectedPlayer != 0 && expectedPlayer == actualPlayer && !string.IsNullOrEmpty(expectedConfig) && expectedConfig == actualConfig; }
    }
}
