using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;

namespace ValheimNpcCompanions
{
    internal static partial class QuartermasterNetwork
    {
        private sealed class TransferRepair
        {
            internal long Caller, Owner;
            internal QuartermasterMessage Request;
            internal uint Revision;
            internal float Expires;
        }

        private static readonly Dictionary<string, TransferRepair> TransferRepairs = new Dictionary<string, TransferRepair>();

        private static bool IsTransferRepairAdmin(long sender)
        {
            if (sender == WorldAccess.Self) return Player.m_localPlayer && !ZNet.instance.IsDedicated();
            var peer = ZNet.instance.GetPeer(sender);
            return peer != null && peer.m_rpc != null && ZNet.instance.IsAdmin(peer.m_rpc.GetSocket().GetHostName());
        }

        private const string TransferRepairRpc = "Crist_Quartermaster_TransferRepair";

        [HarmonyPatch(typeof(ZNet), "OnNewConnection")]
        private static class RegisterTransferRepairRpc
        {
            private static void Postfix(ZNetPeer peer)
            {
                peer.m_rpc.Register<string>(TransferRepairRpc, ReceiveTransferRepairRpc);
            }
        }

        internal static void RequestTransferRepair(string npc, Action<QuartermasterMessage> callback)
        {
            var request = new QuartermasterMessage {
                Kind = "recovertransfer", Npc = npc, Request = Guid.NewGuid().ToString("N")
            };
            var server = WorldAccess.Server;
            if (server == 0) {
                callback(new QuartermasterMessage { Error = "Server connection unavailable." });
                return;
            }
            PendingRequests[request.Request] = new Pending { Callback = callback, Expires = Time.realtimeSinceStartup + 12f };
            SendTransferRepair(server, request);
        }

        private static void SendTransferRepair(long peer, QuartermasterMessage message)
        {
            if (peer == WorldAccess.Self) {
                HandleTransferRepair(peer, message);
                return;
            }
            var rpc = ZNet.instance.IsServer() ? ZNet.instance.GetPeer(peer)?.m_rpc : ZNet.instance.GetServerRPC();
            rpc?.Invoke(TransferRepairRpc, JsonConvert.SerializeObject(message));
        }

        private static void ReceiveTransferRepairRpc(ZRpc rpc, string json)
        {
            if (!ZNet.instance || string.IsNullOrEmpty(json) || json.Length > 2_000_000) return;
            try {
                var message = JsonConvert.DeserializeObject<QuartermasterMessage>(json);
                if (message == null) return;
                if (ZNet.instance.IsServer()) {
                    // Use the actual connection, not a sender ID carried in a routed packet.
                    var peer = ZNet.instance.GetPeers().FirstOrDefault(p => p.m_rpc == rpc && p.IsReady());
                    if (peer != null && message.Kind == "recovertransfer") HandleTransferRepair(peer.m_uid, message);
                } else if (rpc == ZNet.instance.GetServerRPC() &&
                    (message.Kind == "clearstalejournal" || message.Kind == "reply")) {
                    HandleTransferRepair(WorldAccess.Server, message);
                }
            } catch (Exception exception) {
                Plugin.Log.LogWarning("Transfer recovery RPC: " + exception.Message);
            }
        }

        private static void ReplyTransferRepair(long peer, QuartermasterMessage request, string error)
        {
            SendTransferRepair(peer, new QuartermasterMessage { Kind = "reply", Request = request.Request, Error = error });
        }

        private static void HandleTransferRepair(long sender, QuartermasterMessage message)
        {
            if (message.Kind == "reply") {
                if (message.Request != null && PendingRequests.TryGetValue(message.Request, out var pendingReply)) {
                    PendingRequests.Remove(message.Request);
                    pendingReply.Callback(message);
                }
                return;
            }
            if (message.Kind == "clearstalejournal") {
                if (sender != WorldAccess.Server || ZNet.instance.GetTimeSeconds() >= message.SourceDeadline) return;
                var obj = WorldAccess.Object(message.Npc);
                var worker = obj ? obj.GetComponent<Quartermaster>() : null;
                if (worker) worker.ClearStaleTransfer(message);
                return;
            }

            if (!ZNet.instance.IsServer() || string.IsNullOrEmpty(message.Npc) || string.IsNullOrEmpty(message.Request)) return;
            if (!IsTransferRepairAdmin(sender)) {
                ReplyTransferRepair(sender, message, "Only a server admin can recover transfers.");
                return;
            }

            var npc = WorldAccess.Data(message.Npc);
            if (!WorldAccess.IsNpc(npc) || !Nearby(sender, npc)) {
                ReplyTransferRepair(sender, message, "Move within 8 metres of the settler.");
                return;
            }
            if (TransferRepairs.ContainsKey(message.Npc) || Editors.ContainsKey(message.Npc) ||
                Leases.Values.Any(lease => lease.Npc == message.Npc) ||
                NativeTransfers.Values.Any(transfer => transfer.Message.Npc == message.Npc)) {
                ReplyTransferRepair(sender, message, "The settler is busy. Wait briefly and try again.");
                return;
            }

            var raw = npc.GetString(WorldAccess.JournalKey, "");
            var journal = ReadRepairJournal(raw);
            var error = TransferRepairError(npc, message.Npc, journal);
            if (error != null) { ReplyTransferRepair(sender, message, error); return; }
            var owner = npc.GetOwner();
            if (owner == 0 || !Connected(owner)) {
                ReplyTransferRepair(sender, message, "The settler's simulation owner is unavailable.");
                return;
            }
            TransferRepairs[message.Npc] = new TransferRepair {
                Caller = sender, Owner = owner, Request = message, Revision = npc.DataRevision,
                Expires = Time.realtimeSinceStartup + 8f
            };
            SendTransferRepair(owner, new QuartermasterMessage {
                Kind = "clearstalejournal", Npc = message.Npc, Data = raw,
                Token = npc.GetString(TransferProtocolRules.FinalizedKey, ""),
                TransferOwnerRevision = npc.OwnerRevision,
                SourceDeadline = ZNet.instance.GetTimeSeconds() + 5
            });
        }

