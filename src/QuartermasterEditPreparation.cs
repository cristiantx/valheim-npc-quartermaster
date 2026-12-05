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
            internal float Expires;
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
            if (npc.GetOwner() == 0) { Reply(caller, message, "Settler ownership is syncing. Try again shortly."); return; }
            var pending = new EditPreparation { Caller = caller, Owner = npc.GetOwner(), Message = message, Expires = Time.realtimeSinceStartup + 10f };
            EditPreparations[message.Npc] = pending;
            // Reserve before asking the owner to restore its temporary act pause. All existing
            // editor guards stop movement, new transfers, guard orders and further acts here.
            Editors[message.Npc] = new Editor { Peer = caller, Token = message.Token, Chest = message.Chest, Expires = pending.Expires + 2f };
            BroadcastEditor(message.Npc, message.Token);
            Send(pending.Owner, new QuartermasterMessage { Kind = "prepareedit", Npc = message.Npc,
                Request = message.Request, Token = message.Token, Worker = caller, SourceDeadline = ZNet.instance.GetTimeSeconds() + 9,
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
                Editor editor;
                if (!worker || !worker.IsOwner || worker.TransferPending || ZNet.instance.GetTimeSeconds() > message.SourceDeadline ||
                    !Editors.TryGetValue(message.Npc, out editor) || editor.Peer != message.Worker || editor.Token != message.Token)
                    message.Error = "Settler ownership or editor request changed. Reopen management.";
                else {
                    var data = WorldAccess.Data(message.Npc);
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
                if (!EditPreparations.TryGetValue(message.Npc, out pending) || pending.Owner != sender ||
                    pending.Message.Request != message.Request || pending.Message.Token != message.Token) return true;
                if (message.Error != null) EndEditPreparation(message.Npc, pending, message.Error);
                else {
                    pending.Acknowledged = true; pending.Config = message.Config; pending.Act = message.Data; pending.Revision = message.DataRevision;
                    TickEditPreparations();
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
                if (data == null || data.GetOwner() != pending.Owner || !Connected(pending.Caller) ||
                    Time.realtimeSinceStartup > pending.Expires || !EditorNearby(pending.Caller, data, pending.Message.Chest) ||
                    !Editors.TryGetValue(pair.Key, out editor) || editor.Peer != pending.Caller || editor.Token != pending.Message.Token) {
                    EndEditPreparation(pair.Key, pending, "Editor preparation changed or timed out. Reopen management."); continue;
                }
                if (!MultiplayerRules.EditPreparationReady(pending.Acknowledged, pending.Owner, data.GetOwner(), pending.Revision, data.DataRevision,
                    pending.Config, data.GetString(WorldAccess.ConfigKey, ""), pending.Act, data.GetString(SettlerFun.StateKey, ""))) continue;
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
