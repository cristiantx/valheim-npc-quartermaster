using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace ValheimNpcCompanions
{
    internal sealed class TransferJournal
    {
        public string Id, Npc, Chest, BeforeChest, AfterChest, BeforeCargo, AfterCargo;
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public bool ReturnToSource;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string ReturnPrefab;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string ReturnIssue;
    }
    internal sealed class QuartermasterMessage
    {
        public string Kind, Request, Npc, Chest, Crop, Token, Error, Data, Config, Name, EditedRules;
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public ushort TransferOwnerRevision, EditOwnerRevision;
        public int Width, Height;
        public int Revision;
        public uint DataRevision;
        public uint ChestRevision;
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public ushort FarmWorkerOwnerRevision, FarmObjectOwnerRevision;
        public double SourceDeadline;
        public long Worker, Player, AccessPlayer;
        public bool Recovery;
        public bool OwnershipGranted;
        public TransferJournal Journal;
    }
    internal static partial class QuartermasterNetwork
    {
        private const string Rpc = "Crist_NpcQuartermaster_v2";
        private sealed class Pending { internal Action<QuartermasterMessage> Callback; internal float Expires; }
        private sealed class Editor { internal long Peer; internal string Token, Chest; internal float Expires; internal HashSet<string> NamingChests; internal Dictionary<string, ChestRule> Rules; }
        private sealed class Lease { internal long Worker, PreviousOwner; internal string Npc, Token, Request; internal float Expires; }
        private sealed class ConfigurationRequest { internal long Caller, Owner; internal string Previous; internal List<ChestRule> RuleEdits; internal QuartermasterMessage Message; internal float Expires; internal bool RulesApplied, Rename, OwnerApplied, Notified; internal uint Revision; }
        private sealed class AssignmentWrite { internal string Npc, Request, Rules; internal int Sequence; internal long Owner; internal float RetryAt; internal bool Acknowledged; internal uint Revision; }
        private static readonly Dictionary<string, AssignmentWrite> AssignmentWrites = new Dictionary<string, AssignmentWrite>();
        private sealed class ChestNameRequest { internal long Caller, Owner; internal QuartermasterMessage Message; internal float Expires; internal bool Acknowledged; }
        private sealed class GuardRequest { internal long Caller, Owner; internal QuartermasterMessage Message; internal float Expires; }
        private static readonly Dictionary<string, GuardRequest> GuardRequests = new Dictionary<string, GuardRequest>();
        private static readonly Dictionary<string, ChestNameRequest> ChestNameRequests = new Dictionary<string, ChestNameRequest>();
        private static readonly Dictionary<string, Pending> PendingRequests = new Dictionary<string, Pending>();
        private static readonly Dictionary<string, Editor> Editors = new Dictionary<string, Editor>();
        private static readonly Dictionary<string, Lease> Leases = new Dictionary<string, Lease>();
        private sealed class NativeTransfer { internal long Sender; internal QuartermasterMessage Message; internal float Expires, Retry; }
        private static readonly Dictionary<string, NativeTransfer> NativeTransfers = new Dictionary<string, NativeTransfer>();
        private static readonly Dictionary<string, ConfigurationRequest> ConfigurationRequests = new Dictionary<string, ConfigurationRequest>();
        private static readonly Dictionary<string, long> RemovalOwners = new Dictionary<string, long>();
        private static ZRoutedRpc registered;
        internal static int Generation { get; private set; }
        private static float nextChestCleanup;

        internal static void Tick()
        {
            if (ZRoutedRpc.instance != null && registered != ZRoutedRpc.instance)
            {
                Reset(); registered = ZRoutedRpc.instance;
                registered.Register<string>(Rpc, Receive);
            }
            foreach (var pair in PendingRequests.ToArray())
                if (Time.realtimeSinceStartup > pair.Value.Expires)
                { PendingRequests.Remove(pair.Key); pair.Value.Callback(new QuartermasterMessage { Error = "Request timed out. Try again." }); }
            TickNameObservations();
            foreach (var pair in ChestNameRequests.ToArray()) CompleteChestName(pair.Key, pair.Value);
            StableReferences.Tick(); SeatReservations.Tick(); TickSources(); TickFun();
            TickRulePreservation(); TickEditPreparations(); TickTransferRepairs();
            if (ZNet.instance && ZNet.instance.IsServer() && FarmHandoffs.Count > 0) TickFarmHandoffs();
            foreach (var pair in NativeTransfers.ToArray()) {
                if (Time.realtimeSinceStartup > pair.Value.Expires) {
                    NativeTransfers.Remove(pair.Key);
                    var recipient = pair.Value.Sender; Lease waitingLease;
                    if (pair.Value.Message.Kind == "prepared" && Leases.TryGetValue(pair.Value.Message.Chest, out waitingLease)) recipient = waitingLease.Worker;
                    Reply(recipient, pair.Value.Message, "Inventory replication is delayed; recovery will retry safely.");
                }
                else if (Time.realtimeSinceStartup >= pair.Value.Retry) { pair.Value.Retry = Time.realtimeSinceStartup + .2f; Receive(pair.Value.Sender, JsonConvert.SerializeObject(pair.Value.Message)); }
            }
            foreach (var pair in ConfigurationRequests.ToArray())
                if (!pair.Value.RulesApplied) StageConfigurationRules(pair.Key, pair.Value);
                else if (pair.Value.OwnerApplied) CompleteConfiguration(pair.Key, pair.Value);
            foreach (var pair in Editors.ToArray())
                if (MultiplayerRules.ExpireEditor(ZNet.instance && ZNet.instance.IsServer(), Connected(pair.Value.Peer), Time.realtimeSinceStartup > pair.Value.Expires))
                { Editors.Remove(pair.Key); if (ZNet.instance && ZNet.instance.IsServer()) BroadcastEditor(pair.Key, ""); }
            foreach (var pair in ConfigurationRequests.ToArray())
                if (Time.realtimeSinceStartup > pair.Value.Expires)
                { RetryConfiguration(pair.Key, pair.Value); }
            foreach (var pair in ChestNameRequests.ToArray())
                if (Time.realtimeSinceStartup > pair.Value.Expires)
                { ChestNameRequests.Remove(pair.Key); Reply(pair.Value.Caller, pair.Value.Message, "Chest owner did not confirm the name. Check the chest and try again."); }
            foreach (var pair in GuardRequests.ToArray())
                if (Time.realtimeSinceStartup > pair.Value.Expires) {
                    GuardRequests.Remove(pair.Key); Reply(pair.Value.Caller, pair.Value.Message, "Guard order was not confirmed. Check settler status before repeating.");
                }
            foreach (var pair in Leases.ToArray())
                if (Time.realtimeSinceStartup > pair.Value.Expires)
                {
                    var npc = WorldAccess.Data(pair.Value.Npc);
                    if (npc == null || string.IsNullOrEmpty(npc.GetString(WorldAccess.JournalKey, ""))) ClearLease(pair.Key, pair.Value.Token);
                    else Leases.Remove(pair.Key); // Persistent transaction lock remains until recovery.
                }
            if (ZNet.instance && ZNet.instance.IsServer() && ZNetScene.instance && ZDOMan.instance != null && Time.realtimeSinceStartup >= nextChestCleanup)
            { nextChestCleanup = Time.realtimeSinceStartup + 5f; CleanupMissingChests(); ReconcileAssignments(); ReconcileReservations(); }
            if (ZNet.instance && ZNet.instance.IsServer())
                foreach (var pair in AssignmentWrites.ToArray()) if (Time.realtimeSinceStartup >= pair.Value.RetryAt) SendAssignment(pair.Key, pair.Value);
        }
        private static void CleanupMissingChests()
        {
            var npcs = new List<ZDO>(); var index = 0;
            while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(Plugin.PrefabName, npcs, ref index)) { }
            foreach (var npc in npcs) {
                var id = WorldAccess.Key(npc.m_uid);
                // Wait for configuration commits and inventory recovery before changing rules.
                if (Editors.ContainsKey(id) || FunBusy(id) || npc.GetString(SettlerFun.StateKey, "") != "" || GuardRequests.Values.Any(r => r.Message.Npc == id) || Leases.Values.Any(l => l.Npc == id) ||
                    ConfigurationRequests.Values.Any(r => r.Message.Npc == id) ||
                    !string.IsNullOrEmpty(npc.GetString(WorldAccess.JournalKey, ""))) continue;
                var config = WorldAccess.Config(npc);
                var missing = new HashSet<string>(config.Chests.Where(c => StableReferences.CanPrune(c.Id)).Select(c => c.Id), StringComparer.Ordinal);
                if (missing.Count == 0) continue;
                var owner = npc.GetOwner();
                if (owner == 0 || (owner == WorldAccess.Self && !WorldAccess.Object(id))) {
                    if (ChestAssignments.RemoveMissing(config, missing)) {
                        npc.Set(WorldAccess.ConfigKey, WorldAccess.SerializeConfig(config));
                        npc.Set(WorldAccess.ProblemKey, "");
                        ZDOMan.instance.ForceSendZDO(npc.m_uid);
                    }
                } else Send(owner, new QuartermasterMessage { Kind = "prunechests", Npc = id, Revision = config.Revision, Data = JsonConvert.SerializeObject(missing) });
            }
        }
        internal static void Reset()
        {
            Generation++;
            NpcSpeech.Reset();
            RecruitmentService.Reset();
            PendingRequests.Clear(); Editors.Clear(); Leases.Clear(); ConfigurationRequests.Clear(); RemovalOwners.Clear(); registered = null;
            ChestNameRequests.Clear(); NameObservations.Clear(); SourceChanges.Clear(); FunRequests.Clear();
            GuardRequests.Clear();
            RulePreservationRequests.Clear(); EditPreparations.Clear();
            FarmHandoffs.Clear(); TransferRepairs.Clear();
            NativeTransfers.Clear(); AssignmentWrites.Clear(); StableReferences.Reset(); AlarmService.Reset(); WorldAccess.InvalidateAssignments(); WorldAccess.InvalidateDiscovery();
            nextChestCleanup = 0;
            SeatReservations.Reset();
        }
        internal static void Request(QuartermasterMessage message, Action<QuartermasterMessage> callback)
        {
            if (message.Kind == "chestname") {
                var originalCallback = callback; var expectedName = message.Name;
                callback = reply => ObserveChestName(expectedName, reply, originalCallback);
            }
            message.Request = System.Guid.NewGuid().ToString("N");
            PendingRequests[message.Request] = new Pending { Callback = callback, Expires = Time.realtimeSinceStartup + (message.Kind == "config" ? 30f : 12f) };
            Send(WorldAccess.Server, message);
        }
        internal static void AcceptLease(QuartermasterMessage m)
        {
            if (!ZNet.instance.IsServer()) Leases[m.Chest] = new Lease { Worker = WorldAccess.Self, Npc = m.Npc, Token = m.Token, Expires = Time.realtimeSinceStartup + 15f };
        }
        internal static void Send(long peer, QuartermasterMessage message)
        {
            if (peer == 0 || ZRoutedRpc.instance == null) return;
            if (peer == WorldAccess.Self) Receive(peer, JsonConvert.SerializeObject(message));
            else ZRoutedRpc.instance.InvokeRoutedRPC(peer, Rpc, JsonConvert.SerializeObject(message));
        }
        internal static void Remove(Quartermaster npc, Action<QuartermasterMessage> callback)
        {
            var request = System.Guid.NewGuid().ToString("N");
            var data = WorldAccess.Data(npc.Id);
            if (data == null) { callback(new QuartermasterMessage { Error = "Settler unavailable." }); return; }
            PendingRequests[request] = new Pending { Callback = callback, Expires = Time.realtimeSinceStartup + 12f };
            RemovalOwners[request] = data.GetOwner();
            Send(data.GetOwner(), new QuartermasterMessage { Kind = "removeowned", Request = request, Npc = npc.Id });
        }
        internal static void Reply(long peer, QuartermasterMessage request, string error = null, string data = null)
        { Send(peer, new QuartermasterMessage { Kind = "reply", Request = request.Request, Token = request.Token, Npc = request.Npc, Chest = request.Chest, Error = error, Data = data, Config = request.Config, Width = request.Width, Height = request.Height, SourceDeadline = request.SourceDeadline }); }
        private static bool Connected(long peer)
        { return peer == WorldAccess.Self || (ZNet.instance && ZNet.instance.GetPeer(peer) != null); }
        internal static long PlayerId(long peer)
        {
            if (peer == WorldAccess.Self) return Player.m_localPlayer ? Player.m_localPlayer.GetPlayerID() : 0;
            // Match Player.GetPlayerID: the legacy peer PlayerID RPC can remain unset.
            var player = PlayerData(peer);
            return CharacterPlayerId(player);
        }
        internal static long CharacterPlayerId(ZDO player)
        { return player == null ? 0 : player.GetLong(ZDOVars.s_playerID, 0L); }
        internal static bool Nearby(long peer, ZDO npc, float range = 8f)
        {
            Vector3 position;
            if (peer == WorldAccess.Self)
            { if (!Player.m_localPlayer) return false; position = Player.m_localPlayer.transform.position; }
            else
            { var p = ZNet.instance.GetPeer(peer); var data = p == null ? null : ZDOMan.instance.GetZDO(p.m_characterID); if (data == null) return false; position = data.GetPosition(); }
            return Vector3.Distance(position, npc.GetPosition()) <= range;
        }
        internal static ZDO PlayerData(long peer)
        {
            if (peer == WorldAccess.Self) {
                var view = Player.m_localPlayer ? Player.m_localPlayer.GetComponent<ZNetView>() : null;
                return view && view.IsValid() ? view.GetZDO() : null;
            }
            var remote = ZNet.instance ? ZNet.instance.GetPeer(peer) : null;
            return remote == null ? null : ZDOMan.instance.GetZDO(remote.m_characterID);
        }
        internal static bool IsReserved(string chest)
        {
            Lease lease;
            if (Leases.TryGetValue(chest, out lease) && Time.realtimeSinceStartup < lease.Expires) return true;
            var data = WorldAccess.Data(chest);
            if (data == null) return false;
            // Unloading the NPC or losing a volatile lease on reconnect does not unlock
            // a durable reservation. Only the host's confirmed completion/cleanup does.
            return TransferProtocolRules.TryReadReservation(data.GetString(WorldAccess.LeaseKey, ""), out _, out _);
        }
        internal static bool IsEditing(string npc) { return Editors.ContainsKey(npc); }
        internal static bool IsEquipmentEditor(string npc, long peer)
        {
            Editor editor;
            return Editors.TryGetValue(npc, out editor) && editor.Peer == peer && string.IsNullOrEmpty(editor.Chest) && editor.Expires > Time.realtimeSinceStartup;
        }
        internal static string InventoryEditorToken(string npc)
        { Editor editor; return Editors.TryGetValue(npc, out editor) && string.IsNullOrEmpty(editor.Chest) ? editor.Token : ""; }
        private static bool EditorNearby(long peer, ZDO npc, string chestId)
        {
            if (string.IsNullOrEmpty(chestId)) return Nearby(peer, npc);
            var chest = WorldAccess.Data(chestId); var config = WorldAccess.Config(npc); string reason;
            return chest != null && Nearby(peer, chest) && config.HasHome &&
                Vector3.Distance(chest.GetPosition(), WorldAccess.Home(config)) <= config.WorkRadius &&
                WorldAccess.EligibleData(chest, PlayerId(peer), out reason);
        }
        private static void BroadcastEditor(string npc, string token)
        {
            Editor editor; Editors.TryGetValue(npc, out editor);
            foreach (var peer in ZNet.instance.GetPeers())
                Send(peer.m_uid, new QuartermasterMessage { Kind = "editstate", Npc = npc, Token = token, Worker = editor == null ? 0 : editor.Peer, Chest = editor == null ? null : editor.Chest });
        }
        private static string EditorAccessError(long peer, ZDO npc, string chestId)
        {
            if (PlayerId(peer) == 0) return "Your player identity has not synced with the host. Try again shortly.";
            if (string.IsNullOrEmpty(chestId)) return Nearby(peer, npc) ? null : "Move within 8 metres of the settler.";
            var chest = WorldAccess.Data(chestId);
            if (chest == null) return "This chest has not synced with the host. Reopen it shortly.";
            if (!Nearby(peer, chest)) return "Move within 8 metres of the chest.";
            var config = WorldAccess.Config(npc);
            if (!config.HasHome) return "Set and save the settler's home first.";
            if (Vector3.Distance(chest.GetPosition(), WorldAccess.Home(config)) > config.WorkRadius) return "Chest is outside the settler's configured home radius.";
            string reason;
            return WorldAccess.EligibleData(chest, PlayerId(peer), out reason) ? null : reason;
        }
        private static void ClearLease(string chest, string token)
        {
            Lease lease;
            if (Leases.TryGetValue(chest, out lease) && !TransferProtocolRules.MayUnlock(lease.Token, token)) return;
            Leases.Remove(chest);
            var data = WorldAccess.Data(chest);
            if (data == null) return;
            var current = data.GetString(WorldAccess.LeaseKey, "");
            var owner = data.GetOwner();
            if ((data.IsOwner() || (ZNet.instance.IsServer() && owner == 0)) &&
                TransferProtocolRules.TryReadReservation(current, out _, out var currentToken) && currentToken == token) {
                data.Set(WorldAccess.LeaseKey, ""); ZDOMan.instance.ForceSendZDO(data.m_uid);
            }
            Send(owner == 0 ? WorldAccess.Self : owner, new QuartermasterMessage { Kind = "unlock", Chest = chest, Token = token });
        }
        private static string NativeKey(QuartermasterMessage m) { return m.Kind + "|" + m.Request; }
        private static void WaitNative(long sender, QuartermasterMessage m)
        {
            var key = NativeKey(m);
            if (!NativeTransfers.ContainsKey(key)) NativeTransfers[key] = new NativeTransfer { Sender = sender, Message = m, Expires = Time.realtimeSinceStartup + 10f, Retry = Time.realtimeSinceStartup + .2f };
        }
        private static void NativeDone(QuartermasterMessage m) { NativeTransfers.Remove(NativeKey(m)); }
        private static bool ValidText(string text, int max)
        { return text != null && text.Length <= max && text.IndexOfAny(new[] { '<', '>', '\r', '\n' }) < 0; }
        private static bool SeedSupplyPending(string chest)
        {
            return WorldAccess.IsSeedSupply(chest) || ConfigurationRequests.Values.Any(r =>
                JsonConvert.DeserializeObject<QuartermasterConfig>(r.Message.Config).SeedChest == chest);
        }
        private static string ValidateConfig(QuartermasterConfig next, QuartermasterConfig previous, long player, ZDO npc, string npcKey, string scopedChest = null)
        {
            if (next == null || (next.SchemaVersion != 1 && next.SchemaVersion != 2) || next.Chests == null)
                return "Invalid settler configuration.";
            if (next.Chests.Count > ChestAssignments.MaximumAssignedChests)
                return "A settler can have up to " + ChestAssignments.MaximumAssignedChests + " assigned chests.";
            WorldAccess.RefreshAssignments(true);
            if (!Enum.IsDefined(typeof(SettlerRole), next.Role) || !ValidText(next.SeedChest, 80)) return "Invalid farming role or seed chest.";
            if (next.SeedChest != "" && next.SeedChest != previous.SeedChest) {
                var seedData = WorldAccess.Data(next.SeedChest);
                string reason;
                if (!StableReferences.Ready(next.SeedChest) || !Quartermaster.FarmSupply(next, next.SeedChest) ||
                    SourceChanges.ContainsKey(next.SeedChest) || SourceConfigSaving(next.SeedChest) || IsReserved(next.SeedChest))
                    return "Choose an unassigned chest inside home radius for seed supply.";
                if (!WorldAccess.EligibleData(seedData, player, out reason)) return reason;
            }
            if (next.Revision != previous.Revision) return "Settings changed. Reopen the panel.";
            if (float.IsNaN(next.WorkRadius) || float.IsInfinity(next.WorkRadius) || next.WorkRadius < 10f || next.WorkRadius > 200f)
                return "Home radius must be between 10 and 200 metres.";
            if (float.IsNaN(next.HomeX) || float.IsNaN(next.HomeY) || float.IsNaN(next.HomeZ) ||
                float.IsInfinity(next.HomeX) || float.IsInfinity(next.HomeY) || float.IsInfinity(next.HomeZ)) return "Invalid home position.";
            if (next.HasHome && Vector3.Distance(WorldAccess.Home(next), npc.GetPosition()) > 8f &&
                (!previous.HasHome || Vector3.Distance(WorldAccess.Home(next), WorldAccess.Home(previous)) > 0.1f)) return "Set home at the settler's current location.";
            if (next.Enabled && !next.HasHome) return "Set a home position first.";
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var rule in next.Chests)
            {
                if (rule == null || !ids.Add(rule.Id) || !ValidText(rule.Label, 32) || rule.Categories == null || rule.Items == null ||
                    rule.Items.Count > 512 || rule.Categories.Any(c => !Enum.IsDefined(typeof(ItemCategory), c)) ||
                    rule.Items.Any(i => !ValidText(i, 128) || i.Length == 0)) return "Invalid chest rules.";
                if (rule.Id == next.SeedChest || SeedSupplyPending(rule.Id)) return "This chest is reserved for planting items. Unlink the seed supply first.";
                if (scopedChest != null && rule.Id != scopedChest) continue;
                var data = WorldAccess.Data(rule.Id);
                if (SourceChanges.ContainsKey(rule.Id) || WorldAccess.SharedSource(rule.Id)) return "This is a shared source. Choose a specific settler in its chest menu and Save to make it private.";
                var chest = WorldAccess.Chest(rule.Id);
                // Existing unavailable assignments can be retained for later recovery, never newly added.
                if (data == null)
                { if (!previous.Chests.Any(c => c.Id == rule.Id)) return "New chest must be loaded and nearby."; continue; }
                if (Vector3.Distance(data.GetPosition(), WorldAccess.Home(next)) > next.WorkRadius) return "Assigned chests must be within " + next.WorkRadius.ToString("0") + " metres of home. Increase the radius or unassign distant chests.";
                string reason;
                if (!WorldAccess.EligibleData(data, player, out reason)) return reason;
                if (WorldAccess.AssignmentOwners(rule.Id).Any(assigned => assigned != npcKey)) return "A chest already belongs to another sorter.";
                if (ConfigurationRequests.Values.Any(r => r.Message.Npc != npcKey && JsonConvert.DeserializeObject<QuartermasterConfig>(r.Message.Config).Chests.Any(c => c.Id == rule.Id)))
                    return "Another settler is still saving this chest assignment. Try again shortly.";
                rule.Items = rule.Items.Distinct(StringComparer.Ordinal).ToList();
                rule.Categories = rule.Categories.Distinct().ToList();
            }
            return null;
        }
        private static void Receive(long sender, string json)
        {
            try
            {
                if (string.IsNullOrEmpty(json) || json.Length > 2000000) return;
                var m = JsonConvert.DeserializeObject<QuartermasterMessage>(json);
                if (m == null) return;
                if (SettlerMap.Receive(sender, m)) return;
                if (SettlementStatus.Receive(sender, m)) return;
                if (StableReferences.Receive(sender, m)) return;
                if (AlarmService.Receive(sender, m)) return;
                if (RecruitmentService.Receive(sender, m)) return;
                if (ReceiveSources(sender, m)) return;
                if (ReceiveFun(sender, m)) return;
                if (ReceiveRulePreservation(sender, m)) return;
                if (ReceiveEditPreparation(sender, m)) return;
                if (ReceiveFarmOwnership(sender, m)) return;
                if (m.Kind == "reply")
                {
                    if (sender != WorldAccess.Server) return;
                    Pending pending;
                    if (m.Request != null && PendingRequests.TryGetValue(m.Request, out pending))
                    { PendingRequests.Remove(m.Request); pending.Callback(m); }
                    return;
                }
                if (m.Kind == "prepare") { if (sender == WorldAccess.Server) PrepareChest(m); return; }
                if (m.Kind == "applyguard") {
                    if (sender != WorldAccess.Server) return;
                    var obj = WorldAccess.Object(m.Npc); var worker = obj ? obj.GetComponent<Quartermaster>() : null;
                    m.Error = worker && worker.IsOwner ? worker.ApplyGuardOrder(m) : "Settler ownership changed. Repeat the order.";
                    if (m.Error == null) m.Config = WorldAccess.SerializeConfig(worker.GetConfig());
                    m.Kind = "guardapplied"; Send(WorldAccess.Server, m); return;
                }
                if (m.Kind == "prunechests")
                {
                    if (sender != WorldAccess.Server) return;
                    var obj = WorldAccess.Object(m.Npc); var worker = obj ? obj.GetComponent<Quartermaster>() : null;
                    if (worker && worker.IsOwner) worker.RemoveMissingChests(m.Revision, JsonConvert.DeserializeObject<HashSet<string>>(m.Data));
                    return;
                }
                if (m.Kind == "applychestname")
                {
                    if (sender != WorldAccess.Server) return;
                    var chest = WorldAccess.Chest(m.Chest); var v = WorldAccess.View(chest); string reason;
                    if (!v || !v.IsValid() || !v.IsOwner()) m.Error = "Chest ownership changed. Try naming it again.";
                    else if (!ValidText(m.Name, 32) || !WorldAccess.Eligible(chest, m.Player, out reason)) m.Error = "Chest is no longer accessible.";
                    else if (ZNet.instance.GetTimeSeconds() > m.SourceDeadline) m.Error = "Rename expired. Your draft is retained; try again.";
                    else if (!ChestNameRules.MayApply(m.Data, v.GetZDO().GetString(WorldAccess.ChestNameKey, ""), m.Request, v.GetZDO().GetString(ChestNameOperation, ""), m.Name, m.Revision, v.GetZDO().GetInt(ChestNameRevision, 0))) m.Error = "Chest name changed while saving. Reopen to check its current name.";
                    else {
                        if (v.GetZDO().GetString(ChestNameOperation, "") != m.Request) v.GetZDO().Set(ChestNameRevision, unchecked(m.Revision + 1));
                        v.GetZDO().Set(WorldAccess.ChestNameKey, m.Name); v.GetZDO().Set(ChestNameOperation, m.Request);
                        m.DataRevision = v.GetZDO().DataRevision;
                        ZDOMan.instance.ForceSendZDO(WorldAccess.Server, v.GetZDO().m_uid);
                        if (m.Worker != WorldAccess.Self && m.Worker != WorldAccess.Server) ZDOMan.instance.ForceSendZDO(m.Worker, v.GetZDO().m_uid);
                    }
                    m.Kind = "chestnamed"; Send(WorldAccess.Server, m); return;
                }
                if (m.Kind == "removeowned")
                {
                    if (sender != WorldAccess.Server) return;
                    var obj = WorldAccess.Object(m.Npc); var q = obj ? obj.GetComponent<Quartermaster>() : null;
                    if (!q || !q.IsOwner) m.Error = "Settler ownership changed. Try removal again.";
                    else if (q.TransferPending) m.Error = "Wait for the inventory transfer to finish.";
                    else if (!q.GetComponent<ChestRuleMigration>().Ready()) m.Error = "Chest rules are being preserved. Try removal again shortly.";
                    else { q.DropCargo(); ZNetScene.instance.Destroy(obj); }
                    m.Kind = "removed"; Send(WorldAccess.Server, m); return;
                }
                if (m.Kind == "editstate")
                {
                    if (sender != WorldAccess.Server) return;
                    if (string.IsNullOrEmpty(m.Token)) Editors.Remove(m.Npc);
                    else Editors[m.Npc] = new Editor { Peer = m.Worker, Token = m.Token, Chest = m.Chest, Expires = Time.realtimeSinceStartup + 20f };
                    return;
                }
                if (m.Kind == "applyconfig")
                {
                    if (sender != WorldAccess.Server) return;
                    var obj = WorldAccess.Object(m.Npc); var q = obj ? obj.GetComponent<Quartermaster>() : null;
                    if (q && q.IsOwner)
                    {
                        var incoming = JsonConvert.DeserializeObject<QuartermasterConfig>(m.Config);
                        var current = WorldAccess.StoredConfig(WorldAccess.Data(m.Npc));
                        if (incoming == null || incoming.Revision < current.Revision ||
                            incoming.Revision == current.Revision && WorldAccess.SerializeConfig(current) != m.Config)
                            m.Error = "A newer configuration is already installed. Reopen the panel.";
                        else q.ApplyConfiguration(m.Config, m.Name, m.Chest == null, m.Player);
                        if (m.Error == null) {
                            var applied = WorldAccess.Data(m.Npc); m.DataRevision = applied.DataRevision;
                            m.Data = applied.GetString(ZDOVars.s_tamedNameAuthor, "");
                        }
                        m.Kind = "configapplied"; Send(WorldAccess.Server, m);
                    }
                    return;
                }
                if (m.Kind == "assignment")
                {
                    if (sender != WorldAccess.Server) return;
                    var data = WorldAccess.Data(m.Chest);
                    if (data != null && data.IsOwner()) {
                        if (ChestRulePersistence.MayApply(m.Revision, data.GetInt(WorldAccess.AssignmentSequenceKey, 0), m.Request, data.GetString(WorldAccess.AssignmentOperationKey, ""))) {
                            data.Set(WorldAccess.AssignmentKey, m.Npc ?? "");
                            if (m.Config != null) data.Set(WorldAccess.ChestRulesKey, m.Config);
                            data.Set(WorldAccess.AssignmentSequenceKey, m.Revision);
                            data.Set(WorldAccess.AssignmentOperationKey, m.Request);
                        }
                        m.DataRevision = data.DataRevision;
                        ZDOMan.instance.ForceSendZDO(WorldAccess.Server, data.m_uid);
                        m.Kind = "assignmentapplied"; Send(WorldAccess.Server, m);
                    }
                    return;
                }
                if (m.Kind == "assignmentapplied") {
                    if (!ZNet.instance.IsServer()) return;
                    AssignmentWrite write; var data = WorldAccess.Data(m.Chest);
                    if (data != null && AssignmentWrites.TryGetValue(m.Chest, out write) &&
                        MultiplayerRules.AcceptMarker(write.Request, m.Request, write.Npc, m.Npc, write.Owner, sender, data.GetOwner())) {
                        write.Acknowledged = true; write.Revision = m.DataRevision;
                    }
                    return;
                }
                if (m.Kind == "unlock")
                {
                    if (sender != WorldAccess.Server) return;
                    Lease currentLease;
                    if (Leases.TryGetValue(m.Chest, out currentLease) && !TransferProtocolRules.MayUnlock(currentLease.Token, m.Token)) return;
                    Leases.Remove(m.Chest);
                    var data = WorldAccess.Data(m.Chest);
                    if (data != null && data.IsOwner() && data.GetString(WorldAccess.LeaseKey, "").EndsWith("|" + m.Token, StringComparison.Ordinal)) {
                        data.Set(WorldAccess.LeaseKey, "");
                        ZDOMan.instance.ForceSendZDO(WorldAccess.Server, data.m_uid);
                    }
                    return;
                }
                if (m.Kind == "notice")
                {
                    var data = WorldAccess.Data(m.Npc);
                    if (data == null || data.GetOwner() != sender || !Player.m_localPlayer) return;
                    if (Vector3.Distance(Player.m_localPlayer.transform.position, WorldAccess.Home(WorldAccess.Config(data))) <= WorldAccess.Config(data).WorkRadius)
                        MessageHud.instance.ShowMessage(MessageHud.MessageType.TopLeft, m.Data);
                    return;
                }
                if (!ZNet.instance || !ZNet.instance.IsServer()) return;
                if (SeatReservations.Receive(sender, m)) return;
                if (m.Kind == "chestname")
                {
                    var data = WorldAccess.Data(m.Chest); string reason;
                    if (!ValidText(m.Name, 32)) { Reply(sender, m, "Use a plain-text chest name of at most 32 characters."); return; }
                    var namingNpc = WorldAccess.Data(m.Npc);
                    Editor namingEditor;
                    var originallyAssigned = m.Npc != null && Editors.TryGetValue(m.Npc, out namingEditor) &&
                        namingEditor.Peer == sender && namingEditor.Expires > Time.realtimeSinceStartup &&
                        namingEditor.NamingChests != null && namingEditor.NamingChests.Contains(m.Chest);
                    var fromHelper = WorldAccess.IsNpc(namingNpc) && Nearby(sender, namingNpc) &&
                        (WorldAccess.Config(namingNpc).Chests.Any(c => c.Id == m.Chest) || originallyAssigned);
                    if (data == null || (!Nearby(sender, data) && !fromHelper)) { Reply(sender, m, "Move closer to the chest or its assigned helper."); return; }
                    var player = PlayerId(sender);
                    if (!WorldAccess.EligibleData(data, player, out reason)) { Reply(sender, m, reason); return; }
                    if (data.GetOwner() == 0) { Reply(sender, m, "Chest owner unavailable. Open the chest and try again."); return; }
                    if (ChestNameRequests.Values.Any(p => p.Message.Chest == m.Chest)) { Reply(sender, m, "Another chest rename is being saved. Try again shortly."); return; }
                    ChestNameRequests[m.Request] = new ChestNameRequest { Caller = sender, Owner = data.GetOwner(), Message = m, Expires = Time.realtimeSinceStartup + 10f };
                    Send(data.GetOwner(), new QuartermasterMessage { Kind = "applychestname", Request = m.Request, Chest = m.Chest, Name = m.Name, Player = player,
                        Worker = sender, Data = data.GetString(WorldAccess.ChestNameKey, ""), Revision = data.GetInt(ChestNameRevision, 0), SourceDeadline = ZNet.instance.GetTimeSeconds() + 8 });
                    return;
                }
                if (m.Kind == "chestnamed")
                {
                    ChestNameRequest request;
                    if (!ChestNameRequests.TryGetValue(m.Request, out request) || request.Owner != sender || request.Message.Chest != m.Chest) return;
                    if (m.Error != null) { ChestNameRequests.Remove(m.Request); Reply(request.Caller, request.Message, m.Error); return; }
                    request.Acknowledged = true; request.Message.DataRevision = m.DataRevision;
                    CompleteChestName(m.Request, request); return;
                }
                if (m.Kind == "removed")
                {
                    long expected;
                    if (!RemovalOwners.TryGetValue(m.Request, out expected) || expected != sender) return;
                    RemovalOwners.Remove(m.Request); Reply(WorldAccess.Self, m, m.Error); return;
                }
                var npc = WorldAccess.Data(m.Npc);
                if (!WorldAccess.IsNpc(npc)) { Reply(sender, m, "Settler unavailable."); return; }
                if ((m.Kind == "lease" || m.Kind == "edit" || m.Kind == "config" || m.Kind == "guardorder") && TransferRepairs.ContainsKey(m.Npc))
                { Reply(sender, m, "Transfer recovery is in progress."); return; }
                if ((m.Kind == "edit" || m.Kind == "config" || m.Kind == "lease" || m.Kind == "guardorder") && FarmHandoffPending(m.Npc, npc))
                { Reply(sender, m, "The settler is handing control to the host. Try again shortly."); return; }
                if ((m.Kind == "edit" || m.Kind == "config" || m.Kind == "lease" || m.Kind == "guardorder") && FunBusy(m.Npc))
                { Reply(sender, m, "Settler is finishing a command. Try again shortly."); return; }
                if (npc.GetBool(RecruitmentVisitor.VisitorKey, false) && (m.Kind == "edit" || m.Kind == "guardorder" || m.Kind == "config" || m.Kind == "lease"))
                { Reply(sender, m, "Welcome this traveller before assigning work or equipment."); return; }
                if (m.Kind == "guardapplied") {
                    GuardRequest request;
                    if (!GuardRequests.TryGetValue(m.Request, out request) || request.Owner != sender || request.Message.Npc != m.Npc) return;
                    GuardRequests.Remove(m.Request);
                    if (npc.GetOwner() != sender && m.Error == null) m.Error = "Settler ownership changed. Check status before repeating.";
                    if (m.Error == null) {
                        npc.Set(WorldAccess.ConfigKey, m.Config); npc.Set(WorldAccess.OwnerKey, m.Player);
                        npc.Set(WorldAccess.GuardKey, m.Data == "defend"); npc.Set(WorldAccess.GuardWeaponKey, m.Name ?? "Club"); npc.Set(WorldAccess.GuardQualityKey, m.Height);
                        ZDOMan.instance.ForceSendZDO(npc.m_uid);
                    }
                    Reply(request.Caller, request.Message, m.Error); return;
                }
                if (m.Kind == "guardorder") {
                    if (!StableReferences.Ready(m.Npc)) { Reply(sender, m, "Settler identity is syncing. Try again shortly."); return; }
                    if (ConfigurationRequests.Values.Any(r => r.Message.Npc == m.Npc)) { Reply(sender, m, "Settler settings are being saved. Try again shortly."); return; }
                    if (m.Data != "defend" && m.Data != "continue") { Reply(sender, m, "Unknown guard order."); return; }
                    if (!NpcCommandRules.CanOrder(PlayerId(sender), Nearby(sender, npc, 30f))) { Reply(sender, m, "A nearby player must issue the order (within 30 metres)."); return; }
                    var config = WorldAccess.Config(npc);
                    var owner = npc.GetLong(WorldAccess.OwnerKey, 0L);
                    if (owner == 0) owner = config.AccessPlayerId != 0 ? config.AccessPlayerId : PlayerId(WorldAccess.Self);
                    if (owner == 0) owner = PlayerId(sender); // Preserve recruitment attribution; it grants no command privilege.
                    if (!config.HasHome) { Reply(sender, m, "Set a home position first."); return; }
                    if (Editors.ContainsKey(m.Npc) || GuardRequests.Values.Any(r => r.Message.Npc == m.Npc) || ConfigurationRequests.Values.Any(r => r.Message.Npc == m.Npc) ||
                        Leases.Values.Any(l => l.Npc == m.Npc) || !string.IsNullOrEmpty(npc.GetString(WorldAccess.JournalKey, ""))) {
                        Reply(sender, m, "Finish editing or the inventory transfer before issuing the order."); return;
                    }
                    if (npc.GetOwner() == 0) { Reply(sender, m, "Settler simulation owner unavailable. Move closer and retry."); return; }
                    GuardRequests[m.Request] = new GuardRequest { Caller = sender, Owner = npc.GetOwner(), Message = m, Expires = Time.realtimeSinceStartup + 10f };
                    Send(npc.GetOwner(), new QuartermasterMessage { Kind = "applyguard", Request = m.Request, Npc = m.Npc, Data = m.Data, Player = owner, Revision = config.Revision });
                    return;
                }
                if (m.Kind == "configapplied")
                {
                    ConfigurationRequest original;
                    if (!ConfigurationRequests.TryGetValue(m.Request, out original) || original.Owner != sender || original.Message.Npc != m.Npc) return;
                    if (original.OwnerApplied) return;
                    var expected = JsonConvert.DeserializeObject<QuartermasterConfig>(original.Message.Config);
                    if (m.Error == null && !MultiplayerRules.AcceptConfiguration(original.Message.Npc, m.Npc, original.Message.Config, m.Config,
                        expected.Revision, WorldAccess.Config(npc).Revision)) m.Error = "Settings changed while saving. Reopen to check the latest settings.";
                    if (m.Error != null) { ConfigurationRequests.Remove(m.Request); Reply(original.Caller, original.Message, m.Error); }
                    else { original.OwnerApplied = true; original.Revision = m.DataRevision; CompleteConfiguration(m.Request, original); }
                    return;
                }
                if (m.Kind == "edit")
                {
                    if (ConfigurationRequests.Values.Any(r => r.Message.Npc == m.Npc)) { Reply(sender, m, "Settler settings are being saved. Try again shortly."); return; }
                    if (GuardRequests.Values.Any(r => r.Message.Npc == m.Npc)) { Reply(sender, m, "Guard order is being applied. Try again shortly."); return; }
                    var accessError = EditorAccessError(sender, npc, m.Chest);
                    if (accessError != null) { Reply(sender, m, accessError); return; }
                    Editor editor;
                    if (Editors.TryGetValue(m.Npc, out editor) && editor.Expires > Time.realtimeSinceStartup &&
                        (editor.Peer != sender || editor.Token != m.Token)) { Reply(sender, m, "Another player is editing this settler."); return; }
                    if (Leases.Values.Any(l => l.Npc == m.Npc) || !string.IsNullOrEmpty(npc.GetString(WorldAccess.JournalKey, ""))) { Reply(sender, m, "Settler is finishing or recovering an inventory transfer. Try again shortly."); return; }
                    BeginEditPreparation(sender, m, npc); return;
                }
                if (m.Kind == "release" || m.Kind == "keepalive")
                {
                    Editor e;
                    if (Editors.TryGetValue(m.Npc, out e) && e.Peer == sender && e.Token == m.Token)
                    {
                        if (m.Kind == "release" || !EditorNearby(sender, npc, e.Chest)) { Editors.Remove(m.Npc); BroadcastEditor(m.Npc, ""); }
                        else { e.Expires = Time.realtimeSinceStartup + 20f; BroadcastEditor(m.Npc, m.Token); }
                    }
                    return;
                }
                if (m.Kind == "config")
                {
                    if (EditPreparations.ContainsKey(m.Npc)) { Reply(sender, m, "The editor is restoring the settler's previous activity. Try again shortly."); return; }
                    if (ConfigurationRequests.Values.Any(r => r.Message.Npc == m.Npc)) { Reply(sender, m, "Settler settings are being saved. Try again shortly."); return; }
                    Editor e;
                    if (!Editors.TryGetValue(m.Npc, out e) || e.Peer != sender || e.Token != m.Token || e.Expires < Time.realtimeSinceStartup || !EditorNearby(sender, npc, e.Chest))
                    { Reply(sender, m, "Editing session expired. Reopen the panel."); return; }
                    if (!ValidText(m.Name, 32) || string.IsNullOrWhiteSpace(m.Name)) { Reply(sender, m, "Use a plain-text name of 1 to 32 characters."); return; }
                    var previous = WorldAccess.Config(npc);
                    var next = JsonConvert.DeserializeObject<QuartermasterConfig>(m.Config);
                    if (next == null || next.Chests == null) { Reply(sender, m, "Invalid chest settings."); return; }
                    var editedRules = new HashSet<string>(JsonConvert.DeserializeObject<List<string>>(m.EditedRules ?? "[]") ?? new List<string>(), StringComparer.Ordinal);
                    foreach (var rule in next.Chests) {
                        if (rule == null) { Reply(sender, m, "Invalid chest rules."); return; }
                        var currentRule = previous.Chests.FirstOrDefault(c => c.Id == rule.Id) ?? WorldAccess.SavedChestRule(rule.Id);
                        var relink = !previous.Chests.Any(c => c.Id == rule.Id) && previous.Chests.Any(c =>
                            !next.Chests.Any(n => n != null && n.Id == c.Id) && WorldAccess.Data(c.Id) == null && ChestRulePersistence.SameDefinition(c, rule));
                        if (editedRules.Contains(rule.Id) || relink) {
                            ChestRule baseline;
                            if (e.Rules == null || !e.Rules.TryGetValue(rule.Id, out baseline) || !ChestRulePersistence.SameDefinition(baseline, currentRule)) {
                                Reply(sender, m, "Chest rules changed or have not synchronized. Reopen the editor before changing them."); return;
                            }
                        } else {
                            // Untouched definitions come from the host's actual chest data,
                            // never an empty/stale client projection.
                            var preserved = ChestRulePersistence.ResolveEdit(currentRule, rule, false);
                            rule.Label = preserved.Label; rule.Categories = preserved.Categories; rule.Items = preserved.Items;
                        }
                    }
                    if ((npc.GetBool(WorldAccess.GuardKey, false) || npc.GetString(AlarmResponder.AlarmKey, "") != "") && next != null && (next.Enabled || next.Role != previous.Role || next.SeedChest != previous.SeedChest || next.WorkRadius != previous.WorkRadius || next.HasHome != previous.HasHome || next.HomeX != previous.HomeX || next.HomeY != previous.HomeY || next.HomeZ != previous.HomeZ))
                    { Reply(sender, m, "Use Continue before starting storage or moving home."); return; }
                    var error = ValidateConfig(next, previous, e.Chest == null ? PlayerId(sender) : previous.AccessPlayerId, npc, m.Npc, e.Chest);
                    if (error != null) { Reply(sender, m, error); return; }
                    if (next.Chests.Select(c => c.Id).Where(WorldAccess.IsPersistentKey).Concat(new[] { m.Npc }).Any(id => !StableReferences.Ready(id)))
                    { Reply(sender, m, "Persistent chest links are syncing. Wait a moment, then Save again."); return; }
                    if (!string.IsNullOrEmpty(e.Chest) && !ChestEditScope.OnlyChangesChest(previous, next, e.Chest))
                    { Reply(sender, m, "Chest editor can only change this chest's assignment and rules."); return; }
                    if (Leases.Values.Any(l => l.Npc == m.Npc) || !string.IsNullOrEmpty(npc.GetString(WorldAccess.JournalKey, "")))
                    { Reply(sender, m, "Wait for the pending inventory transaction to finish."); return; }
                    // Establish legacy ownership before a different editor changes the ward-access identity.
                    var owner = npc.GetLong(WorldAccess.OwnerKey, 0L);
                    if (owner == 0) {
                        owner = previous.AccessPlayerId != 0 ? previous.AccessPlayerId : PlayerId(WorldAccess.Self);
                    }
                    next.AccessPlayerId = e.Chest == null ? PlayerId(sender) : previous.AccessPlayerId; next.Revision++;
                    var ruleEdits = ChestRulePersistence.RulesToPersist(previous, next, id => WorldAccess.Data(id) != null);
                    if (ruleEdits == null || ruleEdits.Any(r => WorldAccess.Data(r.Id) == null && (r.Categories.Count > 0 || r.Items.Count > 0 || r.Label != ""))) {
                        Reply(sender, m, "Relink unavailable chest rules before saving; they cannot be moved onto an unidentified chest."); return;
                    }
                    next.SchemaVersion = 2;
                    m.Config = WorldAccess.SerializeConfig(next);
                    m.Player = owner;
                    var pendingConfig = new ConfigurationRequest { Caller = sender, Owner = npc.GetOwner(), Previous = JsonConvert.SerializeObject(previous), RuleEdits = ruleEdits, Message = m, Rename = e.Chest == null, Expires = Time.realtimeSinceStartup + 25f };
                    ConfigurationRequests[m.Request] = pendingConfig;
                    StageConfigurationRules(m.Request, pendingConfig);
                    return;
                }
                if (m.Kind == "lease")
                {
                    if (!StableReferences.Ready(m.Npc) || !StableReferences.Ready(m.Chest)) { Reply(sender, m, "Persistent links are syncing; retrying safely."); return; }
                    if (ConfigurationRequests.Values.Any(r => r.Message.Npc == m.Npc)) { Reply(sender, m, "Settler settings are being saved. Try again shortly."); return; }
                    if (npc.GetOwner() != sender || string.IsNullOrEmpty(m.Token)) { Reply(sender, m, "Settler ownership changed."); return; }
                    if (Editors.ContainsKey(m.Npc)) { Reply(sender, m, "Waiting for configuration editor."); return; }
                    var config = WorldAccess.Config(npc);
                    var journal = npc.GetString(WorldAccess.JournalKey, "");
                    var persisted = string.IsNullOrEmpty(journal) ? null : JsonConvert.DeserializeObject<TransferJournal>(journal);
                    var recovering = persisted != null && TransferRecovery.Matches(persisted.Id, persisted.Npc, persisted.Chest, m.Token, m.Npc, m.Chest);
                    if (persisted != null && !recovering) { Reply(sender, m, "Finish the existing inventory transaction first."); return; }
                    if (!recovering && m.Data == "return" && !CargoReturns.CanReturnTo(npc, config, m.Chest)) { Reply(sender, m, "Original cargo source is no longer available; cargo retained."); return; }
                    if (!recovering && m.Data == "stack" && !Quartermaster.CanStackChest(config, m.Chest))
                    { Reply(sender, m, "Chest unavailable for stacking."); return; }
                    if (!recovering && (npc.GetBool(WorldAccess.GuardKey, false) || GuardRequests.Values.Any(r => r.Message.Npc == m.Npc))) { Reply(sender, m, "Storage paused for home defense."); return; }
                    if (!recovering && SourceChanges.ContainsKey(m.Chest)) { Reply(sender, m, "Source settings are being saved; retrying shortly."); return; }
                    var farmPickup = m.Data == "farmseed" && (sender == WorldAccess.Self || ZNet.instance.IsDedicated()) && config.Role == SettlerRole.Farmer && Quartermaster.FarmSupply(config, m.Chest);
                    var farmReturn = m.Data == "return" && Quartermaster.FarmSupply(config, m.Chest);
                    var farmDeposit = m.Data == "farmharvest" && Quartermaster.FarmHarvestDeposit(npc, config, m.Chest);
                    if (!recovering && (!config.Enabled || !(farmPickup || farmReturn || farmDeposit ||
                        !SeedSupplyPending(m.Chest) && (config.Chests.Any(c => c.Id == m.Chest) || WorldAccess.CanCollectShared(m.Chest, config)))))
                    { Reply(sender, m, "Chest is no longer assigned."); return; }
                    var chestData = WorldAccess.Data(m.Chest);
                    if (chestData == null) { Reply(sender, m, "Chest unavailable or destroyed."); return; }
                    var durableLock = chestData.GetString(WorldAccess.LeaseKey, "");
                    if (durableLock != "" && durableLock != m.Npc + "|" + m.Token) { Reply(sender, m, "Chest has an unfinished transfer; waiting for recovery."); return; }
                    string accessReason;
                    if (!WorldAccess.WardAccess(chestData, config.AccessPlayerId, out accessReason) || !recovering && !WorldAccess.EligibleData(chestData, config.AccessPlayerId, out accessReason))
                    { Reply(sender, m, accessReason); return; }
                    Lease active;
                    if (Leases.TryGetValue(m.Chest, out active) && active.Expires > Time.realtimeSinceStartup &&
                        (active.Npc != m.Npc || active.Token != m.Token)) { Reply(sender, m, "Chest is busy."); return; }
                    var previousOwner = chestData.GetOwner() == 0 ? WorldAccess.Self : chestData.GetOwner();
                    Leases[m.Chest] = new Lease { Worker = sender, PreviousOwner = previousOwner, Npc = m.Npc, Token = m.Token, Request = m.Request, Expires = Time.realtimeSinceStartup + 10f };
                    Send(previousOwner, new QuartermasterMessage { Kind = "prepare", Request = m.Request, Npc = m.Npc, Chest = m.Chest, Token = m.Token, Worker = sender, Player = config.AccessPlayerId, Recovery = recovering });
                    return;
                }
                if (m.Kind == "prepared")
                {
                    Lease lease;
                    if (!Leases.TryGetValue(m.Chest, out lease) || lease.Token != m.Token || lease.Request != m.Request || lease.PreviousOwner != sender) { NativeDone(m); return; }
                    if (m.Error != null) { NativeDone(m); Reply(lease.Worker, m, m.Error); ClearLease(m.Chest, m.Token); return; }
                    var data = WorldAccess.Data(m.Chest);
                    if (data == null) { NativeDone(m); Reply(lease.Worker, m, "Chest disappeared."); ClearLease(m.Chest, m.Token); return; }
                    var nativeItems = data.GetByteArray(ZDOVars.s_items, null);
                    if (!TransferProtocolRules.Prepared(data.GetOwner() == lease.Worker, data.GetString(WorldAccess.LeaseKey, "") == m.Npc + "|" + m.Token,
                        nativeItems != null && InventorySnapshots.Equivalent(Convert.ToBase64String(nativeItems), m.Data), data.DataRevision, m.DataRevision)) {
                        lease.Expires = Time.realtimeSinceStartup + 15f; WaitNative(sender, m); return;
                    }
                    NativeDone(m);
                    Reply(lease.Worker, m, null, m.Data); return;
                }
                if (m.Kind == "journalprepare" || m.Kind == "commit")
                {
                    Lease lease;
                    var j = m.Journal;
                    if (j == null || npc.GetOwner() != sender || j.Npc != m.Npc || j.Chest != m.Chest || j.Id != m.Token ||
                        !Leases.TryGetValue(m.Chest, out lease) || lease.Token != m.Token || lease.Worker != sender)
                    { NativeDone(m); Reply(sender, m, "Transfer lease expired; recovery will retry."); return; }
                    var chestData = WorldAccess.Data(m.Chest);
                    if (chestData == null) { NativeDone(m); Reply(sender, m, "Transfer chest unavailable."); return; }
                    var expectedJournal = JsonConvert.SerializeObject(j);
                    var priorJson = npc.GetString(WorldAccess.JournalKey, "");
                    if (!string.IsNullOrEmpty(priorJson) && priorJson != expectedJournal) {
                        NativeDone(m); Reply(sender, m, "Transfer journal changed; refusing to replace its snapshots."); return;
                    }
                    var committed = TransferProtocolRules.CommitPair(j.Id, npc.GetString(WorldAccess.CommitKey, ""), chestData.GetString(WorldAccess.CommitKey, ""));
                    var bytes = chestData.GetByteArray(ZDOVars.s_items, null);
                    var currentCargo = npc.GetString(WorldAccess.CargoKey, "");
                    if (m.Kind == "journalprepare" && committed && InventorySnapshots.Equivalent(currentCargo, j.AfterCargo)) {
                        NativeDone(m); Reply(sender, m, null, "committed:" + j.AfterCargo); return;
                    }
                    if (bytes == null || priorJson == "" || npc.DataRevision < m.DataRevision) { WaitNative(sender, m); return; }
                    var currentChest = Convert.ToBase64String(bytes);
                    if (InventorySnapshots.Decide(currentChest, currentCargo, j) == RecoveryDecision.Conflict) {
                        NativeDone(m); Reply(sender, m, "Inventory changed unexpectedly. Recovery paused to preserve resources."); return;
                    }
                    lease.Expires = Time.realtimeSinceStartup + 15f;
                    if (m.Kind == "journalprepare") {
                        // The owner persisted its immutable journal. Wait for that native packet;
                        // never republish a foreign NPC ZDO that might contain stale equipment.
                        NativeDone(m); Reply(sender, m); return;
                    }
                    if (!TransferProtocolRules.Committed(committed, InventorySnapshots.Equivalent(currentChest, j.AfterChest), InventorySnapshots.Equivalent(currentCargo, j.AfterCargo),
                        chestData.DataRevision, m.ChestRevision, npc.DataRevision, m.DataRevision)) {
                        WaitNative(sender, m); return;
                    }
                    // Both owner's actual native inventory packets and commit markers arrived.
                    // A custom RPC is not proof that native inventory data was persisted.
                    NativeDone(m); Reply(sender, m); return;
                }
                if (m.Kind == "finalize")
                {
                    if (npc.GetOwner() != sender || string.IsNullOrEmpty(m.Token))
                    { NativeDone(m); Reply(sender, m, "Transfer finalization needs recovery."); return; }
                    if (!TransferProtocolRules.ReceiptConfirmed(m.Token, npc.GetString(TransferProtocolRules.FinalizedKey, ""), npc.DataRevision, m.DataRevision))
                    { WaitNative(sender, m); return; }
                    // The owner's receipt is durable before the chest becomes reusable.
                    // A lost reply/reload can now clear just this completed journal even
                    // when a later chest transaction has replaced its commit marker.
                    // ClearLease performs token CAS and cannot unlock a newer worker.
                    NativeDone(m);
                    ClearLease(m.Chest, m.Token);
                    Reply(sender, m); return;
                }
                if (m.Kind == "abort")
                {
                    Lease lease;
                    if (Leases.TryGetValue(m.Chest, out lease) && lease.Worker == sender && lease.Token == m.Token) ClearLease(m.Chest, m.Token);
                    return;
                }
            }
            catch (Exception exception) { Plugin.Log.LogError("Quartermaster RPC: " + exception); }
        }
        private static void SetAssignment(string chest, string value, string expected, ChestRule rule = null)
        {
            var data = WorldAccess.Data(chest); if (data == null) return;
            AssignmentWrite write;
            AssignmentWrites.TryGetValue(chest, out write);
            var rules = rule == null ? write == null ? null : write.Rules : JsonConvert.SerializeObject(ChestRulePersistence.Copy(rule, chest));
            if (data.GetString(WorldAccess.AssignmentKey, "") == value && (rules == null || data.GetString(WorldAccess.ChestRulesKey, "") == rules) && write == null) return;
            if (write == null || write.Npc != value || write.Rules != rules) {
                var sequence = Math.Max(data.GetInt(WorldAccess.AssignmentSequenceKey, 0), write == null ? 0 : write.Sequence) + 1;
                write = new AssignmentWrite { Npc = value, Rules = rules, Sequence = sequence, Request = Guid.NewGuid().ToString("N") };
                AssignmentWrites[chest] = write;
            }
            if (Time.realtimeSinceStartup >= write.RetryAt) SendAssignment(chest, write);
        }
        private static void CompleteConfiguration(string request, ConfigurationRequest pending)
        {
            var config = JsonConvert.DeserializeObject<QuartermasterConfig>(pending.Message.Config);
            var data = WorldAccess.Data(pending.Message.Npc); if (data == null) return;
            var current = WorldAccess.Config(data);
            if (current.Revision < config.Revision || data.DataRevision < pending.Revision) return;
            if (current.Revision > config.Revision || data.GetString(WorldAccess.ConfigKey, "") != pending.Message.Config) {
                ConfigurationRequests.Remove(request); Reply(pending.Caller, pending.Message, "Settings changed while saving. Reopen to check the latest settings."); return;
            }
            if (!MultiplayerRules.NativeSaveReady(pending.Message.Config, data.GetString(WorldAccess.ConfigKey, ""), pending.Revision, data.DataRevision,
                !pending.Rename || data.GetString(ZDOVars.s_tamedName, "") == pending.Message.Name)) return;
            var links = config.Chests.Select(c => c.Id).Where(WorldAccess.IsPersistentKey).Concat(new[] { pending.Message.Npc });
            if (links.Any(id => !StableReferences.Ready(id))) return;
            var previous = JsonConvert.DeserializeObject<QuartermasterConfig>(pending.Previous);
            foreach (var removed in previous.Chests.Where(c => !config.Chests.Any(n => n.Id == c.Id))) SetAssignment(removed.Id, "", pending.Message.Npc);
            foreach (var chest in config.Chests) SetAssignment(chest.Id, pending.Message.Npc, pending.Message.Npc);
            Editor currentEditor;
            if (Editors.TryGetValue(pending.Message.Npc, out currentEditor) && currentEditor.Token == pending.Message.Token && currentEditor.Rules != null) {
                foreach (var rule in pending.RuleEdits) if (WorldAccess.Data(rule.Id) != null) currentEditor.Rules[rule.Id] = WorldAccess.SavedChestRule(rule.Id);
            }
            WorldAccess.InvalidateAssignments();
            ConfigurationRequests.Remove(request); Reply(pending.Caller, pending.Message);
        }
        private static void RetryConfiguration(string request, ConfigurationRequest pending)
        {
            if (!pending.RulesApplied) {
                pending.Expires = Time.realtimeSinceStartup + 5f;
                if (!pending.Notified) { pending.Notified = true; Reply(pending.Caller, pending.Message, "Chest rules are still saving. Reopen to check applied rules before retrying."); }
                StageConfigurationRules(request, pending); return;
            }
            if (!pending.Notified) { pending.Notified = true; Reply(pending.Caller, pending.Message, "Save is awaiting native replication. Settings remain locked while recovery retries; reopen shortly."); }
            pending.Expires = Time.realtimeSinceStartup + 5f;
            DispatchConfiguration(request, pending);
        }

        private static void DispatchConfiguration(string request, ConfigurationRequest pending)
        {
            var data = WorldAccess.Data(pending.Message.Npc);
            if (data == null) { ConfigurationRequests.Remove(request); Reply(pending.Caller, pending.Message, "Settler was removed while saving."); return; }
            var expected = JsonConvert.DeserializeObject<QuartermasterConfig>(pending.Message.Config);
            if (WorldAccess.Config(data).Revision > expected.Revision) { ConfigurationRequests.Remove(request); return; }
            var owner = data.GetOwner();
            if (owner == 0 || owner == WorldAccess.Self && !WorldAccess.Object(pending.Message.Npc)) {
                // No active simulation owner can be writing inventory here. Install the validated
                // configuration without claiming a live/open container or rewriting its contents.
                data.Set(SettlerFun.StateKey, "");
                data.Set(WorldAccess.ConfigKey, pending.Message.Config);
                if (data.GetLong(WorldAccess.OwnerKey, 0L) == 0 && pending.Message.Player != 0) data.Set(WorldAccess.OwnerKey, pending.Message.Player);
                if (pending.Rename) data.Set(ZDOVars.s_tamedName, pending.Message.Name);
                pending.OwnerApplied = true; pending.Revision = data.DataRevision;
                WorldAccess.InvalidateAssignments(); ZDOMan.instance.ForceSendZDO(data.m_uid);
                CompleteConfiguration(request, pending); return;
            }
            pending.Owner = owner; pending.OwnerApplied = false;
            Send(owner, new QuartermasterMessage { Kind = "applyconfig", Request = request, Npc = pending.Message.Npc,
                Chest = pending.Rename ? null : "chest", Config = pending.Message.Config, Name = pending.Message.Name, Player = pending.Message.Player });
        }
        private static void SendAssignment(string chest, AssignmentWrite write)
        {
            var data = WorldAccess.Data(chest);
            if (data == null) { AssignmentWrites.Remove(chest); return; }
            write.Owner = data.GetOwner(); write.RetryAt = Time.realtimeSinceStartup + 2f;
            if (write.Acknowledged && data.DataRevision >= write.Revision && data.GetString(WorldAccess.AssignmentKey, "") == write.Npc &&
                (write.Rules == null || data.GetString(WorldAccess.ChestRulesKey, "") == write.Rules)) { AssignmentWrites.Remove(chest); return; }
            if (!StableReferences.Ready(chest)) return;
            if (data.GetInt(WorldAccess.AssignmentSequenceKey, 0) >= write.Sequence && data.GetString(WorldAccess.AssignmentOperationKey, "") != write.Request) {
                write.Sequence = data.GetInt(WorldAccess.AssignmentSequenceKey, 0) + 1; write.Acknowledged = false;
            }
            if (write.Owner == 0) {
                data.Set(WorldAccess.AssignmentKey, write.Npc);
                if (write.Rules != null) data.Set(WorldAccess.ChestRulesKey, write.Rules);
                data.Set(WorldAccess.AssignmentSequenceKey, write.Sequence); data.Set(WorldAccess.AssignmentOperationKey, write.Request);
                ZDOMan.instance.ForceSendZDO(data.m_uid);
                AssignmentWrites.Remove(chest); return;
            }
            Send(write.Owner, new QuartermasterMessage { Kind = "assignment", Request = write.Request, Chest = chest, Npc = write.Npc, Config = write.Rules, Revision = write.Sequence });
        }
        private static void ReconcileAssignments()
        {
            WorldAccess.RefreshAssignments(true);
            var npcs = new List<ZDO>(); var index = 0;
            while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(Plugin.PrefabName, npcs, ref index)) { }
            foreach (var chest in npcs.SelectMany(n => WorldAccess.Config(n).Chests).Select(c => c.Id).Distinct()) {
                var owners = WorldAccess.AssignmentOwners(chest);
                if (owners.Count == 1 && !AssignmentWrites.ContainsKey(chest)) SetAssignment(chest, owners[0], "");
            }
            foreach (var chest in WorldAccess.LoadedContainers()) {
                var id = WorldAccess.Key(chest); var data = WorldAccess.Data(id);
                if (data != null && data.GetString(WorldAccess.AssignmentKey, "") != "" && WorldAccess.AssignmentOwners(id).Count == 0 && !AssignmentWrites.ContainsKey(id))
                    SetAssignment(id, "", "");
            }
        }
        private static void PrepareChest(QuartermasterMessage m)
        {
            m.Kind = "prepared";
            var chest = WorldAccess.Chest(m.Chest); var view = WorldAccess.View(chest);
            if (!view || !view.IsValid() || (view.GetZDO().GetOwner() != 0 && !view.IsOwner())) m.Error = "Chest owner is unavailable.";
            else if (chest.IsInUse()) m.Error = "Chest is in use; waiting.";
            else
            {
                string reason;
                if (!WorldAccess.WardAccess(view.GetZDO(), m.Player, out reason) || !m.Recovery && !WorldAccess.Eligible(chest, m.Player, out reason)) m.Error = reason;
                else
                {
                    if (!view.IsOwner()) view.ClaimOwnership();
                    WorldAccess.LoadContainer.Invoke(chest, null);
                    m.Data = WorldAccess.Serialize(chest.GetInventory());
                    WorldAccess.SaveContainer.Invoke(chest, null);
                    m.Width = chest.GetInventory().GetWidth(); m.Height = chest.GetInventory().GetHeight();
                    // On the host this dictionary also holds the coordinator's pending request.
                    // Preserve its previous-owner identity through the synchronous local handoff.
                    if (!ZNet.instance.IsServer())
                        Leases[m.Chest] = new Lease { Npc = m.Npc, Token = m.Token, Worker = m.Worker, Expires = Time.realtimeSinceStartup + 10f };
                    view.GetZDO().Set(WorldAccess.LeaseKey, m.Npc + "|" + m.Token);
                    view.GetZDO().SetOwner(m.Worker);
                    m.DataRevision = view.GetZDO().DataRevision;
                    ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid);
                    ZDOMan.instance.ForceSendZDO(m.Worker, view.GetZDO().m_uid);
                }
            }
            Send(WorldAccess.Server, m);
        }
        private static void ReconcileReservations()
        {
            var npcs = new List<ZDO>(); var index = 0;
            while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(Plugin.PrefabName, npcs, ref index)) { }
            var journalChests = npcs.Select(n => ReadRepairJournal(n.GetString(WorldAccess.JournalKey, "")))
                .Where(journal => journal != null).Select(journal => journal.Chest);
            var configuredChests = npcs.Select(WorldAccess.StoredConfig)
                .SelectMany(config => (config.Chests ?? new List<ChestRule>()).Where(rule => rule != null)
                    .Select(rule => rule.Id).Concat(new[] { config.SeedChest }));
            // Scan for persisted reservations themselves so removed assignments cannot hide a lock.
            var chestIds = configuredChests.Concat(journalChests).Concat(WorldAccess.ReservedChestIds())
                .Where(id => !string.IsNullOrEmpty(id)).Distinct();
            foreach (var chestId in chestIds) {
                var chest = WorldAccess.Data(chestId); if (chest == null || !StableReferences.Ready(chestId)) continue;
                if (!TransferProtocolRules.TryReadReservation(chest.GetString(WorldAccess.LeaseKey, ""), out var npcId, out var token))
                    continue;
                var npc = WorldAccess.Data(npcId);
                if (!WorldAccess.IsNpc(npc) || !StableReferences.Ready(npcId)) continue;
                var live = Leases.ContainsKey(chestId) || NativeTransfers.Values.Any(t => t.Message.Chest == chestId);
                // Receipt cleanup also covers clearing the journal before a lost finalize
                // request reaches the host, including a newer NPC transaction elsewhere.
                if (!live && TransferProtocolRules.HasReceipt(token, npc.GetString(TransferProtocolRules.FinalizedKey, ""), npcId, npcId) ||
                    TransferProtocolRules.ClearOrphan(live,
                    npc.GetString(WorldAccess.JournalKey, "") != "", npc.GetString(WorldAccess.CommitKey, "") == token, chest.GetString(WorldAccess.CommitKey, "") == token)) ClearLease(chestId, token);
            }
        }
        internal static void Notice(Quartermaster npc, string text)
        {
            var m = new QuartermasterMessage { Kind = "notice", Npc = npc.Id, Data = text };
            Send(WorldAccess.Self, m);
            foreach (var peer in ZNet.instance.GetPeers()) Send(peer.m_uid, m);
        }
    }
}



