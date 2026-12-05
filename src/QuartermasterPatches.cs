using HarmonyLib;
using System.Linq;

namespace ValheimNpcCompanions
{
    [HarmonyPatch(typeof(Tameable), "UpdateSavedFollowTarget")]
    internal static class RestoreSettlerFollow
    {
        private static bool Prefix(Tameable __instance)
        {
            var worker = __instance.GetComponent<Quartermaster>();
            if (!worker) return true;
            if (!worker.IsOwner || RecruitmentService.IsVisitor(worker)) return false;
            var view = worker.GetComponent<ZNetView>();
            var data = view.GetZDO();
            if (worker.GetConfig().Enabled) { worker.ClearSavedFollow(); return false; }
            if (!SettlerLifecycleRules.RestoreFollow(false, worker.Guarding, worker.GetComponent<SettlerFun>().Active,
                worker.TransferPending || QuartermasterNetwork.IsEditing(worker.Id), data.GetLong(AlarmResponder.FollowKey, 0L) != 0)) return false;
            var ai = worker.GetComponent<MonsterAI>();
            if (ai.GetFollowTarget()) return false;
            var name = data.GetString(ZDOVars.s_follow, "");
            if (name == "") return false;
            var player = Player.GetAllPlayers().FirstOrDefault(p => p && !p.IsDead() && p.GetPlayerName() == name);
            // Native restoration calls Command/RPC_Command, which is also our explicit
            // pause hook. Restore the existing follow target without issuing a new order.
            if (player) { ai.ResetPatrolPoint(); ai.SetFollowTarget(player.gameObject); }
            return false;
        }
    }
    [HarmonyPatch(typeof(Tameable), "Interact")]
    internal static class ManageInteraction
    {
        private static bool Prefix(Tameable __instance, Humanoid user, bool hold, bool alt, ref bool __result)
        {
            var worker = __instance.GetComponent<Quartermaster>();
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (worker && !hold && user == Player.m_localPlayer && keyboard != null && keyboard.ctrlKey.isPressed && keyboard.shiftKey.isPressed && ZNet.instance && ZNet.instance.IsServer()) {
                SettlerFunUI.Open(worker); __result = true; return false;
            }
            if (worker && RecruitmentService.IsVisitor(worker)) {
                if (!hold && user == Player.m_localPlayer) RecruitmentUI.OpenVisitor(worker);
                __result = true; return false;
            }
            if (worker && !hold && user == Player.m_localPlayer && !alt) NpcSpeech.ExplainSetup(worker);
            if (!worker || !alt || hold) return true;
            if (user == Player.m_localPlayer) QuartermasterUI.Open(worker);
            __result = true; return false;
        }
    }
    [HarmonyPatch(typeof(Tameable), "RPC_Command")]
    internal static class PauseOnCommand
    {
        private static bool Prefix(Tameable __instance)
        { var worker = __instance.GetComponent<Quartermaster>(); if (worker && (worker.Guarding || RecruitmentService.IsVisitor(worker))) return false; if (worker) worker.PauseForFollow(); return true; }
    }
    [HarmonyPatch(typeof(Tameable), "GetHoverText")]
    internal static class ManageHover
    {
        private static void Postfix(Tameable __instance, ref string __result)
        {
            var worker = __instance.GetComponent<Quartermaster>();
            if (worker && RecruitmentService.IsVisitor(worker)) { __result = worker.DisplayName + "\n" + worker.StatusText + "\n[E] Speak to traveller"; return; }
            if (worker) __result = worker.DisplayName + "\n" + worker.StatusText +
                (worker.Guarding ? "\n[npc continue] Resume storage" : "\n[E] Follow / stay") + "\n[Shift+E] Manage storage / defense";
        }
    }
    [HarmonyPatch(typeof(MonsterAI), "UpdateAI")]
    internal static class WorkMovement
    {
        private static bool Prefix(MonsterAI __instance, float dt, ref bool __result)
        {
            var worker = __instance.GetComponent<Quartermaster>();
            if (worker && worker.IsOwner && worker.GetComponent<Humanoid>().GetHealth() <= 0) {
                worker.GetComponent<Humanoid>().SetMoveDir(UnityEngine.Vector3.zero); __result = true; return false;
            }
            if (worker && worker.IsOwner && RecruitmentService.IsVisitor(worker)) {
                worker.GetComponent<RecruitmentVisitor>().MoveAI(dt); __result = true; return false;
            }
            if (worker && worker.IsOwner && QuartermasterNetwork.IsEditing(worker.Id)) {
                var body = worker.GetComponent<Humanoid>(); NativeGuardAI.SetBlocking(body, false);
                body.SetMoveDir(UnityEngine.Vector3.zero); __result = true; return false;
            }
            if (worker && worker.IsOwner && worker.Guarding) {
                if (worker.GetComponent<HomeDefender>().PrepareAI(dt)) return true;
                __result = true; return false;
            }
            var fun = worker ? worker.GetComponent<SettlerFun>() : null;
            if (worker && worker.IsOwner && fun && fun.Performing) { fun.HoldStill(); __result = true; return false; }
            var rest = worker ? worker.GetComponent<IdleRest>() : null;
            if (worker && worker.IsOwner && !worker.Working && rest && rest.ControlsMovement) { rest.MoveAI(dt); __result = true; return false; }
            if (!worker || !worker.Working) return true;
            worker.MoveAI(dt); __result = true; return false;
        }
    }
    [HarmonyPatch(typeof(Container), "RPC_RequestOpen")]
    internal static class ReserveOpenRpc
    {
        private static bool Prefix(Container __instance) { return !QuartermasterNetwork.IsReserved(WorldAccess.Key(__instance)); }
    }
    [HarmonyPatch(typeof(Container), "RPC_RequestStack")]
    internal static class ReserveStackRpc
    {
        private static bool Prefix(Container __instance) { return !QuartermasterNetwork.IsReserved(WorldAccess.Key(__instance)); }
    }
    [HarmonyPatch(typeof(Container), "RPC_RequestTakeAll")]
    internal static class ReserveTakeAllRpc
    {
        private static bool Prefix(Container __instance) { return !QuartermasterNetwork.IsReserved(WorldAccess.Key(__instance)); }
    }
    [HarmonyPatch(typeof(Container), "RPC_StackResponse")]
    internal static class ReserveStackResponse
    {
        private static bool Prefix(Container __instance) { return !QuartermasterNetwork.IsReserved(WorldAccess.Key(__instance)); }
    }
    [HarmonyPatch(typeof(Container), "RPC_TakeAllResponse")]
    internal static class ReserveTakeAllResponse
    {
        private static bool Prefix(Container __instance) { return !QuartermasterNetwork.IsReserved(WorldAccess.Key(__instance)); }
    }
    [HarmonyPatch(typeof(Container), "Interact")]
    internal static class ReserveInteract
    {
        private static bool Prefix(Container __instance, ref bool __result)
        {
            if (!QuartermasterNetwork.IsReserved(WorldAccess.Key(__instance))) return true;
            __result = false; return false;
        }
    }
    [HarmonyPatch(typeof(WearNTear), "Destroy")]
    internal static class ReserveDestruction
    {
        private static bool Prefix(WearNTear __instance)
        {
            var chest = __instance.GetComponent<Container>();
            return !chest || !QuartermasterNetwork.IsReserved(WorldAccess.Key(chest));
        }
    }
    [HarmonyPatch(typeof(Character), "RPC_Damage")]
    internal static class PreservePendingCargo
    {
        private static bool Prefix(Character __instance)
        {
            var worker = __instance.GetComponent<Quartermaster>();
            if (worker && !worker.TransferPending) { var rest = worker.GetComponent<IdleRest>(); if (rest) rest.Wake(); }
            return !worker || !worker.TransferPending;
        }
    }
}
