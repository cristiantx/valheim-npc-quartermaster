using System;
using System.Collections.Generic;

namespace ValheimNpcCompanions.Tests
{
    public static class SeatDomainTests
    {
        public static void Run()
        {
            OwnershipAndContention();
            RenewalAndExpiry();
            SwitchingAndFailedSwitch();
            DespawnPruning();
            ReleaseAndClearAreIdempotent();
        }

        private static void OwnershipAndContention()
        {
            var table = new SeatLeaseTable();
            True(table.TryClaim("seat-a", "npc-a", 0f, 10f), "first claim succeeds");
            False(table.TryClaim("seat-a", "npc-b", 1f, 10f), "another NPC cannot claim an occupied seat");
            True(table.IsBusy("seat-a", "npc-b", 1f), "occupied seat is busy for another NPC");
            False(table.IsBusy("seat-a", "npc-a", 1f), "owner may treat its seat as available");
            True(table.TryClaim("seat-b", "npc-a", 1f, 10f), "same NPC can switch to a free seat");
            False(table.IsBusy("seat-a", "npc-b", 1f), "switching keeps only one seat per NPC");
        }

        private static void RenewalAndExpiry()
        {
            var table = new SeatLeaseTable();
            True(table.TryClaim("seat-a", "npc-a", 0f, 5f), "initial claim succeeds");
            True(table.TryClaim("seat-a", "npc-a", 4f, 10f), "owner can renew its lease");
            True(table.IsBusy("seat-a", "npc-b", 13f), "renewal extends the expiry");
            False(table.IsBusy("seat-a", "npc-b", 14f), "lease expires at its deadline");
            True(table.TryClaim("seat-a", "npc-b", 14f, 5f), "expired seat can be claimed");
        }

        private static void SwitchingAndFailedSwitch()
        {
            var table = new SeatLeaseTable();
            True(table.TryClaim("seat-a", "npc-a", 0f, 10f), "initial claim succeeds");
            True(table.TryClaim("seat-b", "npc-b", 0f, 10f), "other seat can be claimed");
            False(table.TryClaim("seat-b", "npc-a", 1f, 10f), "switch to occupied seat fails");
            True(table.IsBusy("seat-a", "npc-b", 1f), "failed switch retains the previous seat");
            True(table.TryClaim("seat-c", "npc-a", 2f, 10f), "switch to free seat succeeds");
            False(table.IsBusy("seat-a", "npc-b", 2f), "successful switch releases previous seat");
            False(table.IsBusy("seat-c", "npc-a", 2f), "new seat is owned by switching NPC");
        }

        private static void DespawnPruning()
        {
            var table = new SeatLeaseTable();
            table.TryClaim("seat-a", "alive", 0f, 10f);
            table.TryClaim("seat-b", "despawned", 0f, 10f);
            table.TryClaim("seat-c", "expired", 0f, 1f);
            var existing = new HashSet<string>(StringComparer.Ordinal) { "alive" };
            table.Prune(2f, delegate(string npc) { return existing.Contains(npc); });
            True(table.IsBusy("seat-a", "other", 2f), "living NPC keeps its non-expired lease");
            False(table.IsBusy("seat-b", "other", 2f), "despawned NPC lease is pruned");
            False(table.IsBusy("seat-c", "other", 2f), "expired lease is pruned");
        }

        private static void ReleaseAndClearAreIdempotent()
        {
            var table = new SeatLeaseTable();
            table.TryClaim("seat-a", "npc-a", 0f, 10f);
            table.Release("npc-a");
            table.Release("npc-a");
            False(table.IsBusy("seat-a", "npc-b", 1f), "release frees seat and can be repeated");
            table.TryClaim("seat-b", "npc-b", 1f, 10f);
            table.Clear();
            table.Clear();
            False(table.IsBusy("seat-b", "npc-c", 2f), "clear frees all claims and can be repeated");
        }

        private static void True(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }

        private static void False(bool value, string message)
        {
            if (value) throw new InvalidOperationException(message);
        }
    }
}
