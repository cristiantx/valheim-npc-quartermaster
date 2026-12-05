using System;

namespace ValheimNpcCompanions.Tests
{
    public static class NpcDialogueRulesTests
    {
        public static void Run()
        {
            var config = new QuartermasterConfig();
            Check(NpcDialogueRules.Need(config) == NpcSetupNeed.Home, "unset home is explained first");
            config.HasHome = true;
            Check(NpcDialogueRules.Need(config) == NpcSetupNeed.Chests, "missing assignments are explained");
            config.Chests.Add(new ChestRule { Id = "source" });
            Check(NpcDialogueRules.Need(config) == NpcSetupNeed.Rules, "source-only assignments need a destination rule");
            config.Chests.Add(new ChestRule { Id = "destination" });
            config.Chests[1].Items.Add("Wood");
            Check(NpcDialogueRules.Need(config) == NpcSetupNeed.None, "individual destination completes setup");
            config.Chests[1].Items.Clear(); config.Chests[1].Categories.Add(ItemCategory.Wood);
            Check(NpcDialogueRules.Need(config) == NpcSetupNeed.None, "category destination completes setup");
            config.HasHome = false;
            Check(NpcDialogueRules.Need(config) == NpcSetupNeed.Home, "missing home wins even with configured rules");
            Check(NpcDialogueRules.Message(NpcSetupNeed.Home).Contains("Save changes"), "home reminder explains saving");
            var gate = new NpcDialogueGate();
            Check(gate.TrySpeak(NpcSetupNeed.Home, 10, false), "first nearby reminder is allowed");
            Check(!gate.TrySpeak(NpcSetupNeed.Home, 20, true), "rapid interaction cannot repeat speech");
            Check(!gate.TrySpeak(NpcSetupNeed.Home, 1000, false), "unresolved issue is not nagged automatically");
            Check(gate.TrySpeak(NpcSetupNeed.Home, 1000, true), "later explicit interaction can request a reminder");
            gate.Observe(NpcSetupNeed.None);
            Check(gate.TrySpeak(NpcSetupNeed.Home, 1001, false), "resolved then recurring issue is rearmed");
            Check(gate.TrySpeak(NpcSetupNeed.Chests, 1002, false), "next setup step can be explained");
            Check(!gate.TrySpeak(NpcSetupNeed.None, 1003, true), "configured NPC has no setup complaint");
            Check(!gate.TrySpeak(NpcSetupNeed.Home, double.NaN, true), "invalid times cannot consume a notification");
        }
        private static void Check(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
