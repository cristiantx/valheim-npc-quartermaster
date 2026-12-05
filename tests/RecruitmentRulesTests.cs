using System;

namespace ValheimNpcCompanions.Tests
{
    public static class RecruitmentRulesTests
    {
        public static void Run()
        {
            PolicyDefaults();
            StartRequiresEveryCondition();
            ArrivalWaitAndClamp();
            ArrivalDefersUntilSafe();
            VisitorLifetime();
            ReservationCountsOnce();
            OwnerFallbackIsStable();
            WelcomeCapacityIncludesPendingAndSettlers();
            NonFiniteTimesAreRejected();
        }

        private static void PolicyDefaults()
        {
            Equal(3, RecruitmentRules.SettlerLimit, "settler limit");
            Equal(3, RecruitmentRules.FoodCost, "food cost");
            Equal(120, RecruitmentRules.MinWaitSeconds, "minimum arrival wait");
            Equal(240, RecruitmentRules.MaxWaitSeconds, "maximum arrival wait");
            Equal(600, RecruitmentRules.CooldownSeconds, "recruitment cooldown");
            Equal(300, RecruitmentRules.VisitorLifetimeSeconds, "visitor lifetime");
        }

        private static void StartRequiresEveryCondition()
        {
            True(RecruitmentRules.CanStart(false, false, false, 2, true, 3), "valid recruitment can start");
            False(RecruitmentRules.CanStart(true, false, false, 2, true, 3), "active recruitment blocks another start");
            False(RecruitmentRules.CanStart(false, true, false, 2, true, 3), "existing visitor blocks another start");
            False(RecruitmentRules.CanStart(false, false, true, 2, true, 3), "cooldown blocks start");
            False(RecruitmentRules.CanStart(false, false, false, 3, true, 3), "settler cap blocks start");
            False(RecruitmentRules.CanStart(false, false, false, 2, false, 3), "missing fire blocks start");
            False(RecruitmentRules.CanStart(false, false, false, 2, true, 2), "insufficient food blocks start");
            False(RecruitmentRules.CanStart(false, false, false, -1, true, 3), "invalid negative count blocks start");
        }

        private static void ArrivalWaitAndClamp()
        {
            Equal(1120d, RecruitmentRules.ArrivalAt(1000d, 1), "short delay clamps to minimum");
            Equal(1180d, RecruitmentRules.ArrivalAt(1000d, 180), "valid delay is preserved");
            Equal(1240d, RecruitmentRules.ArrivalAt(1000d, 999), "long delay clamps to maximum");
        }

        private static void ArrivalDefersUntilSafe()
        {
            var deadline = RecruitmentRules.ArrivalAt(1000d, 120);
            False(RecruitmentRules.CanArrive(deadline - 1d, deadline, false, true, true, 2), "visitor cannot arrive before deadline");
            False(RecruitmentRules.CanArrive(deadline, deadline, true, true, true, 2), "raid defers arrival");
            False(RecruitmentRules.CanArrive(deadline, deadline, false, false, true, 2), "arrival waits until players are nearby");
            False(RecruitmentRules.CanArrive(deadline, deadline, false, true, false, 2), "arrival requires fire");
            False(RecruitmentRules.CanArrive(deadline, deadline, false, true, true, 3), "arrival respects settler cap");
            True(RecruitmentRules.CanArrive(deadline, deadline, false, true, true, 2), "visitor can arrive when conditions are safe");
        }

        private static void VisitorLifetime()
        {
            var expiresAt = 500d + RecruitmentRules.VisitorLifetimeSeconds;
            False(RecruitmentRules.VisitorExpired(expiresAt - 1d, expiresAt), "visitor remains before deadline");
            True(RecruitmentRules.VisitorExpired(expiresAt, expiresAt), "visitor expires at deadline");
            True(RecruitmentRules.VisitorExpired(expiresAt + 1d, expiresAt), "visitor remains expired after deadline");
        }

        private static void ReservationCountsOnce()
        {
            False(RecruitmentRules.CountReservation(false, false), "no active or visitor reservation");
            True(RecruitmentRules.CountReservation(true, false), "active recruitment reserves one slot");
            True(RecruitmentRules.CountReservation(false, true), "visitor reserves one slot");
            True(RecruitmentRules.CountReservation(true, true), "active recruitment with its visitor still reserves one slot");
        }

        private static void OwnerFallbackIsStable()
        {
            Equal(41L, RecruitmentRules.ResolveOwner(41L, 42L, 43L), "explicit owner takes precedence");
            Equal(42L, RecruitmentRules.ResolveOwner(0L, 42L, 43L), "legacy owner falls back to access player");
            Equal(43L, RecruitmentRules.ResolveOwner(0L, 0L, 43L), "legacy owner and access fallback to host");
        }

        private static void WelcomeCapacityIncludesPendingAndSettlers()
        {
            True(RecruitmentRules.CanWelcome(2, 0), "two owned settlers leave one welcome slot");
            False(RecruitmentRules.CanWelcome(2, 1), "first pending welcome blocks a simultaneous second welcome");
            True(RecruitmentRules.CanWelcome(1, 1), "owned settlers and a pending welcome are counted together");
            False(RecruitmentRules.CanWelcome(3, 0), "settlers already at the cap cannot welcome");
            False(RecruitmentRules.CanWelcome(0, 3), "pending welcomes alone can fill the cap");
            False(RecruitmentRules.CanWelcome(-1, 0), "negative settler count is rejected");
            False(RecruitmentRules.CanWelcome(0, -1), "negative pending count is rejected");
        }

        private static void NonFiniteTimesAreRejected()
        {
            Throws(delegate { RecruitmentRules.ArrivalAt(double.NaN, 120); }, "NaN start time rejected");
            Throws(delegate { RecruitmentRules.CanArrive(1d, double.PositiveInfinity, false, true, true, 0); }, "infinite arrival time rejected");
            Throws(delegate { RecruitmentRules.VisitorExpired(double.NegativeInfinity, 1d); }, "infinite current time rejected");
        }

        private static void Throws(Action action, string message)
        {
            try { action(); }
            catch (ArgumentOutOfRangeException) { return; }
            throw new InvalidOperationException(message);
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            if (!object.Equals(expected, actual))
                throw new InvalidOperationException(message + ": expected " + expected + ", got " + actual + ".");
        }

        private static void True(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void False(bool condition, string message)
        {
            if (condition) throw new InvalidOperationException(message);
        }
    }
}
