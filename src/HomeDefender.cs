using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ValheimNpcCompanions
{
    internal static class GuardEquipment
    {
        internal static ItemDrop.ItemData SelectWeapon(ItemDrop.ItemData right, ItemDrop.ItemData left)
        {
            if (right != null && right.IsWeapon()) return right;
            if (left != null && left.IsWeapon() && left.m_shared.m_itemType != ItemDrop.ItemData.ItemType.Torch) return left;
            return null;
        }
    }

    internal static class NativeGuardAI
    {
        private static readonly System.Reflection.MethodInfo Target = AccessTools.Method(typeof(MonsterAI), "SetTarget", new[] { typeof(Character) });
        private static readonly System.Reflection.FieldInfo CurrentTarget = AccessTools.Field(typeof(MonsterAI), "m_targetCreature");
        private static readonly System.Reflection.FieldInfo Sleeping = AccessTools.Field(typeof(MonsterAI), "m_sleeping");
        private static readonly System.Reflection.FieldInfo StaticTarget = AccessTools.Field(typeof(MonsterAI), "m_targetStatic");
        private static readonly System.Reflection.MethodInfo Alert = AccessTools.Method(typeof(MonsterAI), "SetAlerted", new[] { typeof(bool) });
        private static readonly System.Reflection.MethodInfo Patrol = AccessTools.Method(typeof(BaseAI), "SetPatrolPoint", new[] { typeof(Vector3) });
        private static readonly System.Reflection.FieldInfo Blocking = AccessTools.Field(typeof(Character), "m_blocking");
        private static readonly System.Reflection.MethodInfo Look = AccessTools.Method(typeof(BaseAI), "LookAt", new[] { typeof(Vector3) });
        internal static void SetBlocking(Humanoid body, bool block) { Blocking.SetValue(body, block); }
        internal static void LookAt(MonsterAI ai, Vector3 point) { Look.Invoke(ai, new object[] { point }); }
        internal static void SetTarget(MonsterAI ai, Character target)
        {
            if ((Character)CurrentTarget.GetValue(ai) == target) return;
            // Native SetTarget only fills an empty target and treats null as a no-op.
            CurrentTarget.SetValue(ai, null);
            if (target) Target.Invoke(ai, new object[] { target });
        }
        internal static void SetAlerted(MonsterAI ai, bool alerted) { Alert.Invoke(ai, new object[] { alerted }); }
        internal static void SetPatrolPoint(MonsterAI ai, Vector3 point) { Patrol.Invoke(ai, new object[] { point }); }
        internal static void ResetLoadedCreatureState(MonsterAI ai)
        {
            // Settler rest is managed by IdleRest, not the creature sleep system.
            Sleeping.SetValue(ai, false); StaticTarget.SetValue(ai, null);
            SetTarget(ai, null); SetAlerted(ai, false);
            var view = ai.GetComponent<ZNetView>();
            if (view && view.IsValid() && view.IsOwner()) view.GetZDO().Set(ZDOVars.s_sleeping, false);
        }
    }

    public sealed class HomeDefender : MonoBehaviour
    {
        private Quartermaster worker;
        private Humanoid body;
        private MonsterAI ai;
        private bool active;
        private float nextTarget;
        private float? originalAlertRange;
        private void RestoreGuardBoundary()
        { if (ai && originalAlertRange.HasValue) ai.m_alertRange = originalAlertRange.Value; originalAlertRange = null; }
        private void OnDisable() { RestoreGuardBoundary(); }
        private Character progressTarget;
        private float progressAt, closestDistance;
        private void Awake() { worker = GetComponent<Quartermaster>(); body = GetComponent<Humanoid>(); ai = GetComponent<MonsterAI>(); }
        internal void StopGuarding()
        {
            RestoreGuardBoundary();
            var equipment = GetComponent<NpcEquipment>();
            if (equipment) { equipment.FlushDurability(); equipment.ClearCombatGear(); }
            active = false; NativeGuardAI.SetBlocking(body, false); NativeGuardAI.SetTarget(ai, null); NativeGuardAI.SetAlerted(ai, false);
        }
        internal void OwnershipChanged(bool owner)
        { RestoreGuardBoundary(); active = false; NativeGuardAI.SetBlocking(body, false); var equipment = GetComponent<NpcEquipment>(); if (equipment) equipment.ClearCombatGear(); }
        internal bool AllowedTarget(Character target)
        {
            return target && target != body && !target.IsDead() && !target.IsPlayer() && !target.IsTamed() &&
                target.GetComponent<MonsterAI>() && BaseAI.IsEnemy(body, target) &&
                Vector3.Distance(target.transform.position, WorldAccess.Home(worker.GetConfig())) <= worker.GetConfig().WorkRadius;
        }
        // True lets the vanilla MonsterAI handle combat. False means we are returning inside the guard boundary.
        internal bool PrepareAI(float dt)
        {
            if (!worker || !worker.IsOwner || !worker.Guarding) return true;
            NativeGuardAI.SetBlocking(body, false);
            var view = GetComponent<ZNetView>(); var data = view.GetZDO(); var config = worker.GetConfig();
            // Native UpdateTarget discards tamed patrol targets beyond m_alertRange
            // from home. The skeleton default (20m) conflicts with our saved radius.
            if (!originalAlertRange.HasValue) originalAlertRange = ai.m_alertRange;
            ai.m_alertRange = GuardBoundaryRules.AlertRange(originalAlertRange.Value, config.WorkRadius, true);
            if (worker.TransferPending || QuartermasterNetwork.IsEditing(worker.Id)) {
                data.Set(AlarmResponder.ProblemKey, "I need a moment! Finish with my inventory or management panel so I can defend.");
                body.SetMoveDir(Vector3.zero); return false;
            }
            if (!GetComponent<NpcEquipment>().EquipCombatGear()) {
                data.Set(AlarmResponder.ProblemKey, "I can't fight with this equipment! Give me a usable melee weapon and compatible shield, and repair anything broken.");
                data.Set(WorldAccess.StatusKey, "Guard blocked: equipment broken or incompatible"); body.SetMoveDir(Vector3.zero); return false;
            }
            if (!active) {
                active = true;
                ai.SetFollowTarget(null); NativeGuardAI.SetPatrolPoint(ai, WorldAccess.Home(config)); nextTarget = 0;
            }
            var home = WorldAccess.Home(config);
            if (Vector3.Distance(transform.position, home) > config.WorkRadius) {
                NativeGuardAI.SetTarget(ai, null); NativeGuardAI.SetAlerted(ai, false);
                data.Set(WorldAccess.StatusKey, "Guard: returning home");
                WorldAccess.Move.Invoke(ai, new object[] { dt, WorldAccess.MovementTarget(worker, home), 1f, false }); return false;
            }
            if (Time.time >= nextTarget) {
                nextTarget = Time.time + 1f;
                var enemy = Character.GetAllCharacters().Where(AllowedTarget).OrderBy(c => Vector3.Distance(transform.position, c.transform.position)).FirstOrDefault();
                NativeGuardAI.SetTarget(ai, enemy); NativeGuardAI.SetAlerted(ai, enemy != null);
            }
            var target = ai.GetTargetCreature();
            if (!AllowedTarget(target)) NativeGuardAI.SetTarget(ai, null);
            var equipment = GetComponent<NpcEquipment>();
            var problem = "";
            if (AllowedTarget(target)) {
                var distance = Vector3.Distance(transform.position, target.transform.position);
                if (progressTarget != target) { progressTarget = target; closestDistance = distance; progressAt = Time.time; }
                if (body.InAttack() || distance < closestDistance - .25f) { closestDistance = distance; progressAt = Time.time; }
                if (Time.time - progressAt >= 30f) problem = "I can't reach or strike that enemy! Help me or clear a path.";
                else if (!equipment.HasWeapon) problem = "I'm defending with my fists! I need a melee weapon.";
            } else { progressTarget = null; progressAt = Time.time; }
            data.Set(AlarmResponder.ProblemKey, problem);
            if (AllowedTarget(target) && equipment.HasShield && target.InAttack() && !body.InAttack() &&
                Vector3.Distance(transform.position, target.transform.position) <= 3.5f) {
                NativeGuardAI.LookAt(ai, target.transform.position);
                NativeGuardAI.SetBlocking(body, true); body.SetMoveDir(Vector3.zero);
                data.Set(WorldAccess.StatusKey, "Guard: blocking with assigned shield"); return false;
            }
            data.Set(WorldAccess.StatusKey, ai.GetTargetCreature() ? "Guard: fighting near home" :
                data.GetString(AlarmResponder.AlarmKey, "") != "" ? "Alarm: defending home until the area is clear" :
                equipment.HasWeapon ? "On guard: storage paused until Continue" : "On guard (unarmed): storage paused until Continue");
            return true;
        }
    }
    [HarmonyPatch(typeof(MonsterAI), "UpdateTarget")]
    internal static class GuardTargetBoundary
    {
        private static void Postfix(MonsterAI __instance, ref Character ___m_targetCreature, ref StaticTarget ___m_targetStatic,
            ref bool canHearTarget, ref bool canSeeTarget)
        {
            var worker = __instance.GetComponent<Quartermaster>();
            if (!worker || !worker.IsOwner || !worker.Guarding) return;
            ___m_targetStatic = null;
            if (!__instance.GetComponent<HomeDefender>().AllowedTarget(___m_targetCreature)) {
                NativeGuardAI.SetTarget(__instance, null); canHearTarget = canSeeTarget = false;
            }
        }
    }
}

