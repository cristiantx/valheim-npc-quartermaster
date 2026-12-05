using System;
using System.Linq;

namespace ValheimNpcCompanions
{
    public enum NpcSetupNeed { None, Home, Chests, Rules }
    public static class NpcDialogueRules
    {
        public static NpcSetupNeed Need(QuartermasterConfig config)
        {
            if (config == null || !config.HasHome) return NpcSetupNeed.Home;
            if (config.Chests == null || config.Chests.Count == 0) return NpcSetupNeed.Chests;
            if (!config.Chests.Any(c => c != null && ((c.Categories != null && c.Categories.Count > 0) || (c.Items != null && c.Items.Count > 0)))) return NpcSetupNeed.Rules;
            return NpcSetupNeed.None;
        }
        public static string Message(NpcSetupNeed need)
        {
            switch (need) {
                case NpcSetupNeed.Home: return "I need a home before I can sort. Shift+E → Set home here → Save changes.";
                case NpcSetupNeed.Chests: return "My home is ready. Assign me some nearby chests and I'll keep them sorted.";
                case NpcSetupNeed.Rules: return "Tell me what belongs in each chest: choose categories or individual items.";
                default: return "";
            }
        }
    }
    public sealed class NpcDialogueGate
    {
        private NpcSetupNeed current;
        private bool announced;
        private double nextAllowed;
        public NpcSetupNeed Current { get { return current; } }
        public void Observe(NpcSetupNeed need)
        {
            if (need == current) return;
            current = need; announced = false; nextAllowed = 0;
        }
        public bool TrySpeak(NpcSetupNeed need, double now, bool requested)
        {
            Observe(need);
            if (need == NpcSetupNeed.None || double.IsNaN(now) || double.IsInfinity(now) || now < nextAllowed || (!requested && announced)) return false;
            announced = true; nextAllowed = now + 30; return true;
        }
    }
}
