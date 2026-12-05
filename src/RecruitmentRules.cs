using System;

namespace ValheimNpcCompanions
{
    public static class RecruitmentRules
    {
        public const int SettlerLimit = 3;
        public const int FoodCost = 3;
        public const int MinWaitSeconds = 120;
        public const int MaxWaitSeconds = 240;
        public const int CooldownSeconds = 600;
        public const int VisitorLifetimeSeconds = 300;

        public static bool CanStart(bool active, bool hasVisitor, bool cooldown, int settlersAndPending,
            bool hasFire, int foodCount)
        {
            return !active && !hasVisitor && !cooldown && settlersAndPending >= 0 &&
                settlersAndPending < SettlerLimit && hasFire && foodCount >= FoodCost;
        }

        public static double ArrivalAt(double now, int delay)
        {
            RequireFinite(now, "now");
            if (delay < MinWaitSeconds) delay = MinWaitSeconds;
            else if (delay > MaxWaitSeconds) delay = MaxWaitSeconds;
            return now + delay;
        }

        public static bool CanArrive(double now, double arrivalAt, bool raid, bool nearbyPlayers, bool hasFire,
            int settlersAndOtherPending)
        {
            RequireFinite(now, "now");
            RequireFinite(arrivalAt, "arrivalAt");
            return now >= arrivalAt && !raid && nearbyPlayers && hasFire &&
                settlersAndOtherPending >= 0 && settlersAndOtherPending < SettlerLimit;
        }

        public static bool VisitorExpired(double now, double expiresAt)
        {
            RequireFinite(now, "now");
            RequireFinite(expiresAt, "expiresAt");
            return now >= expiresAt;
        }

        public static bool CountReservation(bool active, bool hasVisitor)
        {
            return active || hasVisitor;
        }

        public static long ResolveOwner(long explicitOwner, long accessPlayer, long hostPlayer)
        {
            if (explicitOwner != 0) return explicitOwner;
            if (accessPlayer != 0) return accessPlayer;
            return hostPlayer;
        }

        public static bool CanWelcome(int settlers, int pendingWelcomes)
        {
            return settlers >= 0 && pendingWelcomes >= 0 && (long)settlers + pendingWelcomes < SettlerLimit;
        }

        private static void RequireFinite(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) throw new ArgumentOutOfRangeException(name);
        }
    }
}
