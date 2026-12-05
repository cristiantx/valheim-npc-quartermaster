using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;
namespace ValheimNpcCompanions
{
    internal static partial class QuartermasterNetwork
    {
        private sealed class RulePreservationRequest { internal long Sender; internal QuartermasterMessage Message; internal float Expires; }
        private static readonly Dictionary<string, RulePreservationRequest> RulePreservationRequests = new Dictionary<string, RulePreservationRequest>();
        internal static bool RuleMigrationBusy(string npc)
        { return Editors.ContainsKey(npc) || FunBusy(npc) || ConfigurationRequests.Values.Any(r => r.Message.Npc == npc) || GuardRequests.Values.Any(r => r.Message.Npc == npc); }
        private static void StageConfigurationRules(string request, ConfigurationRequest pending)
        {
            foreach (var rule in pending.RuleEdits) {
                // Rule definitions belong to the chest. Assignment changes only after
                // its native owner has saved those definitions and NPC references commit.
                SetAssignment(rule.Id, WorldAccess.AssignedNpc(rule.Id), pending.Message.Npc, rule);
            }
            if (!RulesPreserved(new QuartermasterConfig { Chests = pending.RuleEdits })) return;
            pending.RulesApplied = true; pending.Expires = Time.realtimeSinceStartup + 25f;
            DispatchConfiguration(request, pending);
        }
        private static bool RulesPreserved(QuartermasterConfig config)
        {
            foreach (var rule in config.Chests) {
                if (!WorldAccess.IsPersistentKey(rule.Id)) { if (rule.Categories.Count > 0 || rule.Items.Count > 0 || rule.Label != "") return false; continue; }
                var chest = WorldAccess.Data(rule.Id);
                if (chest == null) { if (rule.Categories.Count > 0 || rule.Items.Count > 0 || rule.Label != "") return false; continue; }
                if (!StableReferences.Ready(rule.Id) || chest.GetString(WorldAccess.ChestRulesKey, "") != JsonConvert.SerializeObject(ChestRulePersistence.Copy(rule, rule.Id))) return false;
            }
            return true;
        }
        private static bool ReceiveRulePreservation(long sender, QuartermasterMessage message)
        {
            if (message.Kind != "preserverules") return false;
            if (!ZNet.instance || !ZNet.instance.IsServer()) return true;
            var data = WorldAccess.Data(message.Npc);
            if (!WorldAccess.IsNpc(data) || data.GetOwner() != sender) { Reply(sender, message, "Settler ownership changed while preserving rules."); return true; }
            RulePreservationRequests[message.Request] = new RulePreservationRequest { Sender = sender, Message = message, Expires = Time.realtimeSinceStartup + 10f };
            TickRulePreservation(); return true;
        }
        private static void TickRulePreservation()
        {
            if (!ZNet.instance || !ZNet.instance.IsServer()) return;
            foreach (var pair in RulePreservationRequests.ToArray()) {
                var request = pair.Value; var m = request.Message; var data = WorldAccess.Data(m.Npc);
                if (data == null || data.GetOwner() != request.Sender || Time.realtimeSinceStartup > request.Expires) {
                    RulePreservationRequests.Remove(pair.Key); Reply(request.Sender, m, "Preserving chest rules is waiting for synchronization; retrying."); continue;
                }
                // RPC contents are not proof. Wait for the NPC owner's actual native config packet.
                if (data.DataRevision < m.DataRevision || data.GetString(WorldAccess.ConfigKey, "") != m.Config) continue;
                var config = WorldAccess.Config(data);
                foreach (var rule in config.Chests) SetAssignment(rule.Id, WorldAccess.AssignedNpc(rule.Id), m.Npc, rule);
                if (!RulesPreserved(config)) continue;
                RulePreservationRequests.Remove(pair.Key); Reply(request.Sender, m);
            }
        }
    }
    public sealed class ChestRuleMigration : MonoBehaviour
    {
        private string acknowledged, requested;
        private float retryAt, expires;
        private int generation = -1, epoch;
        private float nextTick;
        private void Update()
        {
            if (Time.realtimeSinceStartup < nextTick) return;
            nextTick = Time.realtimeSinceStartup + 2f;
            Ready();
        }
        internal bool Ready()
        {
            var worker = GetComponent<Quartermaster>();
            if (!worker || !worker.IsOwner) return false;
            var view = GetComponent<ZNetView>();
            var stored = WorldAccess.StoredConfig(view.GetZDO());
            if (stored.SchemaVersion >= 2) return true;
            if (QuartermasterNetwork.RuleMigrationBusy(worker.Id) || worker.TransferPending || GetComponent<SettlerFun>().Active) return false;
            var stamp = view.GetZDO().GetString(WorldAccess.ConfigKey, "");
            if (stored.Chests.Count == 0 || acknowledged == stamp) {
                var migrated = worker.GetConfig(); migrated.SchemaVersion = 2; migrated.Revision++;
                view.GetZDO().Set(WorldAccess.ConfigKey, WorldAccess.SerializeConfig(migrated));
                WorldAccess.InvalidateAssignments();
                ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid);
                return true;
            }
            if (generation != QuartermasterNetwork.Generation || requested != null && Time.realtimeSinceStartup > expires) {
                generation = QuartermasterNetwork.Generation; epoch++; requested = null; retryAt = 0;
            }
            if (requested != null || Time.realtimeSinceStartup < retryAt) return false;
            requested = stamp; expires = Time.realtimeSinceStartup + 12f; var token = ++epoch;
            ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid);
            QuartermasterNetwork.Request(new QuartermasterMessage { Kind = "preserverules", Npc = worker.Id,
                Config = stamp, DataRevision = view.GetZDO().DataRevision }, reply => {
                if (!this || token != epoch || !worker || !worker.IsOwner) return;
                requested = null; retryAt = Time.realtimeSinceStartup + 2f;
                if (reply.Error == null) acknowledged = stamp;
            });
            return false;
        }
    }
    [HarmonyPatch(typeof(Character), "CheckDeath")]
    internal static class PreserveChestRulesBeforeDeath
    {
        private static bool Prefix(Character __instance)
        {
            var worker = __instance.GetComponent<Quartermaster>();
            if (!worker || !worker.IsOwner || __instance.IsDead() || __instance.GetHealth() > 0) return true;
            // Do not destroy legacy rule data until migration onto its actual chests is confirmed.
            // This never heals the settler or mutates any chest contents.
            return worker.GetComponent<ChestRuleMigration>().Ready();
        }
    }
}
