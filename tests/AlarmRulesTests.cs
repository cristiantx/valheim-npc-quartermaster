using System;

namespace ValheimNpcCompanions.Tests
{
    public static class AlarmRulesTests
    {
        public static void Run()
        {
            OverlappingAlarmsRemainActive();
            SuppressionAppliesOnlyToCurrentTokens();
            TokensAreDeduplicatedAndSorted();
            StandDownRequiresObservedClearPeriod();
            ApplyUsesCompareAndSwap();
            SnapshotsMustBeFreshAndPresent();
        }

        private static void OverlappingAlarmsRemainActive()
        {
            string before = AlarmRules.ActiveTokens(new[] { "bell-a", "bell-b" }, new string[0]);
            string afterRemovingOne = AlarmRules.ActiveTokens(new[] { "bell-b" }, new string[0]);
            Equal("bell-a|bell-b", before, "both active alarms are represented");
            Equal("bell-b", afterRemovingOne, "removing one alarm leaves the overlapping alarm active");
        }

        private static void SuppressionAppliesOnlyToCurrentTokens()
        {
            Equal("", AlarmRules.ActiveTokens(new[] { "bell-a" }, new[] { "bell-a" }),
                "manual suppression removes a currently active token");
            Equal("bell-a", AlarmRules.ActiveTokens(new[] { "bell-a" }, new string[0]),
                "a later alarm is eligible after the earlier suppression snapshot is no longer supplied");
        }

        private static void TokensAreDeduplicatedAndSorted()
        {
            Equal("alpha|beta", AlarmRules.ActiveTokens(new[] { "beta", "alpha", "beta", "", null }, new string[0]),
                "active tokens are distinct and ordinally sorted");
        }

        private static void StandDownRequiresObservedClearPeriod()
        {
            False(AlarmRules.CanStandDown(true, false, 10f, 19.99f), "must not stand down before ten clear seconds");
            True(AlarmRules.CanStandDown(true, false, 10f, 20f), "may stand down after ten clear seconds");
            False(AlarmRules.CanStandDown(true, true, 0f, 30f), "an enemy prevents stand-down");
            False(AlarmRules.CanStandDown(false, false, 0f, 30f), "unobserved state cannot stand down");
            False(AlarmRules.CanStandDown(true, false, -1f, 30f), "missing clear timestamp cannot stand down");
        }

        private static void ApplyUsesCompareAndSwap()
        {
            True(AlarmRules.CanApply("alarm-a", "alarm-a"), "matching current value may be applied idempotently");
            False(AlarmRules.CanApply("alarm-b", "alarm-a"), "stale expected value must be refused");
        }

        private static void SnapshotsMustBeFreshAndPresent()
        {
            True(AlarmRules.SnapshotFresh(15f, 20f), "snapshot at the five-second age limit is fresh");
            False(AlarmRules.SnapshotFresh(14.99f, 20f), "snapshot older than five seconds is stale");
            False(AlarmRules.SnapshotFresh(-1f, 20f), "missing snapshot is not fresh");
            False(AlarmRules.SnapshotFresh(21f, 20f), "future snapshot timestamp is invalid");
        }

        private static void True(bool value, string message)
        {
            if (!value) throw new InvalidOperationException("AlarmRulesTests: " + message);
        }

        private static void False(bool value, string message)
        {
            if (value) throw new InvalidOperationException("AlarmRulesTests: " + message);
        }

        private static void Equal(string expected, string actual, string message)
        {
            if (!string.Equals(expected, actual, StringComparison.Ordinal))
                throw new InvalidOperationException("AlarmRulesTests: " + message + " (expected '" + expected + "', got '" + actual + "')");
        }
    }
}
