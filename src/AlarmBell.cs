using System;
using System.Collections.Generic;
using System.Linq;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using Newtonsoft.Json;
using UnityEngine;

namespace ValheimNpcCompanions
{
    public sealed class AlarmBell : MonoBehaviour, Interactable, Hoverable
    {
        internal const string PrefabName = "Crist_AlarmBell", ActiveKey = "npcqm_bell_alarm";
        private ZNetView view;
        private string observed;
        private float clearSince = -1, nextCheck;
        private bool wasOwner;
        internal ZDO Data { get { return view && view.IsValid() ? view.GetZDO() : null; } }
        private void Awake() { view = GetComponent<ZNetView>(); }
        public string GetHoverName() { return "Settlement alarm bell"; }
        public float GetHoverOffset() { return 0f; }
        public string GetHoverText() { return GetHoverName() + "\n[E] " + (Data != null && Data.GetString(ActiveKey, "") != "" ? "Stand down" : "Sound alarm • defend home") + "\nRallies settlers whose home radius covers this bell"; }
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) { return false; }
        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || user != Player.m_localPlayer || Data == null) return false;
            var id = WorldAccess.Key(Data.m_uid);
            QuartermasterNetwork.Request(new QuartermasterMessage { Kind = "bellring", Chest = id }, r => {
                if (MessageHud.instance) MessageHud.instance.ShowMessage(MessageHud.MessageType.TopLeft, r.Error ?? r.Data ?? "Alarm changed.");
            }); return true;
        }
        private void Update()
        {
            var data = Data;
            var owner = data != null && view.IsOwner();
            if (owner != wasOwner) { wasOwner = owner; clearSince = -1; }
            if (!owner || Time.time < nextCheck) return;
            nextCheck = Time.time + 1f;
            var token = data.GetString(ActiveKey, "");
            if (observed != token) { observed = token; clearSince = -1; }
            if (token == "") return;
            // Only a loaded, observed base can be declared clear. Unloaded areas retain the alarm.
            var players = Character.GetAllCharacters().Where(c => c && c.IsPlayer() && !c.IsDead()).ToArray();
            if (players.Length == 0) { clearSince = -1; return; }
            var signal = AlarmService.Signals.FirstOrDefault(s => s.Token == token);
            if (signal == null || !AlarmRules.SnapshotFresh(AlarmService.ReceivedAt, Time.realtimeSinceStartup)) { clearSince = -1; return; }
            if (!ObservedArea(transform.position, 30f) || signal.Homes.Any(h => !ObservedArea(h.Position, h.Radius))) { clearSince = -1; return; }
            var enemy = Character.GetAllCharacters().Any(c => c && !c.IsDead() && !c.IsPlayer() && !c.IsTamed() && c.GetComponent<MonsterAI>() &&
                BaseAI.IsEnemy(players[0], c) && (Vector3.Distance(c.transform.position, transform.position) <= 30f || signal.Homes.Any(h => Vector3.Distance(c.transform.position, h.Position) <= h.Radius)));
            if (enemy) clearSince = -1;
            else if (clearSince < 0) clearSince = Time.time;
            else if (AlarmRules.CanStandDown(true, false, clearSince, Time.time)) {
                data.Set(ActiveKey, ""); ZDOMan.instance.ForceSendZDO(WorldAccess.Server, data.m_uid); clearSince = -1;
            }
        }
        private static bool ObservedArea(Vector3 home, float radius)
        {
            if (!ZoneSystem.instance) return false;
            // Native GetZone uses Floor((coordinate + halfSize) / size). Check precisely
            // the zone squares intersecting the work disk, including narrow corners.
            var size = ZoneSystem.c_ZoneSize; var half = size * .5f;
            var minX = Mathf.FloorToInt((home.x - radius + half) / size);
            var maxX = Mathf.FloorToInt((home.x + radius + half) / size);
            var minZ = Mathf.FloorToInt((home.z - radius + half) / size);
            var maxZ = Mathf.FloorToInt((home.z + radius + half) / size);
            for (var x = minX; x <= maxX; x++)
                for (var z = minZ; z <= maxZ; z++) {
                    var dx = Mathf.Max(0, Mathf.Abs(home.x - x * size) - half);
                    var dz = Mathf.Max(0, Mathf.Abs(home.z - z * size) - half);
                    if (dx * dx + dz * dz > radius * radius) continue;
                    var zone = new Vector2s(x, z);
                    if (!ZoneSystem.instance.IsZoneLoaded(zone) ||
                        !ZoneSystem.instance.IsZoneReadyForType(zone, ZDO.ObjectType.Default) ||
                        !ZoneSystem.instance.IsZoneReadyForType(zone, ZDO.ObjectType.Prioritized)) return false;
                }
            return true;
        }
        internal static void RegisterPrefab()
        {
            var piece = new CustomPiece(PrefabName, "sign", new PieceConfig {
                Name = "Settlement alarm bell", Description = "Rally settlers whose configured home radius covers this bell. Ring again to cancel; stands down after 10 observed clear seconds.",
                PieceTable = "Hammer", Category = "Furniture", CraftingStation = "piece_workbench",
                Requirements = new[] { new RequirementConfig("Wood", 10, 0, true), new RequirementConfig("Bronze", 2, 0, true) }
            });
            foreach (var sign in piece.PiecePrefab.GetComponents<Sign>()) UnityEngine.Object.DestroyImmediate(sign);
            AlarmBellVisual.Build(piece.PiecePrefab);
            piece.PiecePrefab.GetComponent<Piece>().m_icon = BellIcon.Load();
            piece.PiecePrefab.AddComponent<AlarmBell>();
            piece.PiecePrefab.GetComponent<ZNetView>().m_persistent = true;
            if (!PieceManager.Instance.AddPiece(piece)) throw new InvalidOperationException("Could not register settlement alarm bell.");
        }
    }
    internal sealed class AlarmPoint { public float X, Y, Z, Radius; internal Vector3 Position { get { return new Vector3(X, Y, Z); } } }
    internal sealed class BellSignal { public string Token; public float X, Y, Z; public List<AlarmPoint> Homes = new List<AlarmPoint>(); internal Vector3 Position { get { return new Vector3(X, Y, Z); } } }
    internal static class AlarmService
    {
        private sealed class RingRequest { internal long Caller; internal QuartermasterMessage Message; internal string Previous, Desired; internal float Retry, Deadline; }
        private static readonly Dictionary<string, RingRequest> Requests = new Dictionary<string, RingRequest>();
        internal static List<BellSignal> Signals = new List<BellSignal>();
        internal static float ReceivedAt = -100;
        private static float nextSnapshot;
        internal static List<ZDO> All(string prefab)
        { var result = new List<ZDO>(); if (ZDOMan.instance == null) return result; var index = 0; while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(prefab, result, ref index)) { } return result; }
        internal static void Reset() { Requests.Clear(); Signals.Clear(); ReceivedAt = -100; nextSnapshot = 0; }
        internal static bool Receive(long sender, QuartermasterMessage m)
        {
            if (m.Kind == "bellsnapshot") {
                if (sender == WorldAccess.Server) { Signals = JsonConvert.DeserializeObject<List<BellSignal>>(m.Data) ?? new List<BellSignal>(); ReceivedAt = Time.realtimeSinceStartup; }
                return true;
            }
            if (m.Kind == "bellsound") {
                if (sender == WorldAccess.Server) { var obj = WorldAccess.Object(m.Chest); if (obj) AlarmBellVisual.Ring(obj); }
                return true;
            }
            if (m.Kind == "bellapply") {
                if (sender != WorldAccess.Server) return true;
                var obj = WorldAccess.Object(m.Chest); var v = obj ? obj.GetComponent<ZNetView>() : null;
                if (!v || !v.IsValid() || !v.IsOwner() || !obj.GetComponent<AlarmBell>()) return true;
                var data = v.GetZDO(); var current = data.GetString(AlarmBell.ActiveKey, "");
                if (AlarmRules.CanApply(current, m.Token)) data.Set(AlarmBell.ActiveKey, m.Data);
                ZDOMan.instance.ForceSendZDO(WorldAccess.Server, data.m_uid); return true;
            }
            if (m.Kind != "bellring") return false;
            if (!ZNet.instance || !ZNet.instance.IsServer()) return true;
            var bell = WorldAccess.Data(m.Chest); string reason;
            if (bell == null || bell.GetPrefab() != AlarmBell.PrefabName.GetStableHashCode() || !StableReferences.Ready(m.Chest) ||
                !QuartermasterNetwork.Nearby(sender, bell, 8f) || !WorldAccess.WardAccess(bell, QuartermasterNetwork.PlayerId(sender), out reason)) {
                QuartermasterNetwork.Reply(sender, m, "Move near an accessible bell and let its identity finish syncing."); return true;
            }
            if (Requests.ContainsKey(m.Chest)) { QuartermasterNetwork.Reply(sender, m, "The bell is still responding. Try again shortly."); return true; }
            var previous = bell.GetString(AlarmBell.ActiveKey, "");
            Requests[m.Chest] = new RingRequest { Caller = sender, Message = m, Previous = previous, Desired = previous == "" ? System.Guid.NewGuid().ToString("N") : "", Deadline = Time.realtimeSinceStartup + 10f };
            return true;
        }
        internal static void Tick()
        {
            if (!ZNet.instance || !ZNetScene.instance || ZDOMan.instance == null) return;
            if (!ZNet.instance.IsServer()) return;
            foreach (var pair in Requests.ToArray()) {
                var r = pair.Value; var data = WorldAccess.Data(pair.Key);
                if (data == null || Time.realtimeSinceStartup > r.Deadline) { Requests.Remove(pair.Key); QuartermasterNetwork.Reply(r.Caller, r.Message, "Bell unavailable or ownership still syncing. Check its state before retrying."); continue; }
                if (data.GetString(AlarmBell.ActiveKey, "") == r.Desired) {
                    Requests.Remove(pair.Key); QuartermasterNetwork.Reply(r.Caller, r.Message, null, r.Desired == "" ? "Alarm cancelled. Returning to previous tasks." : "Alarm sounded! Settlers are defending their homes.");
                    Broadcast(new QuartermasterMessage { Kind = "bellsound", Chest = pair.Key }); nextSnapshot = 0; continue;
                }
                if (Time.realtimeSinceStartup < r.Retry) continue;
                r.Retry = Time.realtimeSinceStartup + 1f;
                if (data.GetOwner() == 0) { data.Set(AlarmBell.ActiveKey, r.Desired); continue; }
                QuartermasterNetwork.Send(data.GetOwner(), new QuartermasterMessage { Kind = "bellapply", Chest = pair.Key, Token = r.Previous, Data = r.Desired });
            }
            if (Time.realtimeSinceStartup < nextSnapshot) return;
            nextSnapshot = Time.realtimeSinceStartup + 2f;
            var homes = All(Plugin.PrefabName).Where(d => !d.GetBool(RecruitmentVisitor.VisitorKey, false)).Select(WorldAccess.Config).Where(c => c.HasHome).ToArray();
            var signals = All(AlarmBell.PrefabName).Where(d => d.GetString(AlarmBell.ActiveKey, "") != "").Select(d => {
                var p = d.GetPosition(); return new BellSignal { Token = d.GetString(AlarmBell.ActiveKey, ""), X = p.x, Y = p.y, Z = p.z,
                    Homes = homes.Where(h => Vector3.Distance(WorldAccess.Home(h), p) <= h.WorkRadius).Select(h => new AlarmPoint { X = h.HomeX, Y = h.HomeY, Z = h.HomeZ, Radius = h.WorkRadius }).ToList() };
            }).ToList();
            Broadcast(new QuartermasterMessage { Kind = "bellsnapshot", Data = JsonConvert.SerializeObject(signals) });
        }
        private static void Broadcast(QuartermasterMessage m)
        { QuartermasterNetwork.Send(WorldAccess.Self, m); foreach (var peer in ZNet.instance.GetPeers()) QuartermasterNetwork.Send(peer.m_uid, m); }
    }
}
