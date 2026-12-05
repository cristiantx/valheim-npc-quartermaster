using System;

namespace ValheimNpcCompanions.Tests
{
    public static class NpcCommandRulesTests
    {
        public static void Run()
        {
            Check(NpcCommandRules.CanOrder(101, true), "recruiter may command");
            Check(NpcCommandRules.CanOrder(202, true), "another real player may command the same NPC");
            Check(!NpcCommandRules.CanOrder(0, true), "a server without a player cannot issue player orders");
            Check(!NpcCommandRules.CanOrder(202, false), "orders still require proximity");
        }
        private static void Check(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