        internal static TransferJournal ReadRepairJournal(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            try { return JsonConvert.DeserializeObject<TransferJournal>(raw); }
            catch (JsonException) { return null; }
        }

        internal static string TransferRepairError(ZDO npc, string npcId, TransferJournal journal)
        {
            if (journal == null || journal.Npc != npcId || string.IsNullOrEmpty(journal.Id) ||
                !WorldAccess.IsPersistentKey(journal.Chest))
                return "No identifiable pending transfer. Inventories were left intact.";

            var chest = WorldAccess.Data(journal.Chest);
            var chestItems = chest?.GetByteArray(ZDOVars.s_items, null);
            if (chestItems == null) return "The transfer chest is unavailable. Inventories were left intact.";
            if (IsReserved(journal.Chest)) return "The chest has a transfer reservation. Inventories were left intact.";

            var cargo = npc.GetString(WorldAccess.CargoKey, "");
            var inventory = Convert.ToBase64String(chestItems);
            if (!InventorySnapshots.IsReadable(cargo) || !InventorySnapshots.IsReadable(inventory) ||
                !InventorySnapshots.IsReadable(journal.BeforeCargo) || !InventorySnapshots.IsReadable(journal.AfterCargo) ||
                !InventorySnapshots.IsReadable(journal.BeforeChest) || !InventorySnapshots.IsReadable(journal.AfterChest))
                return "A transfer snapshot could not be read. Inventories were left intact.";

            var cargoMatches = InventorySnapshots.Equivalent(cargo, journal.BeforeCargo) ||
                InventorySnapshots.Equivalent(cargo, journal.AfterCargo);
            var chestMatches = InventorySnapshots.Equivalent(inventory, journal.BeforeChest) ||
                InventorySnapshots.Equivalent(inventory, journal.AfterChest);
            return TransferProtocolRules.CanDiscardStaleJournal(journal.Id,
                npc.GetString(TransferProtocolRules.FinalizedKey, ""),
                npc.GetString(WorldAccess.CommitKey, ""), chest.GetString(WorldAccess.CommitKey, ""),
                cargoMatches, chestMatches) ? null :
                "This journal may still be valid or incomplete. Inventories were left intact.";
        }

        private static void TickTransferRepairs()
        {
            foreach (var pair in TransferRepairs.ToArray()) {
                var repair = pair.Value;
                var npc = WorldAccess.Data(pair.Key);
                var cleared = npc != null && npc.GetOwner() == repair.Owner && npc.DataRevision > repair.Revision &&
                    npc.GetString(WorldAccess.JournalKey, "") == "";
                if (!cleared && Time.realtimeSinceStartup < repair.Expires) continue;
                TransferRepairs.Remove(pair.Key);
                ReplyTransferRepair(repair.Caller, repair.Request,
                    cleared ? null : "The owner did not confirm journal recovery. Reopen to check the current state.");
            }
        }
    }

    public sealed partial class Quartermaster
    {
        internal void ClearStaleTransfer(QuartermasterMessage message)
        {
            if (!IsOwner || pending || QuartermasterNetwork.IsEditing(Id)) return;
            var data = view.GetZDO();
            var raw = data.GetString(WorldAccess.JournalKey, "");
            if (data.OwnerRevision != message.TransferOwnerRevision || raw != message.Data ||
                data.GetString(TransferProtocolRules.FinalizedKey, "") != message.Token ||
                QuartermasterNetwork.TransferRepairError(data, Id, QuartermasterNetwork.ReadRepairJournal(raw)) != null)
                return;

            data.Set(WorldAccess.JournalKey, "");
            workEpoch++;
            grant = null;
            journal = null;
            recovering = false;
            nextScan = Time.time + 1f;
            SetStatus(ReadConfig().Enabled ? "Scanning" : "Paused");
            ZDOMan.instance.ForceSendZDO(WorldAccess.Server, data.m_uid);
        }
    }
}
