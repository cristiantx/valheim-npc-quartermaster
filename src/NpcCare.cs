using System;
using Newtonsoft.Json;
using UnityEngine;

namespace ValheimNpcCompanions
{
    internal sealed class NpcMeal { public string Name = ""; public float Remaining, Regen; }
    public sealed class NpcCare : MonoBehaviour
    {
        internal const string MealKey = "npcqm_food_healing_v1";
        private Quartermaster worker; private NpcEquipment equipment; private Character body; private MonsterAI ai; private ZNetView view;
        private bool owned; private float nextTick, lastTick, lastDamage, previousHealth;
        private void Awake() { worker = GetComponent<Quartermaster>(); equipment = GetComponent<NpcEquipment>(); body = GetComponent<Character>(); ai = GetComponent<MonsterAI>(); view = GetComponent<ZNetView>(); }
        private static NpcMeal Read(ZDO data)
        {
            try {
                var meal = JsonConvert.DeserializeObject<NpcMeal>(data.GetString(MealKey, ""));
                return meal != null && NpcCareRules.IsFood(1, meal.Regen, meal.Remaining) ? meal : new NpcMeal();
            } catch (Exception) { return new NpcMeal(); }
        }
        internal static string Summary(Quartermaster npc)
        {
            if (!npc) return "";
            var data = WorldAccess.Data(npc.Id); if (data == null) return "";
            var body = npc.GetComponent<Character>(); var meal = Read(data);
            return "Health " + body.GetHealth().ToString("0") + "/" + body.GetMaxHealth().ToString("0") +
                (meal.Remaining > 0 ? " • " + meal.Name + " " + Mathf.CeilToInt(meal.Remaining / 60f) + " min" : " • No active food");
        }
        private void Update()
        {
            var owner = worker && worker.IsOwner;
            if (owner != owned) { owned = owner; lastTick = Time.time; lastDamage = Time.time; previousHealth = body.GetHealth(); }
            if (!owner || body.IsDead() || body.GetHealth() <= 0 || RecruitmentService.IsVisitor(worker) || Time.time < nextTick) return;
            nextTick = Time.time + 1f;
            var elapsed = (float)NpcCareRules.EffectiveDelta(lastTick, Time.time); lastTick = Time.time;
            var health = body.GetHealth(); if (health < previousHealth - .01f) lastDamage = Time.time; previousHealth = health;
            if (!equipment.EnsureLayout() || worker.TransferPending || QuartermasterNetwork.IsEditing(worker.Id) || NpcEquipment.EquipmentContainer(worker).IsInUse()) return;
            NpcEquipment.Refresh(NpcEquipment.EquipmentContainer(worker));
            var data = view.GetZDO(); var meal = Read(data);
            var combat = body.InAttack() || (ai && ai.GetTargetCreature()) || Time.time - lastDamage < 10f;
            var food = equipment.Food;
            if (NpcCareRules.ShouldEat(true, false, combat, health, body.GetMaxHealth(), meal.Remaining > 0, NpcEquipment.IsFood(food))) {
                var next = new NpcMeal { Name = WorldAccess.Name(food), Remaining = food.m_shared.m_foodBurnTime, Regen = food.m_shared.m_foodRegen };
                if (equipment.ConsumeFood(() => data.Set(MealKey, JsonConvert.SerializeObject(next)))) meal = next;
            }
            if (meal.Remaining <= 0) return;
            var duration = Math.Min(elapsed, meal.Remaining);
            if (!combat) {
                var rest = GetComponent<IdleRest>();
                body.Heal(NpcCareRules.HealAmount(meal.Regen, duration, rest && rest.Resting), false);
                previousHealth = body.GetHealth();
            }
            meal.Remaining = Math.Max(0, meal.Remaining - elapsed);
            data.Set(MealKey, meal.Remaining > 0 ? JsonConvert.SerializeObject(meal) : "");
            ZDOMan.instance.ForceSendZDO(WorldAccess.Server, data.m_uid);
        }
    }
}
