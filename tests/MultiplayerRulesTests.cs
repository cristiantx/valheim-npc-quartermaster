using System;

namespace ValheimNpcCompanions.Tests
{
    public static class MultiplayerRulesTests
    {
        public static void Run()
        {
            EditorLeaseLifecycle();
            EditPreparation();
            ConfigurationAcknowledgements();
            MarkerAcknowledgements();
            WelcomeConfirmation();
            Assert(MultiplayerRules.PublishRevision(12, 12) == 13, "Unchanged values must still publish above the acknowledged revision.");
            Assert(MultiplayerRules.PublishRevision(15, 12) == 16, "Publishing must advance beyond a newer local native revision.");
            Assert(!MultiplayerRules.NativeSaveReady("new", "old", 12, 12, true), "Owner ACK alone must not confirm settings absent from the host's native state.");
            Assert(!MultiplayerRules.NativeSaveReady("new", "new", 12, 11, true), "A stale native revision cannot confirm the save.");
            Assert(!MultiplayerRules.NativeSaveReady("new", "new", 12, 12, false), "A pending rename must reach native state before save success.");
            Assert(MultiplayerRules.NativeSaveReady("new", "new", 12, 12, true), "Confirmed native config, revision and name can finish a save.");
        }

        private static void EditPreparation()
        {
            Assert(MultiplayerRules.AcceptEditPreparation("attempt-2", "attempt-2", 99, 99, 99, 8, 8, 8), "A fresh attempt from the new owner can complete management.");
            Assert(!MultiplayerRules.AcceptEditPreparation("attempt-2", "attempt-1", 99, 99, 99, 8, 8, 8), "A late response to a superseded attempt must be ignored.");
            Assert(!MultiplayerRules.AcceptEditPreparation("attempt-2", "attempt-2", 41, 41, 99, 8, 8, 9), "The previous owner cannot complete a request after handoff.");
            Assert(!MultiplayerRules.AcceptEditPreparation("attempt-2", "attempt-2", 99, 99, 99, 8, 8, 10), "A handoff away and back invalidates the earlier ownership proof.");
            Assert(!MultiplayerRules.AcceptEditPreparation("attempt-2", "attempt-2", 99, 99, 99, 8, 7, 8), "A mismatched owner revision cannot confirm the editor.");
            Assert(MultiplayerRules.EditPreparationSnapshotMatches("paused-7", "paused-7", "act-a", "act-a"), "The observed activity may be restored before editing.");
            Assert(!MultiplayerRules.EditPreparationSnapshotMatches("paused-7", "paused-8", "act-a", "act-a"), "A newer ordinary command must reject a delayed preparation before it mutates activity.");
            Assert(!MultiplayerRules.EditPreparationSnapshotMatches("paused-7", "paused-7", "act-a", "act-b"), "A newer act must survive a stale preparation even when the owner's editor token is stale.");
            Assert(!MultiplayerRules.EditPreparationSnapshotMatches("paused-7", "paused-7", "act-a", ""), "A naturally completed act requires a fresh editor snapshot.");
            Assert(MultiplayerRules.EditPreparationSnapshotMatches("", "", "", ""), "An unconfigured inactive settler has a valid empty snapshot.");
            Assert(!MultiplayerRules.EditPreparationReady(false, 41, 41, 12, 12, "sorting", "sorting", "", ""), "Native state alone cannot grant an unacknowledged editor.");
            Assert(!MultiplayerRules.EditPreparationReady(true, 41, 41, 12, 11, "sorting", "sorting", "", ""), "Editor must wait for the owner's restore revision.");
            Assert(!MultiplayerRules.EditPreparationReady(true, 41, 41, 12, 12, "sorting", "paused", "", ""), "An act's temporary paused config must not become the editor draft.");
            Assert(!MultiplayerRules.EditPreparationReady(true, 41, 41, 12, 12, "sorting", "sorting", "", "acting"), "Act cancellation must reach the host before editor grant.");
            Assert(!MultiplayerRules.EditPreparationReady(true, 41, 99, 12, 12, "sorting", "sorting", "", ""), "An old owner's proof cannot grant after handoff.");
            Assert(MultiplayerRules.EditPreparationReady(true, 41, 41, 12, 12, "sorting", "sorting", "", ""), "Matching owner proof and native restored state permit the editor.");
            Assert(MultiplayerRules.EditPreparationReady(true, 41, 41, 0, 0, "", "", "", ""), "An unconfigured NPC can still open management after owner confirmation.");
        }

