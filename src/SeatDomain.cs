using System;
using System.Collections.Generic;

namespace ValheimNpcCompanions
{
    public sealed class SeatLeaseTable
    {
        private sealed class Lease
        {
            internal string Npc;
            internal float ExpiresAt;
        }

        private readonly Dictionary<string, Lease> bySeat = new Dictionary<string, Lease>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> seatByNpc = new Dictionary<string, string>(StringComparer.Ordinal);

        public bool TryClaim(string seat, string npc, float now, float seconds)
        {
            if (string.IsNullOrEmpty(seat) || string.IsNullOrEmpty(npc) ||
                float.IsNaN(now) || float.IsInfinity(now) ||
                float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds <= 0f ||
                float.IsInfinity(now + seconds)) return false;

            ExpireSeat(seat, now);
            Lease current;
            if (bySeat.TryGetValue(seat, out current) && !string.Equals(current.Npc, npc, StringComparison.Ordinal))
                return false;

            string previousSeat;
            var hadPrevious = seatByNpc.TryGetValue(npc, out previousSeat);
            if (hadPrevious && !string.Equals(previousSeat, seat, StringComparison.Ordinal))
            {
                Lease previousLease;
                if (bySeat.TryGetValue(previousSeat, out previousLease) &&
                    string.Equals(previousLease.Npc, npc, StringComparison.Ordinal))
                    bySeat.Remove(previousSeat);
            }

            bySeat[seat] = new Lease { Npc = npc, ExpiresAt = now + seconds };
            seatByNpc[npc] = seat;
            return true;
        }

        public bool IsBusy(string seat, string exceptNpc, float now)
        {
            if (string.IsNullOrEmpty(seat) || float.IsNaN(now) || float.IsInfinity(now)) return false;
            ExpireSeat(seat, now);
            Lease lease;
            return bySeat.TryGetValue(seat, out lease) &&
                !string.Equals(lease.Npc, exceptNpc, StringComparison.Ordinal);
        }

        public void Release(string npc)
        {
            if (string.IsNullOrEmpty(npc)) return;
            string seat;
            if (!seatByNpc.TryGetValue(npc, out seat)) return;
            seatByNpc.Remove(npc);
            Lease lease;
            if (bySeat.TryGetValue(seat, out lease) && string.Equals(lease.Npc, npc, StringComparison.Ordinal))
                bySeat.Remove(seat);
        }

        public void Prune(float now, Func<string, bool> npcExists)
        {
            var expiredSeats = new List<string>();
            foreach (var pair in bySeat)
            {
                var expired = float.IsNaN(now) || float.IsInfinity(now) || now >= pair.Value.ExpiresAt;
                if (!expired && npcExists != null) expired = !npcExists(pair.Value.Npc);
                if (expired) expiredSeats.Add(pair.Key);
            }
            for (var i = 0; i < expiredSeats.Count; i++) RemoveSeat(expiredSeats[i]);
        }

        public void Clear()
        {
            bySeat.Clear();
            seatByNpc.Clear();
        }

        private void ExpireSeat(string seat, float now)
        {
            Lease lease;
            if (bySeat.TryGetValue(seat, out lease) && now >= lease.ExpiresAt) RemoveSeat(seat);
        }

        private void RemoveSeat(string seat)
        {
            Lease lease;
            if (!bySeat.TryGetValue(seat, out lease)) return;
            bySeat.Remove(seat);
            string indexedSeat;
            if (seatByNpc.TryGetValue(lease.Npc, out indexedSeat) && string.Equals(indexedSeat, seat, StringComparison.Ordinal))
                seatByNpc.Remove(lease.Npc);
        }
    }
}
