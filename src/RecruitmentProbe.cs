using System;

namespace ValheimNpcCompanions
{
    // Correlates a peer's local-world check with one host-authorized invitation.
    public sealed class RecruitmentProbe
    {
        public readonly string Board, Request;
        public readonly long Peer, Arrival;
        public readonly double Expires;
        public RecruitmentProbe(string board, string request, long peer, long arrival, double expires)
        { Board = board; Request = request; Peer = peer; Arrival = arrival; Expires = expires; }
        public bool Matches(long sender, string board, string request, long arrival, double now, bool active, bool hasVisitor)
        {
            return !double.IsNaN(now) && !double.IsInfinity(now) && now <= Expires &&
                sender == Peer && board == Board && request == Request && arrival == Arrival && active && !hasVisitor;
        }
        public static bool ValidSite(float dx, float dy, float dz, float approachDistance)
        {
            if (!Finite(dx) || !Finite(dy) || !Finite(dz) || !Finite(approachDistance)) return false;
            var horizontal = (double)dx * dx + (double)dz * dz;
            return horizontal >= 23.5 * 23.5 && horizontal <= 32.5 * 32.5 && Math.Abs(dy) <= 60 && approachDistance >= 0 && approachDistance <= 2.2f;
        }
        public static bool RevisionReached(uint current, uint committed)
        { return unchecked((int)(current - committed)) >= 0; }
        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
    }
}
