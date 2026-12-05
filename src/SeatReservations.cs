using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ValheimNpcCompanions
{
    internal static class SeatReservations
    {
        private static readonly SeatLeaseTable Claims = new SeatLeaseTable();
        internal static void Reset() { Claims.Clear(); }
        internal static void Tick()
        {
            Claims.Prune(Time.realtimeSinceStartup, npc => WorldAccess.Data(npc) != null);
        }
        internal static string Key(Chair chair)
        {
            if (!chair || chair.m_inShip || !chair.m_attachPoint) return "";
            var view = chair.GetComponentInParent<ZNetView>();
            if (!view || !view.IsValid() || !view.GetComponent<Piece>() || view.GetZDO().GetLong(ZDOVars.s_creator, 0L) == 0) return "";
            var path = new List<string>();
            for (var part = chair.transform; part != view.transform; part = part.parent) {
                if (!part) return "";
                path.Add(part.name);
            }
            path.Reverse(); return WorldAccess.Key(view.GetZDO().m_uid) + "|" + string.Join("/", path.ToArray());
        }
        internal static bool PlayerNearby(Vector3 point)
        { return Player.GetAllPlayers().Any(p => p && Vector3.Distance(p.transform.position, point) < 0.8f); }
        internal static bool Busy(string key, string exceptNpc = null)
        {
            if (Claims.IsBusy(key, exceptNpc, Time.realtimeSinceStartup)) return true;
            foreach (var worker in UnityEngine.Object.FindObjectsByType<Quartermaster>(FindObjectsSortMode.None)) {
                if (worker.Id == exceptNpc) continue;
                var data = WorldAccess.Data(worker.Id);
                if (data != null && data.GetString(WorldAccess.RestSeatKey, "") == key) return true;
            }
            return false;
        }
        internal static bool Receive(long sender, QuartermasterMessage m)
        {
            if (m.Kind != "seatclaim" && m.Kind != "seatrelease") return false;
            var npc = WorldAccess.Data(m.Npc);
            if (!WorldAccess.IsNpc(npc) || npc.GetOwner() != sender) { QuartermasterNetwork.Reply(sender, m, "Settler ownership changed."); return true; }
            if (m.Kind == "seatrelease") {
                Claims.Release(m.Npc);
                return true;
            }
            var parts = (m.Chest ?? "").Split('|');
            var seatData = parts.Length == 2 ? WorldAccess.Data(parts[0]) : null;
            var prefab = seatData != null ? ZNetScene.instance.GetPrefab(seatData.GetPrefab()) : null;
            var node = prefab ? (parts[1] == "" ? prefab.transform : prefab.transform.Find(parts[1])) : null;
            var chair = node ? node.GetComponent<Chair>() : null;
            var config = WorldAccess.Config(npc);
            if (!chair || chair.m_inShip || !chair.m_attachPoint || !prefab.GetComponent<Piece>() ||
                seatData.GetLong(ZDOVars.s_creator, 0L) == 0 || !config.HasHome ||
                Vector3.Distance(seatData.GetPosition(), WorldAccess.Home(config)) > config.WorkRadius ||
                npc.GetBool(WorldAccess.GuardKey, false) || QuartermasterNetwork.IsEditing(m.Npc)) {
                QuartermasterNetwork.Reply(sender, m, "Seat unavailable."); return true;
            }
            var position = seatData.GetPosition() + seatData.GetRotation() * prefab.transform.InverseTransformPoint(chair.m_attachPoint.position);
            var occupied = PlayerNearby(position);
            foreach (var peer in ZNet.instance.GetPeers()) {
                var player = ZDOMan.instance.GetZDO(peer.m_characterID);
                if (player != null && Vector3.Distance(player.GetPosition(), position) < 0.8f) occupied = true;
            }
            if (occupied || Busy(m.Chest, m.Npc)) { QuartermasterNetwork.Reply(sender, m, "Seat in use."); return true; }
            if (!Claims.TryClaim(m.Chest, m.Npc, Time.realtimeSinceStartup, 15f)) { QuartermasterNetwork.Reply(sender, m, "Seat in use."); return true; }
            QuartermasterNetwork.Reply(sender, m); return true;
        }
    }
    [HarmonyPatch(typeof(Chair), "IsInUse")]
    internal static class RestSeatOccupancy
    {
        private static void Postfix(Chair __instance, ref bool __result)
        { var key = SeatReservations.Key(__instance); if (key != "" && SeatReservations.Busy(key)) __result = true; }
    }
}
