using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
namespace ValheimNpcCompanions
{
    // Read-only host snapshots: never load/save a live container or request ownership.
    internal static class SettlementStatus
    {
        private static string cached;
        private static float cacheUntil;
        private static ZDOMan world;
        private static int generation = -1;
        internal static bool Receive(long sender, QuartermasterMessage message)
        {
            if (message.Kind != "settlement_status") return false;
            if (!ZNet.instance || !ZNet.instance.IsServer() || ZDOMan.instance == null || QuartermasterNetwork.PlayerId(sender) == 0 ||
                (sender != WorldAccess.Self && ZNet.instance.GetPeer(sender) == null)) return true;
            if (world != ZDOMan.instance || generation != QuartermasterNetwork.Generation) {
                world = ZDOMan.instance; generation = QuartermasterNetwork.Generation; cached = null;
            }
            if (cached == null || Time.realtimeSinceStartup >= cacheUntil) {
                var records = new List<ZDO>(); int index = 0;
                while (!world.GetAllZDOsWithPrefabIterative(Plugin.PrefabName, records, ref index)) { }
                var result = new List<SettlementEntry>();
                foreach (var record in records) {
                    if (!record.IsValid() || record.GetBool(RecruitmentVisitor.VisitorKey, false) || record.GetFloat(ZDOVars.s_health, 1) <= 0) continue;
                    try { result.Add(Read(record)); }
                    catch (Exception ex) { Plugin.Log.LogWarning("Settlement status unavailable for one settler: " + ex.Message); }
                }
                cached = JsonConvert.SerializeObject(result); cacheUntil = Time.realtimeSinceStartup + 2f;
            }
            QuartermasterNetwork.Reply(sender, message, null, cached); return true;
        }
        private static string Items(string snapshot, int slot = -1)
        {
            if (string.IsNullOrEmpty(snapshot)) return "None";
            try {
            var inventory = WorldAccess.Inventory(snapshot, 4, 1);
            var item = inventory.GetAllItems().FirstOrDefault(i => slot < 0 || i.m_gridPos.x == slot);
            return item == null ? "None" : SettlementRules.Plain(WorldAccess.Name(item), 40) + " ×" + item.m_stack;
            } catch (Exception) { return "Snapshot unavailable"; }
        }
        private static SettlementEntry Read(ZDO record)
        {
            var config = WorldAccess.Config(record); var p = record.GetPosition();
            var problems = string.Join("\n", Quartermaster.FarmerProblems(record, config)
                .Concat(new[] { record.GetString(WorldAccess.ProblemKey, "") }).Where(problem => problem.Length > 0));
            var entry = new SettlementEntry { Id = record.m_uid.ToString(), Name = SettlementRules.Plain(record.GetString(ZDOVars.s_tamedName, "Unnamed"), 32),
                X = p.x, Y = p.y, Z = p.z, Health = record.GetFloat(ZDOVars.s_health, 200), MaxHealth = record.GetFloat(ZDOVars.s_maxHealth, 200),
                Activity = SettlementRules.Plain(record.GetString(WorldAccess.StatusKey, "Waiting for simulation")),
                Problems = SettlementRules.Plain(problems, 1600), HasHome = config.HasHome,
                Cargo = Items(record.GetString(WorldAccess.CargoKey, "")), Food = Items(record.GetString(ZDOVars.s_items, ""), 2) };
            try {
            var meal = JsonConvert.DeserializeObject<NpcMeal>(record.GetString(NpcCare.MealKey, ""));
            if (meal != null && meal.Remaining > 0) entry.Food += " • Healing: " + SettlementRules.Plain(meal.Name, 32) + " (" + Mathf.CeilToInt(meal.Remaining / 60) + " min)";
            } catch (Exception) { entry.Food += " • Healing report unavailable"; }
            foreach (var rule in config.Chests ?? new List<ChestRule>()) {
                var chest = WorldAccess.Data(rule.Id); var label = WorldAccess.ChestName(rule.Id);
                label = ChestNameRules.Display(label, WorldAccess.HasExplicitChestName(rule.Id), rule.Label, "chest");
                var pos = chest == null ? Vector3.zero : chest.GetPosition();
                entry.Chests.Add(new SettlementChest { Id = rule.Id, Name = SettlementRules.Plain(label, 64), Missing = chest == null,
                    X = pos.x, Y = pos.y, Z = pos.z, Related = SettlementRules.Related(entry.Problems, label) });
            }
            return entry;
        }
    }
}




