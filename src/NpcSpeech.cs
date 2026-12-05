using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ValheimNpcCompanions
{
    internal static class NpcSpeech
    {
        private static readonly Dictionary<string, NpcDialogueGate> Gates = new Dictionary<string, NpcDialogueGate>();
        private static readonly HashSet<Quartermaster> Speaking = new HashSet<Quartermaster>();
        private static readonly Dictionary<string, string> CombatMessages = new Dictionary<string, string>();
        private static readonly Dictionary<string, HashSet<string>> FarmMessages = new Dictionary<string, HashSet<string>>();
        private static float nextCheck, nextAutomatic;
        private static NpcDialogueGate Gate(Quartermaster npc)
        {
            NpcDialogueGate gate;
            if (!Gates.TryGetValue(npc.Id, out gate)) Gates[npc.Id] = gate = new NpcDialogueGate();
            return gate;
        }
        private static bool Available(Quartermaster npc)
        {
            if (!npc || npc.Id == "" || !Player.m_localPlayer || Player.m_localPlayer.IsDead() || !Chat.instance || RecruitmentService.IsVisitor(npc)) return false;
            var body = npc.GetComponent<Character>(); var ai = npc.GetComponent<MonsterAI>();
            var fun = npc.GetComponent<SettlerFun>();
            return body && !body.IsDead() && !npc.Guarding && (!fun || !fun.Active) && (!ai || !ai.GetTargetCreature()) &&
                Vector3.Distance(npc.transform.position, Player.m_localPlayer.transform.position) <= 30f;
        }
        internal static void ExplainSetup(Quartermaster npc)
        { if (Available(npc)) Say(npc, NpcDialogueRules.Need(npc.GetConfig()), true); }
        private static bool Say(Quartermaster npc, NpcSetupNeed need, bool requested)
        {
            if (!Gate(npc).TrySpeak(need, Time.unscaledTime, requested)) return false;
            var text = NpcDialogueRules.Message(need);
            Chat.instance.SetNpcText(npc.gameObject, Vector3.up * 2.1f, 30f, 8f, npc.DisplayName, text, false);
            Speaking.Add(npc);
            if (requested && MessageHud.instance) MessageHud.instance.ShowMessage(MessageHud.MessageType.TopLeft, npc.DisplayName + ": " + text);
            return true;
        }
        internal static void Tick()
        {
            if (!Player.m_localPlayer || !Chat.instance || Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 2f;
            var workers = Object.FindObjectsByType<Quartermaster>(FindObjectsSortMode.None);
            var live = new HashSet<string>(workers.Where(n => n && n.Id != "").Select(n => n.Id));
            foreach (var id in Gates.Keys.Where(id => !live.Contains(id)).ToArray()) Gates.Remove(id);
            foreach (var id in FarmMessages.Keys.Where(id => !live.Contains(id)).ToArray()) FarmMessages.Remove(id);
            foreach (var npc in Speaking.Where(n => !n).ToArray()) Speaking.Remove(npc);
            foreach (var npc in workers.OrderBy(n => Vector3.Distance(n.transform.position, Player.m_localPlayer.transform.position))) {
                if (npc.Id == "" || RecruitmentService.IsVisitor(npc)) continue;
                var data = npc.GetComponent<ZNetView>().GetZDO();
                var combatProblem = data.GetString(AlarmResponder.ProblemKey, "");
                string previousCombat;
                if (combatProblem == "") CombatMessages.Remove(npc.Id);
                else if ((!CombatMessages.TryGetValue(npc.Id, out previousCombat) || previousCombat != combatProblem) &&
                    Time.unscaledTime >= nextAutomatic && !Player.m_localPlayer.IsDead() &&
                    Vector3.Distance(Player.m_localPlayer.transform.position, npc.GetConfig().HasHome ? WorldAccess.Home(npc.GetConfig()) : npc.transform.position) <= npc.GetConfig().WorkRadius) {
                    CombatMessages[npc.Id] = combatProblem; nextAutomatic = Time.unscaledTime + 3f;
                    Chat.instance.SetNpcText(npc.gameObject, Vector3.up * 2.1f, 30f, 8f, npc.DisplayName, combatProblem, false);
                    Speaking.Add(npc);
                    if (MessageHud.instance) MessageHud.instance.ShowMessage(MessageHud.MessageType.TopLeft, npc.DisplayName + ": " + combatProblem);
                }
                if (combatProblem != "") continue;
                var config = npc.GetConfig();
                var farmProblems = Quartermaster.FarmerProblems(data, config).ToArray();
                var canSpeak = Time.unscaledTime >= nextAutomatic && !QuartermasterUI.IsOpen && !RecruitmentUI.IsOpen &&
                    !SettlerFunUI.IsOpen && !Menu.IsVisible() && !Console.IsVisible() && !Chat.instance.HasFocus() &&
                    (!InventoryGui.instance || !InventoryGui.IsVisible());
                if (farmProblems.Length > 0) {
                    HashSet<string> said;
                    if (!FarmMessages.TryGetValue(npc.Id, out said)) FarmMessages[npc.Id] = said = new HashSet<string>();
                    said.IntersectWith(farmProblems);
                    if (canSpeak && Available(npc)) {
                        var fresh = farmProblems.Where(problem => !said.Contains(problem)).ToArray();
                        if (fresh.Length > 0) {
                            var text = string.Join("\n", fresh);
                            Chat.instance.SetNpcText(npc.gameObject, Vector3.up * 2.1f, 30f, 8f, npc.DisplayName, text, false);
                            Speaking.Add(npc);
                            said.UnionWith(fresh);
                            nextAutomatic = Time.unscaledTime + 10f;
                        }
                    }
                    continue;
                }
                FarmMessages.Remove(npc.Id);
                var need = NpcDialogueRules.Need(config); var gate = Gate(npc);
                if (gate.Current != need && Speaking.Remove(npc)) Chat.instance.ClearNpcText(npc.gameObject);
                gate.Observe(need);
                if ((need != NpcSetupNeed.Home && !config.Enabled) || !canSpeak ||
                    Vector3.Distance(npc.transform.position, Player.m_localPlayer.transform.position) > 6f || !Available(npc)) continue;
                if (Say(npc, need, false)) nextAutomatic = Time.unscaledTime + 10f;
            }
        }
        internal static void Reset()
        {
            if (Chat.instance) foreach (var npc in Speaking) if (npc) Chat.instance.ClearNpcText(npc.gameObject);
            Gates.Clear(); CombatMessages.Clear(); FarmMessages.Clear(); Speaking.Clear(); nextCheck = nextAutomatic = 0;
        }
    }
}
