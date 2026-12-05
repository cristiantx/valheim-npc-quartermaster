using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimNpcCompanions
{
    // Runs only on the moving settler's simulation owner. The door owner checks
    // its own current state before opening, so duplicate requests never toggle it.
    public sealed class SettlerDoors : MonoBehaviour
    {
        private Quartermaster worker;
        private Humanoid body;
        private float nextCheck;
        private readonly RaycastHit[] hits = new RaycastHit[24];
        private static readonly int Mask = LayerMask.GetMask("Default", "static_solid", "piece");
        private void Awake() { worker = GetComponent<Quartermaster>(); body = GetComponent<Humanoid>(); }
        private void Update()
        {
            var direction = body.GetMoveDir(); direction.y = 0;
            if (direction.sqrMagnitude >= .01f) CheckToward(transform.position + direction.normalized * 3f);
        }
        internal void CheckToward(Vector3 target)
        {
            if (!worker || !worker.IsOwner || !body || body.GetHealth() <= 0 || Time.time < nextCheck) return;
            nextCheck = Time.time + .4f;
            if (worker.TransferPending || QuartermasterNetwork.IsEditing(worker.Id)) return;
            var direction = target - transform.position; direction.y = 0;
            if (direction.sqrMagnitude < .01f) return;
            direction.Normalize();
            var nearest = DoorAhead(transform.position, direction);
            if (!nearest) return;
            var access = nearest.GetComponent<SettlerDoorAccess>();
            if (access) access.RequestOpen(worker);
        }
        private Door DoorAhead(Vector3 from, Vector3 direction)
        {
            var count = Physics.SphereCastNonAlloc(from + Vector3.up, .3f, direction, hits, 2.2f, Mask, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return null; // A full buffer cannot prove the nearest obstruction.
            Door nearest = null; var distance = float.MaxValue;
            // Do not open doors through walls or unrelated doors to the side.
            for (int i = 0; i < count; i++) {
                if (!hits[i].collider || hits[i].distance >= distance) continue;
                distance = hits[i].distance; nearest = hits[i].collider.GetComponentInParent<Door>();
            }
            return nearest;
        }
        internal bool TryDoorWaypoint(Vector3 from, Vector3 target, out Vector3 waypoint)
        {
            waypoint = target;
            if (!worker.IsOwner || !Pathfinding.instance) return false;
            var ai = GetComponent<MonsterAI>();
            var agent = (Pathfinding.AgentType)AccessTools.Field(typeof(BaseAI), "m_pathAgentType").GetValue(ai);
            var path = new List<Vector3>();
            if (!Pathfinding.instance.GetPath(from, target, path, agent, false, false, false) || path.Count == 0) return false;
            var end = path[path.Count - 1]; var direction = target - end; direction.y = 0;
            if (direction.sqrMagnitude < .01f) return false;
            direction.Normalize();
            var door = DoorAhead(end, direction);
            var access = door ? door.GetComponent<SettlerDoorAccess>() : null;
            if (!access || !access.UsableBy(worker)) return false;
            // A partial path is accepted only as an intermediate step to an
            // accessible closed door. Inventory still requires real chest reach.
            waypoint = end + direction * .5f;
            return true;
        }
    }

    public sealed class SettlerDoorAccess : MonoBehaviour
    {
        private const string Rpc = "Crist_SettlerDoor_v1";
        internal const string OpenerKey = "npcqm_door_opener_v1";
        private const string SideKey = "npcqm_door_side_v1", OpenedKey = "npcqm_door_opened_v1";
        private static readonly System.Reflection.MethodInfo CanInteract = AccessTools.Method(typeof(Door), "CanInteract");
        private static readonly System.Reflection.MethodInfo Use = AccessTools.Method(typeof(Door), "RPC_UseDoor");
        private Door door;
        private ZNetView view;
        private Collider[] colliders;
        private float nextCheck;
        private static double Now { get { return ZNet.instance ? ZNet.instance.GetTimeSeconds() : 0; } }
        private void Awake()
        {
            door = GetComponent<Door>(); view = GetComponent<ZNetView>();
            colliders = GetComponentsInChildren<Collider>(true);
            if (view && view.IsValid()) view.Register<string, int>(Rpc, OpenRequested);
        }
        internal void RequestOpen(Quartermaster worker)
        {
            if (!view || !view.IsValid() || !worker.IsOwner || !OrdinaryDoor()) return;
            var data = view.GetZDO();
            if (data.GetInt(ZDOVars.s_state, 0) != 0) return;
            view.InvokeRPC(Rpc, new object[] { worker.Id, unchecked((int)data.DataRevision) });
        }
        private bool OrdinaryDoor()
        {
            return door && !door.m_keyItem && !door.m_canNotBeClosed && GetComponent<Piece>() &&
                view.GetZDO().GetLong(ZDOVars.s_creator, 0) != 0;
        }
        private bool Access(ZDO actor)
        {
            if (!door.m_checkGuardStone) return true;
            var player = WorldAccess.Config(actor).AccessPlayerId;
            if (player == 0) player = actor.GetLong(RecruitmentVisitor.SponsorKey, 0);
            if (player == 0) player = actor.GetLong(WorldAccess.OwnerKey, 0);
            string reason;
            return WorldAccess.WardAccess(view.GetZDO(), player, out reason);
        }
        internal bool UsableBy(Quartermaster worker)
        {
            return view && view.IsValid() && OrdinaryDoor() && view.GetZDO().GetInt(ZDOVars.s_state, 0) == 0 && Access(WorldAccess.Data(worker.Id));
        }
        private void OpenRequested(long sender, string npc, int revision)
        {
            if (!view || !view.IsValid() || !view.IsOwner() || !OrdinaryDoor()) return;
            var actor = WorldAccess.Data(npc); var data = view.GetZDO();
            if (!WorldAccess.IsNpc(actor) || actor.GetOwner() != sender || Vector3.Distance(actor.GetPosition(), transform.position) > 4f) return;
            if (!SettlerDoorRules.MayOpen(true, false, false, Access(actor), data.GetInt(ZDOVars.s_state, 0), data.DataRevision, unchecked((uint)revision))) return;
            if (!(bool)CanInteract.Invoke(door, null)) return;
            var side = Vector3.Dot(transform.forward, actor.GetPosition() - transform.position);
            Use.Invoke(door, new object[] { sender, side < 0 });
            if (data.GetInt(ZDOVars.s_state, 0) == 0) return;
            data.Set(OpenerKey, npc); data.Set(SideKey, side < 0 ? -1 : 1); data.Set(OpenedKey, (long)(Now * 1000));
        }
        internal void ManualUse()
        {
            if (view && view.IsValid() && view.IsOwner() && view.GetZDO().GetString(OpenerKey, "") != "") view.GetZDO().Set(OpenerKey, "");
        }
        private bool DoorwayClear()
        {
            foreach (var actor in Character.GetAllCharacters()) {
                if (!actor || actor.GetHealth() <= 0) continue;
                var point = actor.transform.position + Vector3.up * .8f;
                if (Vector3.Distance(actor.transform.position, transform.position) < 2.5f) return false;
                foreach (var collider in colliders) {
                    if (!collider || !collider.enabled || !collider.gameObject.activeInHierarchy || collider.isTrigger) continue;
                    var bounds = collider.bounds; bounds.Expand(1.6f);
                    if (bounds.Contains(point)) return false;
                }
            }
            return true;
        }
        private void Update()
        {
            if (!view || !view.IsValid() || !view.IsOwner() || Time.time < nextCheck) return;
            nextCheck = Time.time + .5f;
            var data = view.GetZDO(); var opener = data.GetString(OpenerKey, "");
            if (opener == "") return;
            if (data.GetInt(ZDOVars.s_state, 0) == 0) { ManualUse(); return; }
            if (!OrdinaryDoor()) { ManualUse(); return; }
            var actor = WorldAccess.Data(opener);
            var obj = WorldAccess.Object(opener);
            var position = obj ? obj.transform.position : actor != null ? actor.GetPosition() : transform.position;
            var distance = Vector3.Distance(position, transform.position);
            var side = Vector3.Dot(transform.forward, position - transform.position);
            var crossed = side * data.GetInt(SideKey, 1) < -.8f;
            var age = Now - data.GetLong(OpenedKey, 0) / 1000.0;
            if (!SettlerDoorRules.MayClose(true, DoorwayClear(), age, crossed, distance, obj && obj.GetComponent<Character>() && obj.GetComponent<Character>().GetHealth() > 0)) return;
            if (actor != null && !Access(actor)) { ManualUse(); return; }
            if (!(bool)CanInteract.Invoke(door, null)) return;
            Use.Invoke(door, new object[] { WorldAccess.Self, false });
        }
    }

    [HarmonyPatch(typeof(BaseAI), "MoveTo")]
    internal static class OpenDoorOnSettlerRoute
    {
        private static void Prefix(BaseAI __instance, Vector3 point)
        {
            var doors = __instance.GetComponent<SettlerDoors>(); if (doors) doors.CheckToward(point);
        }
    }

    [HarmonyPatch(typeof(Door), "Awake")]
    internal static class AttachSettlerDoorAccess
    {
        private static void Postfix(Door __instance)
        {
            var view = __instance.GetComponent<ZNetView>();
            if (view && view.IsValid() && !__instance.GetComponent<SettlerDoorAccess>()) __instance.gameObject.AddComponent<SettlerDoorAccess>();
        }
    }
    [HarmonyPatch(typeof(Door), "RPC_UseDoor")]
    internal static class ClearAutomaticDoorClose
    {
        private static void Postfix(Door __instance)
        { var access = __instance.GetComponent<SettlerDoorAccess>(); if (access) access.ManualUse(); }
    }
}
