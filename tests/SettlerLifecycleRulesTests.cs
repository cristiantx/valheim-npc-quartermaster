using System;
namespace ValheimNpcCompanions.Tests
{
    public static class SettlerLifecycleRulesTests
    {
        private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        public static void Run()
        {
            Check(SettlerLifecycleRules.RestoreFollow(false,false,false,false,false), "explicit paused follow can reload");
            Check(!SettlerLifecycleRules.RestoreFollow(true,false,false,false,false), "saved follow cannot pause resumed sorting");
            Check(!SettlerLifecycleRules.RestoreFollow(false,true,false,false,false), "saved follow cannot override defense");
            Check(!SettlerLifecycleRules.RestoreFollow(false,false,true,false,false), "saved follow cannot override temporary act");
            Check(!SettlerLifecycleRules.RestoreFollow(false,false,false,true,false), "saved follow waits for recovery and editing");
            Check(!SettlerLifecycleRules.RestoreFollow(false,false,false,false,true), "persistent deferred follow takes priority over old name");
            Check(SettlerLifecycleRules.ResetWork(true,true,4,5), "network recreation cancels orphaned pending request on surviving owner");
            Check(SettlerLifecycleRules.ResetWork(false,true,5,5), "ownership acquisition resets volatile work");
            Check(SettlerLifecycleRules.ResetWork(true,false,5,5), "ownership loss cancels local callbacks");
            Check(!SettlerLifecycleRules.ResetWork(true,true,5,5), "steady session retains active movement");
        }
    }
}
