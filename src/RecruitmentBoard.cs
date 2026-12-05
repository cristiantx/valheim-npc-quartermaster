using System;
using System.Reflection;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using TMPro;
using UnityEngine;

namespace ValheimNpcCompanions
{
    public sealed class RecruitmentBoard : MonoBehaviour, Interactable, Hoverable
    {
        internal const string PrefabName = "Crist_RecruitmentBoard";
        internal const string ActiveKey = "npcqm_recruit_active", PaidKey = "npcqm_recruit_paid", SponsorKey = "npcqm_recruit_sponsor";
        internal const string ArrivalKey = "npcqm_recruit_arrival", RemainingKey = "npcqm_recruit_remaining", CooldownKey = "npcqm_recruit_cooldown";
        internal const string VisitorKey = "npcqm_recruit_visitor", BusyKey = "npcqm_recruit_busy", StatusKey = "npcqm_recruit_status";
        private ZNetView view;
        private void OnDestroy() { RecruitmentOfferingInventory.Remove(this); }
        internal Container Offerings { get; private set; }
        internal string Id { get { return view && view.IsValid() ? WorldAccess.Key(view.GetZDO().m_uid) : ""; } }
        internal ZDO Data { get { return view && view.IsValid() ? view.GetZDO() : null; } }
        internal bool Recruiting { get { return Data != null && Data.GetBool(ActiveKey, false); } }
        internal long Sponsor { get { return Data == null ? 0 : Data.GetLong(SponsorKey, 0); } }
        internal string VisitorId { get { return Data == null ? "" : Data.GetString(VisitorKey, ""); } }
        internal string StatusText {
            get {
                var data = Data; if (data == null) return "Board unavailable";
                if (data.GetString(BusyKey, "") != "") return "Checking offerings…";
                if (VisitorId != "") return "A traveller is waiting nearby. Speak to them to welcome or decline.";
                if (Recruiting) {
                    var remaining = Math.Max(0, data.GetLong(ArrivalKey, 0) - RecruitmentService.Now);
                    return remaining > 0 ? "Seeking a settler • arrival in about " + (int)Math.Ceiling(remaining / 60d) + " min" : data.GetString(StatusKey, "Waiting for a safe arrival");
                }
                if (data.GetBool(PaidKey, false)) return "Recruitment paused. Your food offering is reserved; resume without paying again.";
                var cooldown = data.GetLong(CooldownKey, 0) - RecruitmentService.Now;
                return cooldown > 0 ? "Resting between invitations • " + (int)Math.Ceiling(cooldown / 60d) + " min remaining" : "Recruitment disabled. Add 3 raspberries to Food offerings, then start recruiting.";
            }
        }
        private void Awake()
        {
            view = GetComponent<ZNetView>(); Offerings = GetComponent<Container>();
            var label = GetComponentInChildren<TMP_Text>(true);
            if (label) { label.richText = false; label.text = "SEEKING\nSETTLERS"; }
        }
        internal void Request(string action, Action<string> callback)
        { QuartermasterNetwork.Request(new QuartermasterMessage { Kind = "recruit_" + action, Chest = Id }, reply => callback(reply.Error)); }
        public bool Interact(Humanoid user, bool hold, bool alt)
        { if (hold || user != Player.m_localPlayer) return false; RecruitmentUI.Open(this); return true; }
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) { return false; }
        public string GetHoverName() { return "Recruitment noticeboard"; }
        public float GetHoverOffset() { return 0f; }
        public string GetHoverText() { return GetHoverName() + "\n" + StatusText + "\n[E] Manage recruitment"; }
        internal static void RegisterPrefab()
        {
            var piece = new CustomPiece(PrefabName, "sign", new PieceConfig {
                Name = "Recruitment noticeboard", Description = "Invite a travelling Viking to settle. Requires a nearby lit fire and a food offering.",
                PieceTable = "Hammer", Category = "Furniture", CraftingStation = "piece_workbench",
                Requirements = new[] { new RequirementConfig("Wood", 10, 0, true) }
            });
            var prefab = piece.PiecePrefab;
            foreach (var sign in prefab.GetComponents<Sign>()) UnityEngine.Object.DestroyImmediate(sign);
            prefab.AddComponent<RecruitmentBoard>();
            var offerings = prefab.AddComponent<Container>();
            offerings.m_name = "Recruitment offerings • 3 raspberries"; offerings.m_width = 2; offerings.m_height = 1;
            offerings.m_privacy = Container.PrivacySetting.Public; offerings.m_checkGuardStone = true;
            offerings.m_autoDestroyEmpty = false; offerings.m_defaultItems = new DropTable();
            offerings.m_openEffects = new EffectList(); offerings.m_closeEffects = new EffectList();
            if (!PieceManager.Instance.AddPiece(piece)) throw new InvalidOperationException("Could not register recruitment noticeboard.");
        }
        internal static bool Locked(Container container)
        {
            var board = container ? container.GetComponent<RecruitmentBoard>() : null;
            return board && (RecruitmentService.LocalOfferingsLocked(board.Id) || board.Recruiting || board.VisitorId != "" || (board.Data != null && board.Data.GetString(BusyKey, "") != ""));
        }
    }
    [HarmonyPatch]
    internal static class RecruitmentOfferingsRequestGuard
    {
        private static System.Collections.Generic.IEnumerable<MethodBase> TargetMethods()
        { foreach (var name in new[] { "RPC_RequestOpen", "RPC_RequestTakeAll", "RPC_RequestStack" }) yield return AccessTools.Method(typeof(Container), name); }
        private static bool Prefix(Container __instance) { return !RecruitmentBoard.Locked(__instance); }
    }
    [HarmonyPatch]
    internal static class RecruitmentOfferingsResponseGuard
    {
        private static System.Collections.Generic.IEnumerable<MethodBase> TargetMethods()
        { foreach (var name in new[] { "RPC_OpenResponse", "RPC_TakeAllResponse", "RPC_StackResponse" }) yield return AccessTools.Method(typeof(Container), name); }
        private static bool Prefix(Container __instance, bool __1, MethodBase __originalMethod)
        {
            if (!__1 || !__instance.GetComponent<RecruitmentBoard>()) return true;
            if (RecruitmentBoard.Locked(__instance)) return false;
            // Open waits for native ownership synchronization. Bulk responses must never reclaim a board after recruitment has started.
            if (__originalMethod.Name == "RPC_OpenResponse") return true;
            var current = InventoryGui.instance ? AccessTools.Field(typeof(InventoryGui), "m_currentContainer").GetValue(InventoryGui.instance) as Container : null;
            if (current != __instance || !__instance.GetComponent<ZNetView>().IsOwner()) return false;
            WorldAccess.LoadContainer.Invoke(__instance, null); return true;
        }
    }
    [HarmonyPatch(typeof(Container), "SetInUse")]
    internal static class RecruitmentOfferingsRefreshBeforeUse
    {
        private static bool Prefix(Container __instance, bool __0)
        {
            if (!__0 || !__instance.GetComponent<RecruitmentBoard>()) return true;
            if (RecruitmentBoard.Locked(__instance)) return false;
            if (!__instance.IsInUse()) WorldAccess.LoadContainer.Invoke(__instance, null);
            return true;
        }
    }
}