        private static void EditorLeaseLifecycle()
        {
            Assert(!MultiplayerRules.ExpireEditor(false, false, false),
                "A guest editor lease must remain valid when another guest has no direct peer connection.");
            Assert(MultiplayerRules.ExpireEditor(true, false, false),
                "A server-side editor lease must expire when its owner disconnects.");
            Assert(MultiplayerRules.ExpireEditor(false, true, true),
                "An editor lease must expire when its timeout elapses.");
        }

        private static void ConfigurationAcknowledgements()
        {
            Assert(MultiplayerRules.AcceptConfiguration("npc-a", "npc-a", "draft-7", "draft-7", 7, 7),
                "The current matching configuration acknowledgement should be accepted.");
            Assert(MultiplayerRules.AcceptConfiguration("npc-a", "npc-a", "draft-7", "draft-7", 7, 6),
                "The owner-confirmed snapshot must survive when native replication still leaves an older host configuration.");
            Assert(!MultiplayerRules.AcceptConfiguration("npc-a", "npc-a", "draft-7", "draft-7", 6, 7),
                "A delayed acknowledgement from an older revision must not accept a newer draft.");
            Assert(!MultiplayerRules.AcceptConfiguration("npc-a", "npc-b", "draft-7", "draft-7", 7, 7),
                "An acknowledgement for the wrong NPC must be rejected.");
            Assert(!MultiplayerRules.AcceptConfiguration("npc-a", "npc-a", "draft-7", "draft-8", 7, 7),
                "An acknowledgement with a different configuration payload must be rejected.");
        }

        private static void MarkerAcknowledgements()
        {
            Assert(MultiplayerRules.AcceptMarker("req-2", "req-2", "npc-a", "npc-a", 41, 41, 41),
                "The current request from the current chest owner should be accepted.");
            Assert(!MultiplayerRules.AcceptMarker("req-2", "req-1", "npc-a", "npc-a", 41, 41, 41),
                "A superseded marker request must be rejected.");
            Assert(!MultiplayerRules.AcceptMarker("req-2", "req-2", "npc-a", "npc-a", 41, 41, 99),
                "A former chest owner's acknowledgement must be rejected after ownership handoff.");
            Assert(!MultiplayerRules.AcceptMarker("req-2", "req-2", "npc-a", "npc-b", 41, 41, 41),
                "A marker acknowledgement for the wrong NPC must be rejected.");
        }

        private static void WelcomeConfirmation()
        {
            Assert(MultiplayerRules.ConfirmWelcome(false, 72, 72, "welcome-v3", "welcome-v3"),
                "Welcome should confirm after the visitor conversion matches the expected player and configuration.");
            Assert(!MultiplayerRules.ConfirmWelcome(true, 72, 72, "welcome-v3", "welcome-v3"),
                "Welcome must not confirm while the NPC is still marked as a visitor.");
            Assert(!MultiplayerRules.ConfirmWelcome(false, 72, 73, "welcome-v3", "welcome-v3"),
                "Welcome must not confirm for the wrong player.");
            Assert(!MultiplayerRules.ConfirmWelcome(false, 72, 72, null, null),
                "Welcome must not confirm when the expected configuration is missing.");
            Assert(!MultiplayerRules.ConfirmWelcome(false, 72, 72, "welcome-v3", "welcome-v2"),
                "Welcome must not confirm when the live configuration does not match.");
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("MultiplayerRulesTests: " + message);
        }
    }
}
