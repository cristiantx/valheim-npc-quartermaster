using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace ValheimNpcCompanions
{
    internal static class RecruitmentService
    {
        private sealed class Claim { internal long Caller, Owner, Player; internal QuartermasterMessage Request; internal float Expires; internal bool Aborted; internal readonly HashSet<long> Peers = new HashSet<long>(); }
        private sealed class Welcome { internal long Caller, Owner, Player, AccessPlayer; internal string Config, Board; internal QuartermasterMessage Request; internal float Expires; }
        private sealed class LocalClaim { internal QuartermasterMessage Message; internal float Expires; }
        private sealed class Handoff { internal string Request, Snapshot; internal uint Revision; }
        private static readonly Dictionary<string, Claim> Claims = new Dictionary<string, Claim>();
        private static readonly Dictionary<string, Welcome> Welcomes = new Dictionary<string, Welcome>();
        private static readonly Dictionary<string, LocalClaim> LocalClaims = new Dictionary<string, LocalClaim>();
        private static readonly Dictionary<string, Handoff> Handoffs = new Dictionary<string, Handoff>();
        private static readonly HashSet<string> CompletedClaims = new HashSet<string>();
        private static readonly Dictionary<string, RecruitmentProbe> Probes = new Dictionary<string, RecruitmentProbe>();
        private static readonly Dictionary<string, float> ProbeRetries = new Dictionary<string, float>();
        private static readonly RouteRetryGate ArrivalRoutes = new RouteRetryGate();
        private static float nextTick;
        internal static double Now { get { return ZNet.instance ? ZNet.instance.GetTimeSeconds() : 0; } }
        internal static bool IsVisitor(Quartermaster npc) { return npc && IsVisitor(WorldAccess.Data(npc.Id)); }
        private static bool IsVisitor(ZDO data) { return data != null && data.GetBool(RecruitmentVisitor.VisitorKey, false); }
        private static ZDO BoardData(string id)
        {
            var data = WorldAccess.Data(id);
            return data != null && ZNetScene.instance && data.GetPrefab() == RecruitmentBoard.PrefabName.GetStableHashCode() ? data : null;
        }
        private static string BoardAccessError(long caller, ZDO data)
        {
            if (data == null) return "This board has not synced with the host. Reopen it shortly.";
            if (!StableReferences.Ready(WorldAccess.Key(data.m_uid))) return "Board identity is being saved. Try again shortly.";
            var player = QuartermasterNetwork.PlayerId(caller);
            if (player == 0) return "Your player identity has not synced with the host. Try again shortly.";
            if (!QuartermasterNetwork.Nearby(caller, data)) return "Move within 8 metres of the recruitment board.";
            string reason;
            return WorldAccess.WardAccess(data, player, out reason) ? null : reason;
        }
        private static List<ZDO> All(string prefab)
        {
            var result = new List<ZDO>(); if (ZDOMan.instance == null) return result;
            var index = 0; while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(prefab, result, ref index)) { }
            return result;
        }
        internal static string VisitorIntroduction(Quartermaster npc)
        {
            var data = WorldAccess.Data(npc.Id);
            if (data != null && data.GetBool(RecruitmentVisitor.LeavingKey, false)) return "I am heading back to the road. Perhaps we will meet again.";
            return "I followed the smoke and saw your notice. I can help keep a storehouse in order, if you have a place for me.\n\n" + npc.StatusText;
        }
        internal static void RequestVisitor(Quartermaster npc, string action, Action<string> callback)
        { QuartermasterNetwork.Request(new QuartermasterMessage { Kind = "recruit_" + action, Npc = npc.Id }, reply => callback(reply.Error)); }
        private static int Settlers(long player)
        {
            return All(Plugin.PrefabName).Count(d => {
                if (IsVisitor(d)) return false;
                var config = WorldAccess.Config(d);
                var owner = RecruitmentRules.ResolveOwner(d.GetLong(WorldAccess.OwnerKey, 0), config.AccessPlayerId,
                    QuartermasterNetwork.PlayerId(WorldAccess.Self));
                return owner == player;
            });
        }
        private static int PendingWelcomes(long player)
        { return Welcomes.Count(p => p.Value.Player == player && IsVisitor(WorldAccess.Data(p.Key))); }
        private static bool HasVisitor(string board)
        { return All(Plugin.PrefabName).Any(d => IsVisitor(d) && !d.GetBool(RecruitmentVisitor.LeavingKey, false) && d.GetString(RecruitmentVisitor.BoardKey, "") == board); }
        private static int Reserved(long player, string except)
        {
            return All(RecruitmentBoard.PrefabName).Count(d => WorldAccess.Key(d.m_uid) != except && d.GetLong(RecruitmentBoard.SponsorKey, 0) == player &&
                RecruitmentRules.CountReservation(d.GetBool(RecruitmentBoard.ActiveKey, false), d.GetString(RecruitmentBoard.VisitorKey, "") != "")) +
                Claims.Values.Count(c => c.Request.Chest != except && c.Player == player);
        }
        private static bool PlayersNear(Vector3 position)
        {
            if (Player.m_localPlayer && Player.m_localPlayer.GetPlayerID() != 0 && Vector3.Distance(Player.m_localPlayer.transform.position, position) <= 60) return true;
            return ZNet.instance.GetPeers().Any(p => { var d = ZDOMan.instance.GetZDO(p.m_characterID); return QuartermasterNetwork.PlayerId(p.m_uid) != 0 && d != null && Vector3.Distance(d.GetPosition(), position) <= 60; });
        }
        private static bool Raid { get { return RandEventSystem.instance && RandEventSystem.instance.GetCurrentRandomEvent() != null; } }
        private static int Food(Inventory inventory)
        { return inventory.GetAllItems().Where(i => WorldAccess.ItemPrefab(i) == "Raspberry").Sum(i => i.m_stack); }
        internal static void Reset() { Claims.Clear(); Welcomes.Clear(); LocalClaims.Clear(); Handoffs.Clear(); CompletedClaims.Clear(); Probes.Clear(); ProbeRetries.Clear(); ArrivalRoutes.Clear(); nextTick = 0; }
        internal static bool LocalOfferingsLocked(string id) { return Handoffs.ContainsKey(id); }
        private static void TickHandoffs()
        {
            foreach (var pair in Handoffs.ToArray()) {
                var obj = WorldAccess.Object(pair.Key); var board = obj ? obj.GetComponent<RecruitmentBoard>() : null;
                if (!board || board.Data == null) { Handoffs.Remove(pair.Key); continue; }
                if (pair.Value.Snapshot == null || board.Data.GetString(RecruitmentBoard.BusyKey, "") != "" || board.Offerings.IsInUse()) continue;
                var revision = board.Data.DataRevision;
                if (!RecruitmentProbe.RevisionReached(revision, pair.Value.Revision)) continue;
                if (revision == pair.Value.Revision && Convert.ToBase64String(board.Data.GetByteArray(ZDOVars.s_items, new byte[0])) != pair.Value.Snapshot) continue;
                // Ownership and RPC replies may precede inventory replication. Never expose an old cache.
                WorldAccess.LoadContainer.Invoke(board.Offerings, null); Handoffs.Remove(pair.Key);
            }
        }
        private static void SyncClaim(Claim claim, ZDO data)
        {
            var snapshot = Convert.ToBase64String(data.GetByteArray(ZDOVars.s_items, new byte[0]));
            foreach (var peer in claim.Peers.Where(Connected)) QuartermasterNetwork.Send(peer, new QuartermasterMessage {
                Kind = "recruit_synced", Request = claim.Request.Request, Chest = claim.Request.Chest, Data = snapshot, DataRevision = data.DataRevision });
        }
        private static void StoreOfferings(ZDO data, string snapshot)
        {
            var obj = WorldAccess.Object(WorldAccess.Key(data.m_uid)); var board = obj ? obj.GetComponent<RecruitmentBoard>() : null;
            if (board && board.Offerings) WorldAccess.LoadSnapshot(board.Offerings, snapshot);
            else data.Set(ZDOVars.s_items, Convert.FromBase64String(snapshot));
        }
        private static bool Connected(long peer)
        { return peer == WorldAccess.Self || (ZNet.instance && ZNet.instance.GetPeer(peer) != null); }
        private static long LocalWorldPeer(ZDO data)
        {
            if (WorldAccess.Object(WorldAccess.Key(data.m_uid))) return WorldAccess.Self;
            long peer = 0; float best = 60f;
            if (Player.m_localPlayer && QuartermasterNetwork.PlayerId(WorldAccess.Self) != 0) {
                var distance = Vector3.Distance(Player.m_localPlayer.transform.position, data.GetPosition());
                if (distance <= best) { peer = WorldAccess.Self; best = distance; }
            }
            foreach (var candidate in ZNet.instance.GetPeers()) {
                var player = QuartermasterNetwork.PlayerData(candidate.m_uid);
                if (player == null || QuartermasterNetwork.PlayerId(candidate.m_uid) == 0) continue;
                var distance = Vector3.Distance(player.GetPosition(), data.GetPosition());
                if (distance <= best) { peer = candidate.m_uid; best = distance; }
            }
            return peer;
        }
        private static void ReturnBoardOwnership(ZDO data, long preferred = 0)
        {
            if (preferred == 0 || !Connected(preferred) || (preferred == WorldAccess.Self && !WorldAccess.Object(WorldAccess.Key(data.m_uid)))) preferred = LocalWorldPeer(data);
            data.SetOwner(preferred == 0 ? WorldAccess.Self : preferred);
            ZDOMan.instance.ForceSendZDO(data.m_uid);
            if (preferred != 0 && preferred != WorldAccess.Self) ZDOMan.instance.ForceSendZDO(preferred, data.m_uid);
        }
        private static void BoardStatus(ZDO data, string text)
        {
            if (data.GetString(RecruitmentBoard.StatusKey, "") == text) return;
            var owner = data.GetOwner(); data.SetOwner(WorldAccess.Self); data.Set(RecruitmentBoard.StatusKey, text); ReturnBoardOwnership(data, owner);
        }
        private static void TickLocalClaims()
        {
            foreach (var pair in LocalClaims.ToArray()) {
                var m = pair.Value.Message; var obj = WorldAccess.Object(m.Chest); var board = obj ? obj.GetComponent<RecruitmentBoard>() : null;
                var view = board ? board.GetComponent<ZNetView>() : null;
                if (!board || !view || !view.IsValid() || !board.Offerings) m.Error = "Board is not loaded on its simulation peer. Retry shortly.";
                else if (!view.IsOwner() && Time.realtimeSinceStartup <= pair.Value.Expires) continue;
                else if (!view.IsOwner() || board.Offerings.IsInUse()) m.Error = "Close the offering inventory and try again.";
                else {
                    try {
                        Handoffs[m.Chest] = new Handoff { Request = m.Request };
                        WorldAccess.LoadContainer.Invoke(board.Offerings, null);
                        m.Data = WorldAccess.Serialize(board.Offerings.GetInventory());
                        m.DataRevision = view.GetZDO().DataRevision;
                        m.Config = JsonConvert.SerializeObject(RecruitmentSite.Inspect(board, false));
                        // Acknowledge a closed, current inventory before the host can consume food.
                        view.GetZDO().SetOwner(WorldAccess.Server); m.OwnershipGranted = true;
                        ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid);
                    } catch (Exception ex) { m.Error = "Could not check offerings: " + ex.Message; }
                }
                LocalClaims.Remove(pair.Key); m.Kind = "recruit_claimed"; QuartermasterNetwork.Send(WorldAccess.Server, m);
            }
        }
        internal static bool Receive(long sender, QuartermasterMessage m)
        {
            if (m.Kind == null || !m.Kind.StartsWith("recruit_", StringComparison.Ordinal)) return false;
            if (m.Kind == "recruit_claim") {
                if (sender != WorldAccess.Server) return true;
                if (CompletedClaims.Contains(m.Request)) return true;
                LocalClaims[m.Request] = new LocalClaim { Message = m, Expires = Time.realtimeSinceStartup + 5 };
                TickLocalClaims(); return true;
            }
            if (m.Kind == "recruit_synced") {
                if (sender != WorldAccess.Server) return true;
                Handoff handoff;
                if (Handoffs.TryGetValue(m.Chest, out handoff) && handoff.Request == m.Request) { handoff.Snapshot = m.Data; handoff.Revision = m.DataRevision; }
                CompletedClaims.Add(m.Request); LocalClaims.Remove(m.Request); TickHandoffs(); return true;
            }
            if (m.Kind == "recruit_site") {
                if (sender != WorldAccess.Server) return true;
                var obj = WorldAccess.Object(m.Chest); var board = obj ? obj.GetComponent<RecruitmentBoard>() : null;
                try {
                    var site = board ? RecruitmentSite.Inspect(board, true) : null;
                    if (site == null) m.Error = "No safe reachable arrival point. Clear a route to the board; retrying.";
                    else if (site.Failure != null) m.Error = site.Failure;
                    else m.Config = JsonConvert.SerializeObject(site);
                } catch (Exception ex) { m.Error = "Arrival route check failed: " + ex.Message; }
                m.Kind = "recruit_sitechecked"; QuartermasterNetwork.Send(WorldAccess.Server, m); return true;
            }
            if (m.Kind == "recruit_applywelcome") {
                if (sender != WorldAccess.Server) return true;
                var obj = WorldAccess.Object(m.Npc); var npc = obj ? obj.GetComponent<Quartermaster>() : null;
                var data = WorldAccess.Data(m.Npc);
                if (!npc || !npc.IsOwner || data == null) m.Error = "Traveller ownership changed. Try welcoming them again.";
                else if (!IsVisitor(data)) {
                    if (data.GetLong(WorldAccess.OwnerKey, 0) != m.Player) m.Error = "This traveller has already joined another Viking.";
                } else if (data.GetString(RecruitmentVisitor.CancelledKey, "").Contains("|" + m.Request + "|") || data.GetBool(RecruitmentVisitor.LeavingKey, false) || data.GetString(RecruitmentVisitor.BoardKey, "") != m.Chest || data.GetLong(RecruitmentVisitor.SponsorKey, 0) != m.Player) m.Error = "This invitation is no longer available.";
                else {
                    var board = BoardData(m.Chest);
                    if (board == null || board.GetString(RecruitmentBoard.VisitorKey, "") != m.Npc) m.Error = "The recruitment invitation is no longer linked to this traveller.";
                    else {
                        var config = JsonConvert.DeserializeObject<QuartermasterConfig>(m.Config ?? "null");
                        if (config == null || !config.HasHome || config.Enabled || config.Revision != 1 || config.AccessPlayerId != m.AccessPlayer || config.Chests.Count != 0) {
                            m.Error = "Welcome configuration is invalid.";
                            m.Kind = "recruit_welcomed"; QuartermasterNetwork.Send(WorldAccess.Server, m); return true;
                        }
                        data.Set(RecruitmentVisitor.VisitorKey, false); data.Set(WorldAccess.OwnerKey, m.Player);
                        npc.ApplyConfiguration(m.Config, npc.DisplayName, false, m.Player);
                        ZDOMan.instance.ForceSendZDO(WorldAccess.Server, data.m_uid);
                    }
                }
                if (m.Error == null) { m.DataRevision = data.DataRevision; m.Config = data.GetString(WorldAccess.ConfigKey, ""); }
                m.Kind = "recruit_welcomed"; QuartermasterNetwork.Send(WorldAccess.Server, m); return true;
            }
            if (m.Kind == "recruit_cancelwelcome") {
                if (sender != WorldAccess.Server) return true;
                var data = WorldAccess.Data(m.Npc);
                if (!WorldAccess.IsNpc(data) || data.GetOwner() != WorldAccess.Self) m.Error = "Traveller owner unavailable.";
                else if (!IsVisitor(data)) {
                    if (data.GetLong(WorldAccess.OwnerKey, 0) != m.Player) m.Error = "Traveller joined another Viking.";
                    m.Config = data.GetString(WorldAccess.ConfigKey, ""); m.DataRevision = data.DataRevision;
                    m.Kind = "recruit_welcomed"; QuartermasterNetwork.Send(WorldAccess.Server, m); return true;
                } else {
                    var cancelled = data.GetString(RecruitmentVisitor.CancelledKey, "");
                    if (!cancelled.Contains("|" + m.Request + "|")) data.Set(RecruitmentVisitor.CancelledKey, cancelled + "|" + m.Request + "|");
                    ZDOMan.instance.ForceSendZDO(WorldAccess.Server, data.m_uid);
                }
                m.Kind = "recruit_cancelled"; QuartermasterNetwork.Send(WorldAccess.Server, m); return true;
            }
            if (m.Kind == "recruit_notice") {
                if (sender == WorldAccess.Server && Player.m_localPlayer) {
                    var board = BoardData(m.Chest);
                    if (board != null && Vector3.Distance(Player.m_localPlayer.transform.position, board.GetPosition()) <= 60 && MessageHud.instance)
                        MessageHud.instance.ShowMessage(MessageHud.MessageType.TopLeft, m.Data);
                }
                return true;
            }
            if (!ZNet.instance || !ZNet.instance.IsServer()) return true;
            if (m.Kind == "recruit_sitechecked") {
                RecruitmentProbe probe; var data = BoardData(m.Chest);
                if (data == null || !Probes.TryGetValue(m.Chest, out probe)) return true;
                if (!probe.Matches(sender, m.Chest, m.Request, data.GetLong(RecruitmentBoard.ArrivalKey, 0), Time.realtimeSinceStartup,
                        data.GetBool(RecruitmentBoard.ActiveKey, false), data.GetString(RecruitmentBoard.VisitorKey, "") != "")) return true;
                Probes.Remove(m.Chest); ProbeRetries[m.Chest] = Time.realtimeSinceStartup + 5;
                var sponsor = data.GetLong(RecruitmentBoard.SponsorKey, 0);
                if (Raid || !PlayersNear(data.GetPosition()) || !Connected(sender) || HasVisitor(m.Chest) ||
                        Settlers(sponsor) + Reserved(sponsor, m.Chest) >= RecruitmentRules.SettlerLimit) return true;
                if (sender != WorldAccess.Self && !QuartermasterNetwork.Nearby(sender, data, 60f)) return true;
                try {
                    var site = m.Error == null ? JsonConvert.DeserializeObject<RecruitmentSite>(m.Config ?? "null") : null;
                    if (site == null) {
                        var confirmed = ArrivalRoutes.Failed(m.Chest, Time.realtimeSinceStartup);
                        BoardStatus(data, confirmed ? m.Error ?? "Arrival route unavailable; retrying." : "Checking arrival routes; preparing navigation and retrying.");
                        return true;
                    }
                    ArrivalRoutes.Resolved(m.Chest);
                    if (!site.HasFire) { BoardStatus(data, "Light a fire within 10 metres of the board."); return true; }
                    if (!site.OnLand) { BoardStatus(data, "Place the board on land."); return true; }
                    var delta = site.Origin() - data.GetPosition();
                    if (!RecruitmentProbe.ValidSite(delta.x, delta.y, delta.z, Vector3.Distance(site.Approach(), data.GetPosition()))) {
                        BoardStatus(data, "Arrival route changed; checking again."); return true;
                    }
                    if (!SpawnAt(data, site, sender)) BoardStatus(data, "Traveller could not arrive; checking again.");
                } catch (Exception ex) { Plugin.Log.LogError("Recruitment arrival failed: " + ex); BoardStatus(data, "Arrival interrupted; retrying safely."); }
                return true;
            }
            if (m.Kind == "recruit_cancelled") {
                Welcome welcome;
                if (!Welcomes.TryGetValue(m.Npc, out welcome) || welcome.Owner != sender || welcome.Request.Request != m.Request) return true;
                if (m.Error == null) {
                    Welcomes.Remove(m.Npc);
                    QuartermasterNetwork.Reply(welcome.Caller, welcome.Request, "Welcome was cancelled after its acknowledgement timed out. Please try again.");
                }
                return true;
            }
            if (m.Kind == "recruit_claimed") {
                Claim claim;
                if (!Claims.TryGetValue(m.Request, out claim)) return true;
                if (claim.Owner != sender || claim.Request.Chest != m.Chest) return true;
                Claims.Remove(m.Request);
                var data = BoardData(m.Chest);
                var error = m.Error;
                if (data == null) error = "The recruitment board is gone.";
                if (error == null && !m.OwnershipGranted) error = "Board ownership was not acknowledged. Please retry.";
                if (data != null && m.OwnershipGranted) {
                    try {
                        data.SetOwner(WorldAccess.Self);
                        // The inventory acknowledgement can outrun the native full-ZDO packet.
                        // Publish above its revision so the former owner accepts the host's commit.
                        data.DataRevision = Math.Max(data.DataRevision, m.DataRevision);
                        // Preserve the closed owner's latest items even when Start is rejected below.
                        StoreOfferings(data, WorldAccess.Serialize(WorldAccess.Inventory(m.Data, 2, 1)));
                        if (error == null) error = claim.Aborted ? "Start was cancelled after its ownership acknowledgement timed out. No food was consumed." :
                            Start(claim.Caller, data, m.Data, JsonConvert.DeserializeObject<RecruitmentSite>(m.Config ?? "null"));
                    } catch (Exception ex) { Plugin.Log.LogError("Recruitment payment failed: " + ex); error = "Offerings could not be checked. Please retry."; }
                }
                if (data != null) {
                    if (m.OwnershipGranted) { data.Set(RecruitmentBoard.BusyKey, ""); ReturnBoardOwnership(data, claim.Owner); }
                    SyncClaim(claim, data);
                }
                QuartermasterNetwork.Reply(claim.Caller, claim.Request, error); return true;
            }
            if (m.Kind == "recruit_welcomed") {
                Welcome welcome;
                if (!Welcomes.TryGetValue(m.Npc, out welcome) || welcome.Owner != sender || welcome.Request.Request != m.Request) return true;
                var data = WorldAccess.Data(m.Npc);
                if (m.Error == null) {
                    if (data == null || m.Chest != welcome.Board || m.Player != welcome.Player || m.Config != welcome.Config) return true;
                    if (IsVisitor(data)) {
                        if (data.GetBool(RecruitmentVisitor.LeavingKey, false) || data.GetLong(RecruitmentVisitor.SponsorKey, 0) != welcome.Player ||
                            data.GetString(RecruitmentVisitor.BoardKey, "") != welcome.Board) return true;
                        // The owner ACK carries the host-authored conversion. Persist it before
                        // releasing the reservation/board, even if its queued ZDO never arrives.
                        data.DataRevision = Math.Max(data.DataRevision, m.DataRevision);
                        data.Set(RecruitmentVisitor.VisitorKey, false); data.Set(WorldAccess.OwnerKey, welcome.Player);
                        data.Set(WorldAccess.ConfigKey, welcome.Config);
                        data.DataRevision = MultiplayerRules.PublishRevision(data.DataRevision, m.DataRevision);
                        WorldAccess.InvalidateAssignments(); ZDOMan.instance.ForceSendZDO(data.m_uid);
                    }
                    if (!MultiplayerRules.ConfirmWelcome(IsVisitor(data), welcome.Player, data.GetLong(WorldAccess.OwnerKey, 0), welcome.Config, m.Config)) return true;
                }
                Welcomes.Remove(m.Npc);
                if (m.Error == null) FinishWelcome(welcome.Board, m.Npc);
                QuartermasterNetwork.Reply(welcome.Caller, welcome.Request, m.Error); return true;
            }
            if (m.Kind == "recruit_welcome" || m.Kind == "recruit_decline") { VisitorAction(sender, m); return true; }
            if (m.Kind != "recruit_start" && m.Kind != "recruit_pause") { QuartermasterNetwork.Reply(sender, m, "Unknown recruitment action."); return true; }
            var boardData = BoardData(m.Chest);
            var accessError = BoardAccessError(sender, boardData);
            if (accessError != null) {
                Plugin.Log.LogWarning("Recruitment access rejected for board " + m.Chest + ": " + accessError);
                QuartermasterNetwork.Reply(sender, m, accessError); return true;
            }
            if (Claims.Values.Any(c => c.Request.Chest == m.Chest)) { QuartermasterNetwork.Reply(sender, m, "Checking offerings. Please wait."); return true; }
            if (m.Kind == "recruit_pause") {
                Probes.Remove(m.Chest); ProbeRetries.Remove(m.Chest); ArrivalRoutes.Resolved(m.Chest);
                if (boardData.GetBool(RecruitmentBoard.ActiveKey, false)) {
                    boardData.SetOwner(WorldAccess.Self);
                    boardData.Set(RecruitmentBoard.RemainingKey, (long)Math.Max(0, boardData.GetLong(RecruitmentBoard.ArrivalKey, 0) - Now));
                    boardData.Set(RecruitmentBoard.ActiveKey, false); ReturnBoardOwnership(boardData, sender);
                }
                QuartermasterNetwork.Reply(sender, m); return true;
            }
            var owner = boardData.GetOwner();
            if (owner == 0 || !Connected(owner) || (owner == WorldAccess.Self && !WorldAccess.Object(m.Chest))) {
                owner = sender; boardData.SetOwner(owner); ZDOMan.instance.ForceSendZDO(owner, boardData.m_uid);
            }
            // Pending requests are serialized here; do not rewrite a foreign/open container's ZDO.
            Claims[m.Request] = new Claim { Caller = sender, Owner = owner, Player = boardData.GetBool(RecruitmentBoard.PaidKey, false) ? boardData.GetLong(RecruitmentBoard.SponsorKey, QuartermasterNetwork.PlayerId(sender)) : QuartermasterNetwork.PlayerId(sender), Request = m, Expires = Time.realtimeSinceStartup + 10 };
            Claims[m.Request].Peers.Add(owner);
            QuartermasterNetwork.Send(owner, new QuartermasterMessage { Kind = "recruit_claim", Chest = m.Chest, Request = m.Request });
            return true;
        }
        private static string Start(long caller, ZDO data, string snapshot, RecruitmentSite site)
        {
            var actor = QuartermasterNetwork.PlayerId(caller); var id = WorldAccess.Key(data.m_uid);
            var accessError = BoardAccessError(caller, data);
            if (accessError != null) return accessError;
            if (site == null) return "Local board conditions are unavailable. Retry shortly.";
            if (!site.OnLand) return "Place the board on land.";
            var paid = data.GetBool(RecruitmentBoard.PaidKey, false);
            var player = paid ? data.GetLong(RecruitmentBoard.SponsorKey, actor) : actor;
            var plan = WorldAccess.Inventory(snapshot, 2, 1);
            if (!RecruitmentRules.CanStart(data.GetBool(RecruitmentBoard.ActiveKey, false), data.GetString(RecruitmentBoard.VisitorKey, "") != "" || HasVisitor(id), data.GetLong(RecruitmentBoard.CooldownKey, 0) > Now,
                    Settlers(player) + Reserved(player, id), site.HasFire, paid ? RecruitmentRules.FoodCost : Food(plan))) {
                if (data.GetBool(RecruitmentBoard.ActiveKey, false)) return "Recruitment is already active.";
                if (data.GetString(RecruitmentBoard.VisitorKey, "") != "" || HasVisitor(id)) return "Speak to the waiting traveller before inviting another.";
                if (data.GetLong(RecruitmentBoard.CooldownKey, 0) > Now) return "The board is resting between invitations. Check its cooldown.";
                if (Settlers(player) + Reserved(player, id) >= RecruitmentRules.SettlerLimit) return "Settler limit reached: 3 per Viking, including existing settlers and pending invitations.";
                if (!site.HasFire) return "Light a fire within 10 metres of the board.";
                return "Add 3 raspberries to Food offerings, close the inventory, then start.";
            }
            if (!paid) {
                int remaining = RecruitmentRules.FoodCost;
                foreach (var item in plan.GetAllItems().Where(i => WorldAccess.ItemPrefab(i) == "Raspberry").ToArray()) {
                    int take = Math.Min(remaining, item.m_stack);
                    if (!plan.RemoveItem(item, take)) return "Offerings changed. Please try again.";
                    remaining -= take; if (remaining == 0) break;
                }
                if (remaining != 0) return "Add 3 raspberries to the food offerings.";
            }
            // Native inventory bytes are canonical even when the host has no Container object here.
            StoreOfferings(data, WorldAccess.Serialize(plan));
            data.Set(RecruitmentBoard.SponsorKey, player); data.Set(RecruitmentBoard.PaidKey, true);
            var wait = paid ? Math.Max(0, data.GetLong(RecruitmentBoard.RemainingKey, RecruitmentRules.MinWaitSeconds)) : UnityEngine.Random.Range(RecruitmentRules.MinWaitSeconds, RecruitmentRules.MaxWaitSeconds + 1);
            data.Set(RecruitmentBoard.ArrivalKey, (long)(paid ? Now + wait : RecruitmentRules.ArrivalAt(Now, (int)wait))); data.Set(RecruitmentBoard.ActiveKey, true);
            data.Set(RecruitmentBoard.StatusKey, "Watching for a traveller");
            ZDOMan.instance.ForceSendZDO(data.m_uid); return null;
        }
        private static void VisitorAction(long caller, QuartermasterMessage m)
        {
            var data = WorldAccess.Data(m.Npc); var actor = QuartermasterNetwork.PlayerId(caller);
            if (!WorldAccess.IsNpc(data) || !NpcCommandRules.CanOrder(actor, QuartermasterNetwork.Nearby(caller, data))) { QuartermasterNetwork.Reply(caller, m, "A nearby player must speak to the traveller."); return; }
            if (!IsVisitor(data)) {
                QuartermasterNetwork.Reply(caller, m, m.Kind == "recruit_welcome" ? null : "This traveller is no longer available."); return;
            }
            var player = data.GetLong(RecruitmentVisitor.SponsorKey, actor); // Attribution only; every nearby player may decide.
            if (Welcomes.ContainsKey(m.Npc)) { QuartermasterNetwork.Reply(caller, m, "This invitation is being accepted. Please wait."); return; }
            if (data.GetBool(RecruitmentVisitor.LeavingKey, false) || RecruitmentRules.VisitorExpired(Now, data.GetLong(RecruitmentVisitor.ExpiryKey, 0))) { QuartermasterNetwork.Reply(caller, m, "The traveller is already departing."); return; }
            var boardId = data.GetString(RecruitmentVisitor.BoardKey, ""); var board = BoardData(boardId); string reason;
            if (board == null || !WorldAccess.WardAccess(board, actor, out reason)) { QuartermasterNetwork.Reply(caller, m, "The board is missing or its ward denies access."); return; }
            if (board.GetString(RecruitmentBoard.VisitorKey, "") != m.Npc) { QuartermasterNetwork.Reply(caller, m, "This traveller is no longer linked to the invitation."); return; }
            if (m.Kind == "recruit_decline") { Depart(data); QuartermasterNetwork.Reply(caller, m); return; }
            if (!RecruitmentRules.CanWelcome(Settlers(player), PendingWelcomes(player))) { QuartermasterNetwork.Reply(caller, m, "Settler limit reached (3 per Viking), including welcomes being confirmed."); return; }
            var owner = data.GetOwner(); if (owner == 0) { QuartermasterNetwork.Reply(caller, m, "Traveller owner unavailable. Move closer and retry."); return; }
            var initial = new QuartermasterConfig { HasHome = true, HomeX = board.GetPosition().x, HomeY = board.GetPosition().y,
                HomeZ = board.GetPosition().z, AccessPlayerId = actor, Enabled = false, Revision = 1 };
            var config = JsonConvert.SerializeObject(initial);
            Welcomes[m.Npc] = new Welcome { Caller = caller, Owner = owner, Player = player, AccessPlayer = actor, Config = config, Board = boardId, Request = m, Expires = Time.realtimeSinceStartup + 10 };
            QuartermasterNetwork.Send(owner, new QuartermasterMessage { Kind = "recruit_applywelcome", Request = m.Request, Npc = m.Npc, Chest = boardId, Player = player, AccessPlayer = actor, Config = config });
        }
        private static void FinishWelcome(string boardId, string npc)
        {
            var board = BoardData(boardId);
            if (board != null && board.GetString(RecruitmentBoard.VisitorKey, "") == npc) {
                var owner = board.GetOwner(); board.SetOwner(WorldAccess.Self); board.Set(RecruitmentBoard.VisitorKey, ""); ReturnBoardOwnership(board, owner);
            }
        }
        private static void Depart(ZDO data)
        {
            if (!IsVisitor(data)) return;
            var owner = data.GetOwner(); data.SetOwner(WorldAccess.Self);
            data.Set(RecruitmentVisitor.LeavingKey, true); data.Set(RecruitmentVisitor.ExpiryKey, (long)(Now + 30));
            FinishWelcome(data.GetString(RecruitmentVisitor.BoardKey, ""), WorldAccess.Key(data.m_uid)); ReturnBoardOwnership(data, owner);
        }
        internal static void Tick()
        {
            if (ZNet.instance && ZNetScene.instance) { TickLocalClaims(); TickHandoffs(); }
            if (!ZNet.instance || !ZNet.instance.IsServer() || !ZNetScene.instance || Time.realtimeSinceStartup < nextTick) return;
            nextTick = Time.realtimeSinceStartup + 1;
            foreach (var pair in Claims.Where(p => Time.realtimeSinceStartup > p.Value.Expires).ToArray()) {
                var claim = pair.Value;
                if (!claim.Aborted) { claim.Aborted = true; QuartermasterNetwork.Reply(claim.Caller, claim.Request, "Ownership check timed out. Cancelling safely; check the board shortly."); }
                claim.Expires = Time.realtimeSinceStartup + 5;
                var data = BoardData(claim.Request.Chest);
                if (data == null) { Claims.Remove(pair.Key); continue; }
                // Keep offerings locked until a current owner acknowledges the cancelled snapshot.
                var owner = data.GetOwner();
                if (owner == 0 || !Connected(owner) || (owner == WorldAccess.Self && !WorldAccess.Object(claim.Request.Chest))) {
                    owner = LocalWorldPeer(data); if (owner == 0) continue;
                    data.SetOwner(owner); ZDOMan.instance.ForceSendZDO(owner, data.m_uid);
                }
                claim.Owner = owner;
                claim.Peers.Add(owner);
                QuartermasterNetwork.Send(owner, new QuartermasterMessage { Kind = "recruit_claim", Chest = claim.Request.Chest, Request = pair.Key });
            }
            foreach (var pair in Probes.Where(p => Time.realtimeSinceStartup > p.Value.Expires).ToArray()) {
                Probes.Remove(pair.Key); ProbeRetries[pair.Key] = Time.realtimeSinceStartup + 5;
                var data = BoardData(pair.Key); if (data != null) BoardStatus(data, "Waiting for a nearby player to check the arrival route; retrying.");
            }
            foreach (var pair in Welcomes.Where(p => Time.realtimeSinceStartup > p.Value.Expires).ToArray()) {
                var data = WorldAccess.Data(pair.Key);
                var success = data != null && !IsVisitor(data) && data.GetLong(WorldAccess.OwnerKey, 0) == pair.Value.Player;
                if (success || data == null || !IsVisitor(data)) {
                    Welcomes.Remove(pair.Key);
                    if (success) FinishWelcome(data.GetString(RecruitmentVisitor.BoardKey, ""), pair.Key);
                    QuartermasterNetwork.Reply(pair.Value.Caller, pair.Value.Request, success ? null : "Traveller no longer available.");
                } else {
                    // Keep capacity reserved until the current owner conclusively cancels or confirms.
                    // Persist cancellation before acknowledging, so a delayed old apply cannot adopt later.
                    pair.Value.Expires = Time.realtimeSinceStartup + 5;
                    if (data.GetOwner() == 0) data.SetOwner(WorldAccess.Self);
                    pair.Value.Owner = data.GetOwner();
                    QuartermasterNetwork.Send(pair.Value.Owner, new QuartermasterMessage { Kind = "recruit_cancelwelcome", Npc = pair.Key,
                        Chest = data.GetString(RecruitmentVisitor.BoardKey, ""), Request = pair.Value.Request.Request, Player = data.GetLong(RecruitmentVisitor.SponsorKey, 0) });
                }
            }
            foreach (var visitor in All(Plugin.PrefabName).Where(IsVisitor)) {
                var id = WorldAccess.Key(visitor.m_uid); if (Welcomes.ContainsKey(id)) continue;
                if (!WorldAccess.IsPersistentKey(visitor.GetString(RecruitmentVisitor.BoardKey, ""))) continue;
                var linkedBoard = BoardData(visitor.GetString(RecruitmentVisitor.BoardKey, ""));
                if (!visitor.GetBool(RecruitmentVisitor.LeavingKey, false) && linkedBoard != null) {
                    var linkedVisitor = linkedBoard.GetString(RecruitmentBoard.VisitorKey, "");
                    if (linkedVisitor == "") {
                        // Recover a save taken after traveller creation but before its board was updated.
                        linkedBoard.SetOwner(WorldAccess.Self); linkedBoard.Set(RecruitmentBoard.VisitorKey, id);
                        linkedBoard.Set(RecruitmentBoard.ActiveKey, false); linkedBoard.Set(RecruitmentBoard.PaidKey, false);
                        linkedBoard.Set(RecruitmentBoard.CooldownKey, Math.Max(linkedBoard.GetLong(RecruitmentBoard.CooldownKey, 0), visitor.GetLong(RecruitmentVisitor.ExpiryKey, 0) + RecruitmentRules.CooldownSeconds - RecruitmentRules.VisitorLifetimeSeconds));
                        ReturnBoardOwnership(linkedBoard);
                    } else if (linkedVisitor != id) { Depart(visitor); continue; }
                }
                if (!visitor.GetBool(RecruitmentVisitor.LeavingKey, false) && (BoardData(visitor.GetString(RecruitmentVisitor.BoardKey, "")) == null || RecruitmentRules.VisitorExpired(Now, visitor.GetLong(RecruitmentVisitor.ExpiryKey, 0)))) Depart(visitor);
                else if (visitor.GetBool(RecruitmentVisitor.LeavingKey, false) && RecruitmentRules.VisitorExpired(Now, visitor.GetLong(RecruitmentVisitor.ExpiryKey, 0))) {
                    visitor.SetOwner(WorldAccess.Self); var obj = WorldAccess.Object(id);
                    if (obj) ZNetScene.instance.Destroy(obj); else ZDOMan.instance.DestroyZDO(visitor);
                }
            }
            foreach (var data in All(RecruitmentBoard.PrefabName)) {
                var id = WorldAccess.Key(data.m_uid);
                if (data.GetString(RecruitmentBoard.BusyKey, "") != "" && !Claims.Values.Any(c => c.Request.Chest == id)) { data.Set(RecruitmentBoard.BusyKey, ""); ReturnBoardOwnership(data); }
                var visitorId = data.GetString(RecruitmentBoard.VisitorKey, "");
                if (visitorId != "") {
                    if (!WorldAccess.IsPersistentKey(visitorId)) { BoardStatus(data, "Legacy invitation link retained; recovery needed before recruiting."); continue; }
                    var visitor = WorldAccess.Data(visitorId);
                    if (visitor == null || !IsVisitor(visitor)) { data.Set(RecruitmentBoard.VisitorKey, ""); ReturnBoardOwnership(data); }
                    continue;
                }
                if (!data.GetBool(RecruitmentBoard.ActiveKey, false) || data.GetLong(RecruitmentBoard.ArrivalKey, 0) > Now || Probes.ContainsKey(id)) continue;
                var sponsor = data.GetLong(RecruitmentBoard.SponsorKey, 0);
                // Fire/terrain checks belong to a peer that actually has this base loaded.
                if (!RecruitmentRules.CanArrive(Now, data.GetLong(RecruitmentBoard.ArrivalKey, 0), Raid, PlayersNear(data.GetPosition()), true, Settlers(sponsor) + Reserved(sponsor, id))) {
                    BoardStatus(data, "Waiting for any player within 60 m, a free settler place and an end to raids"); continue;
                }
                float retry; if (ProbeRetries.TryGetValue(id, out retry) && Time.realtimeSinceStartup < retry) continue;
                var peer = LocalWorldPeer(data); if (peer == 0) continue;
                var probe = new RecruitmentProbe(id, Guid.NewGuid().ToString("N"), peer, data.GetLong(RecruitmentBoard.ArrivalKey, 0), Time.realtimeSinceStartup + 10);
                Probes[id] = probe;
                QuartermasterNetwork.Send(peer, new QuartermasterMessage { Kind = "recruit_site", Chest = id, Request = probe.Request });
            }
            ArrivalRoutes.Prune(Time.realtimeSinceStartup);
            foreach (var id in ProbeRetries.Keys.Where(k => BoardData(k) == null).ToArray()) ProbeRetries.Remove(id);
        }
        private static bool SpawnAt(ZDO boardData, RecruitmentSite site, long simulationPeer)
        {
            var prefab = ZNetScene.instance.GetPrefab(Plugin.PrefabName);
            if (!prefab || !ObjectDB.instance || !Connected(simulationPeer)) return false;
            var boardId = WorldAccess.Key(boardData.m_uid); var origin = site.Origin(); var approach = site.Approach();
            var obj = UnityEngine.Object.Instantiate(prefab, origin, Quaternion.LookRotation((boardData.GetPosition() - origin).normalized));
            var published = false;
            try {
                var npc = obj.GetComponent<Quartermaster>(); var view = obj.GetComponent<ZNetView>();
                if (!npc || !view || !view.IsValid() || !view.IsOwner()) return false;
                var data = view.GetZDO();
                data.Set(RecruitmentVisitor.VisitorKey, true); data.Set(RecruitmentVisitor.BoardKey, boardId); data.Set(RecruitmentVisitor.SponsorKey, boardData.GetLong(RecruitmentBoard.SponsorKey, 0));
                data.Set(RecruitmentVisitor.ExpiryKey, (long)(Now + RecruitmentRules.VisitorLifetimeSeconds)); data.Set(RecruitmentVisitor.OriginKey, origin); data.Set(RecruitmentVisitor.ApproachKey, approach);
                var ai = obj.GetComponent<MonsterAI>(); ai.SetHuntPlayer(false); ai.SetDespawnInDay(false); ai.SetEventCreature(false); ai.MakeTame();
                var appearance = obj.GetComponent<VikingAppearance>(); if (appearance) appearance.InitializeOnce();
                var look = data.GetInt(VikingAppearance.PresetKey, 0);
                var displayName = AppearancePresets.Get(Mathf.Clamp(look, 0, AppearancePresets.Count - 1)).Name;
                // Generated names have no player author. The native Tameable.SetText
                // path requires a signed-in local platform user, absent on a dedicated server.
                data.Set(ZDOVars.s_tamedName, displayName);
                data.Set(ZDOVars.s_tamedNameAuthor, "");
                boardData.SetOwner(WorldAccess.Self); boardData.Set(RecruitmentBoard.ActiveKey, false); boardData.Set(RecruitmentBoard.PaidKey, false);
                boardData.Set(RecruitmentBoard.VisitorKey, npc.Id); boardData.Set(RecruitmentBoard.CooldownKey, (long)(Now + RecruitmentRules.CooldownSeconds));
                data.SetOwner(simulationPeer); published = true;
                ReturnBoardOwnership(boardData, simulationPeer); ZDOMan.instance.ForceSendZDO(data.m_uid);
                if (simulationPeer != WorldAccess.Self) ZDOMan.instance.ForceSendZDO(simulationPeer, data.m_uid);
                var message = new QuartermasterMessage { Kind = "recruit_notice", Chest = boardId, Data = displayName + " has followed your notice. A traveller is approaching." };
                QuartermasterNetwork.Send(WorldAccess.Self, message); foreach (var peer in ZNet.instance.GetPeers()) QuartermasterNetwork.Send(peer.m_uid, message);
                return true;
            } finally {
                if (obj && (!published || simulationPeer != WorldAccess.Self)) {
                    var view = obj.GetComponent<ZNetView>();
                    // Published remote visitors keep their ZDO; failed creations are deleted completely.
                    if (view && view.IsValid()) {
                        if (!published) view.GetZDO().SetOwner(WorldAccess.Self);
                        ZNetScene.instance.Destroy(obj);
                    } else UnityEngine.Object.Destroy(obj);
                }
            }
        }
    }
}
