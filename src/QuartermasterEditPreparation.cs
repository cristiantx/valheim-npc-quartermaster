using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace ValheimNpcCompanions
{
    internal static partial class QuartermasterNetwork
    {
        private sealed class EditPreparation
        {
            internal long Caller, Owner;
            internal QuartermasterMessage Message;
            internal float Expires, RetryAt;
            internal string Attempt, LastError;
            internal ushort OwnerRevision;
            internal bool Acknowledged;
            internal string Config, Act;
            internal uint Revision;
        }
        private static readonly Dictionary<string, EditPreparation> EditPreparations = new Dictionary<string, EditPreparation>();

        private static void BeginEditPreparation(long caller, QuartermasterMessage message, ZDO npc)
        {
            if (EditPreparations.ContainsKey(message.Npc) || FunBusy(message.Npc)) {
                Reply(caller, message, "An act or editor request is still syncing. Try again shortly."); return;
            }
            var pending = new EditPreparation { Caller = caller, Message = message, Expires = Time.realtimeSinceStartup + 10f };
            EditPreparations[message.Npc] = pending;
            // Reserve before asking the owner to restore its temporary act pause. All existing
            // editor guards stop movement, new transfers, guard orders and further acts here.
            Editors[message.Npc] = new Editor { Peer = caller, Token = message.Token, Chest = message.Chest, Expires = pending.Expires + 2f };
            SendEditPreparation(pending, npc);
        }

        private static void SendEditPreparation(EditPreparation pending, ZDO npc)
        {
            pending.Owner = npc.GetOwner();
            pending.OwnerRevision = npc.OwnerRevision;
            pending.Acknowledged = false;
            pending.Attempt = Guid.NewGuid().ToString("N");
            pending.RetryAt = Time.realtimeSinceStartup + 1.5f;
            // Refresh the editor reservation for a newly loaded owner before sending its request.
            BroadcastEditor(pending.Message.Npc, pending.Message.Token);
            if (pending.Owner == 0 || !Connected(pending.Owner)) {
                pending.LastError = "Simulation owner is unavailable.";
                return;
            }
            Send(pending.Owner, new QuartermasterMessage { Kind = "prepareedit", Npc = pending.Message.Npc,
                Request = pending.Attempt, Token = pending.Message.Token, Worker = pending.Caller,
                EditOwnerRevision = pending.OwnerRevision, SourceDeadline = ZNet.instance.GetTimeSeconds() + 1.5,
                Config = npc.GetString(WorldAccess.ConfigKey, ""), Data = npc.GetString(SettlerFun.StateKey, "") });
        }

        private static void EndEditPreparation(string npc, EditPreparation pending, string error)
        {
            EditPreparations.Remove(npc);
            Editor editor;
            if (Editors.TryGetValue(npc, out editor) && editor.Peer == pending.Caller && editor.Token == pending.Message.Token) {
                Editors.Remove(npc); BroadcastEditor(npc, "");
            }
            Reply(pending.Caller, pending.Message, error);
        }

        private static bool ReceiveEditPreparation(long sender, QuartermasterMessage message)
        {
            if (message.Kind == "prepareedit") {
                if (sender != WorldAccess.Server) return true;
                var obj = WorldAccess.Object(message.Npc);
                var worker = obj ? obj.GetComponent<Quartermaster>() : null;
                var data = WorldAccess.Data(message.Npc);
                Editor editor;
                if (!worker || !worker.IsOwner || data == null || data.OwnerRevision != message.EditOwnerRevision)
                    message.Error = "Settler ownership is syncing.";
                else if (worker.TransferPending)
                    message.Error = "Settler is waiting for an inventory transfer.";
                else if (ZNet.instance.GetTimeSeconds() > message.SourceDeadline ||
                    !Editors.TryGetValue(message.Npc, out editor) || editor.Peer != message.Worker || editor.Token != message.Token)
                    message.Error = "Editor reservation is syncing.";
                else {
                    if (!MultiplayerRules.EditPreparationSnapshotMatches(message.Config, data.GetString(WorldAccess.ConfigKey, ""),
                        message.Data, data.GetString(SettlerFun.StateKey, "")))
                        message.Error = "Settler activity changed while opening management. Please reopen.";
                    else {
                        worker.GetComponent<SettlerFun>().Cancel(true);
                        message.Config = data.GetString(WorldAccess.ConfigKey, "");
                        message.Data = data.GetString(SettlerFun.StateKey, "");
                        message.DataRevision = data.DataRevision;
                        ZDOMan.instance.ForceSendZDO(WorldAccess.Server, data.m_uid);
                    }
                }
                message.Kind = "editprepared"; Send(WorldAccess.Server, message); return true;
            }
            if (message.Kind == "editprepared") {
                if (!ZNet.instance || !ZNet.instance.IsServer()) return true;
                EditPreparation pending;
                var data = WorldAccess.Data(message.Npc);
                if (!EditPreparations.TryGetValue(message.Npc, out pending) || data == null ||
                    pending.Message.Token != message.Token ||
                    !MultiplayerRules.AcceptEditPreparation(pending.Attempt, message.Request, pending.Owner, sender,
                        data.GetOwner(), pending.OwnerRevision, message.EditOwnerRevision, data.OwnerRevision)) return true;
                if (message.Error != null) pending.LastError = message.Error;
                else {
                    pending.Acknowledged = true; pending.Config = message.Config; pending.Act = message.Data; pending.Revision = message.DataRevision;
                }
                return true;
            }
            // Cancelling an acquiring UI must invalidate proof before any late owner reply.
            if (message.Kind == "release" && ZNet.instance && ZNet.instance.IsServer()) {
                EditPreparation pending;
                if (EditPreparations.TryGetValue(message.Npc, out pending) && pending.Caller == sender && pending.Message.Token == message.Token) {
                    EndEditPreparation(message.Npc, pending, "Editing request cancelled."); return true;
                }
            }
            return false;
        }

        private static void TickEditPreparations()
        {
            if (!ZNet.instance || !ZNet.instance.IsServer()) return;
            foreach (var pair in EditPreparations.ToArray()) {
                var pending = pair.Value; var data = WorldAccess.Data(pair.Key); Editor editor;
                if (data == null || !Connected(pending.Caller) || !EditorNearby(pending.Caller, data, pending.Message.Chest) ||
                    !Editors.TryGetValue(pair.Key, out editor) || editor.Peer != pending.Caller || editor.Token != pending.Message.Token) {
                    EndEditPreparation(pair.Key, pending, "Editor preparation changed or timed out. Reopen management."); continue;
                }
                if (Time.realtimeSinceStartup > pending.Expires) {
                    Plugin.Log.LogWarning("Management preparation timed out for " + pair.Key + ": " + (pending.LastError ?? "Owner confirmation or replication delayed."));
                    EndEditPreparation(pair.Key, pending, "Settler is still syncing. Reopen management."); continue;
                }
                var ownerChanged = pending.Owner != data.GetOwner() || pending.OwnerRevision != data.OwnerRevision;
                var transferPending = Leases.Values.Any(lease => lease.Npc == pair.Key) || data.GetString(WorldAccess.JournalKey, "") != "";
                if (transferPending || ownerChanged || !MultiplayerRules.EditPreparationReady(pending.Acknowledged, pending.Owner, data.GetOwner(), pending.Revision, data.DataRevision,
                    pending.Config, data.GetString(WorldAccess.ConfigKey, ""), pending.Act, data.GetString(SettlerFun.StateKey, ""))) {
                    if (ownerChanged || Time.realtimeSinceStartup >= pending.RetryAt) SendEditPreparation(pending, data);
                    continue;
                }
                var config = WorldAccess.Config(data);
                var catalog = WorldAccess.RuleCatalog(config, pending.Message.Chest);
                editor.Rules = catalog; editor.NamingChests = new HashSet<string>(config.Chests.Select(c => c.Id), System.StringComparer.Ordinal);
                editor.Expires = Time.realtimeSinceStartup + 20f;
                EditPreparations.Remove(pair.Key);
                BroadcastEditor(pair.Key, editor.Token);
                pending.Message.Config = JsonConvert.SerializeObject(config);
                Reply(pending.Caller, pending.Message, null, JsonConvert.SerializeObject(catalog));
            }
        }
    }
}
