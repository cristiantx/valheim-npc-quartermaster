using System;

namespace ValheimNpcCompanions.Tests
{
    public static class RecruitmentProbeTests
    {
        public static void Run()
        {
            // The host need not load the base: an authenticated guest can supply the local route.
            var probe = new RecruitmentProbe("board-a", "probe-a", 202, 1120, 500);
            Check(probe.Matches(202, "board-a", "probe-a", 1120, 495, true, false), "remote simulation peer result accepted");
            Check(!probe.Matches(303, "board-a", "probe-a", 1120, 495, true, false), "another peer cannot answer the request");
            Check(!probe.Matches(202, "board-b", "probe-a", 1120, 495, true, false), "another board cannot reuse the result");
            Check(!probe.Matches(202, "board-a", "probe-old", 1120, 495, true, false), "superseded result rejected");
            Check(!probe.Matches(202, "board-a", "probe-a", 1240, 495, true, false), "resumed invitation rejects old route result");
            Check(!probe.Matches(202, "board-a", "probe-a", 1120, 501, true, false), "timed-out result cannot spawn");
            Check(!probe.Matches(202, "board-a", "probe-a", 1120, 495, false, false), "paused invitation cannot spawn");
            Check(!probe.Matches(202, "board-a", "probe-a", 1120, 495, true, true), "existing traveller blocks another spawn");
            Check(!probe.Matches(202, "board-a", "probe-a", 1120, double.NaN, true, false), "invalid timestamp rejected");
            Check(RecruitmentProbe.ValidSite(24, 3, 0, 1.7f), "valid reachable land site accepted");
            Check(RecruitmentProbe.ValidSite(0, -5, 32, 2.2f), "outer radius and approach boundary accepted");
            Check(!RecruitmentProbe.ValidSite(10, 0, 0, 1), "spawn beside board rejected");
            Check(!RecruitmentProbe.ValidSite(40, 0, 0, 1), "distant spawn rejected");
            Check(!RecruitmentProbe.ValidSite(24, 70, 0, 1), "implausible height rejected");
            Check(!RecruitmentProbe.ValidSite(24, 0, 0, 3), "route must reach the board");
            Check(!RecruitmentProbe.ValidSite(float.NaN, 0, 24, 1), "NaN coordinates rejected");
            Check(!RecruitmentProbe.ValidSite(24, 0, 0, float.PositiveInfinity), "infinite approach rejected");
            Check(!RecruitmentProbe.RevisionReached(100, 106), "pre-payment inventory revision remains locked");
            Check(RecruitmentProbe.RevisionReached(106, 106), "committed inventory revision can unlock");
            Check(RecruitmentProbe.RevisionReached(108, 106), "later legitimate inventory edits do not leave old peers locked");
            Check(RecruitmentProbe.RevisionReached(1, uint.MaxValue), "revision comparison tolerates counter wrap");
        }
        private static void Check(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
