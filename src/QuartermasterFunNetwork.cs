using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace ValheimNpcCompanions
{
    internal static partial class QuartermasterNetwork
    {
        private sealed class FunRequest { internal long Caller, Owner, ProbeOwner; internal QuartermasterMessage Message, Observed; internal float Expires, ProbeAt; internal bool Applied, Reported; internal uint Revision; }
        private static readonly Dictionary<string, FunRequest> FunRequests = new Dictionary<string, FunRequest>();
        private static bool FunBusy(string npc) { return FunRequests.Values.Any(p => p.Message.Npc == npc); }
        internal static void RequestFun(Quartermaster npc, string action, long targetPlayerId, string phrase, Action<QuartermasterMessage> callback)
        { Request(new QuartermasterMessage { Kind = "fun", Npc = npc ? npc.Id : "", Data = action, Player = targetPlayerId, Name = phrase ?? "" }, callback); }
        private static bool ReceiveFun(long sender, QuartermasterMessage m)
        {
            if (m.Kind == "funprobe") {
                if (sender != WorldAccess.Server || ZNet.instance.GetTimeSeconds() <= m.SourceDeadline + 1) return true;
                var proof = WorldAccess.Data(m.Npc);
                if (proof == null || proof.GetOwner() != WorldAccess.Self) return true;
                m.DataRevision = proof.DataRevision; m.Token = proof.GetString(SettlerFun.OperationKey, "");
                m.Config = proof.GetString(WorldAccess.ConfigKey, ""); m.Data = proof.GetString(SettlerFun.StateKey, "");
                ZDOMan.instance.ForceSendZDO(WorldAccess.Server, proof.m_uid);
                m.Kind = "funobserved"; Send(WorldAccess.Server, m); return true;
            }
            if (m.Kind == "applyfun") {
                if (sender != WorldAccess.Server) return true;
                var obj = WorldAccess.Object(m.Npc); var fun = obj ? obj.GetComponent<SettlerFun>() : null;
                m.Error = fun ? fun.ApplyOrder(m) : "Settler unavailable.";
                var data = WorldAccess.Data(m.Npc); if (data != null) m.DataRevision = data.DataRevision;
                m.Kind = "funapplied"; Send(WorldAccess.Server, m); return true;
            }
            if (m.Kind != "fun" && m.Kind != "funapplied" && m.Kind != "funobserved") return false;
            if (!ZNet.instance || !ZNet.instance.IsServer()) return true;
            if (m.Kind == "funobserved") {
                FunRequest observed;
                if (FunRequests.TryGetValue(m.Request, out observed) && observed.ProbeOwner == sender && observed.Message.Npc == m.Npc) observed.Observed = m;
                return true;
            }
            if (m.Kind == "funapplied") {
                FunRequest pending;
                if (!FunRequests.TryGetValue(m.Request, out pending) || pending.Owner != sender || pending.Message.Npc != m.Npc) return true;
                if (m.Error != null) { FunRequests.Remove(m.Request); Reply(pending.Caller, pending.Message, m.Error); }
                else { pending.Applied = true; pending.Revision = m.DataRevision; TickFun(); }
                return true;
            }
            var npc = WorldAccess.Data(m.Npc);
            if (!WorldAccess.IsNpc(npc) || !StableReferences.Ready(m.Npc) || npc.GetBool(RecruitmentVisitor.VisitorKey, false)) { Reply(sender, m, "Welcome and load this settler first."); return true; }
            var busy = Editors.ContainsKey(m.Npc) || FunBusy(m.Npc) || ConfigurationRequests.Values.Any(r => r.Message.Npc == m.Npc) || GuardRequests.Values.Any(r => r.Message.Npc == m.Npc) ||
                Leases.Values.Any(l => l.Npc == m.Npc) || npc.GetString(WorldAccess.JournalKey, "") != "";
            if (!SettlerFunRules.CanOrder(sender == WorldAccess.Server && PlayerId(sender) != 0, Nearby(sender, npc), busy,
                npc.GetBool(WorldAccess.GuardKey, false) || npc.GetString(AlarmResponder.AlarmKey, "") != ""))
            { Reply(sender, m, "Host only. Stay nearby and finish editing, transfers or defense first."); return true; }
            if (!SettlerFunRules.ValidAction(m.Data) || (m.Data == "follow" || m.Data == "say") && !SettlerFunRules.ValidPhrase(m.Name)) { Reply(sender, m, "Choose an act and enter a plain-text phrase of 1–120 characters."); return true; }
            if (npc.GetOwner() == 0) { Reply(sender, m, "Settler is syncing. Move closer and retry."); return true; }
            m.Revision = WorldAccess.Config(npc).Revision;
            m.SourceDeadline = ZNet.instance.GetTimeSeconds() + 6;
            FunRequests[m.Request] = new FunRequest { Caller = sender, Owner = npc.GetOwner(), Message = m, Expires = Time.realtimeSinceStartup + 10 };
            var apply = Newtonsoft.Json.JsonConvert.DeserializeObject<QuartermasterMessage>(Newtonsoft.Json.JsonConvert.SerializeObject(m));
            apply.Kind = "applyfun"; Send(npc.GetOwner(), apply); return true;
        }
        private static void TickFun()
        {
            if (!ZNet.instance || !ZNet.instance.IsServer()) return;
            foreach (var pair in FunRequests.ToArray()) {
                var pending = pair.Value; var data = WorldAccess.Data(pending.Message.Npc);
                if (pending.Applied && data != null && data.DataRevision >= pending.Revision && data.GetString(SettlerFun.OperationKey, "") == pending.Message.Request) {
                    FunRequests.Remove(pair.Key); Reply(pending.Caller, pending.Message);
                } else if (pending.Observed != null && data != null && data.GetOwner() == pending.ProbeOwner && data.DataRevision >= pending.Observed.DataRevision &&
                    data.GetString(SettlerFun.OperationKey, "") == pending.Observed.Token && data.GetString(WorldAccess.ConfigKey, "") == pending.Observed.Config && data.GetString(SettlerFun.StateKey, "") == pending.Observed.Data) {
                    FunRequests.Remove(pair.Key); Reply(pending.Caller, pending.Message, pending.Observed.Token == pending.Message.Request ? null : "Act expired without applying. Retry it.");
                } else if (Time.realtimeSinceStartup > pending.Expires && ZNet.instance.GetTimeSeconds() > pending.Message.SourceDeadline + 4) {
                    if (!pending.Reported) { pending.Reported = true; Reply(pending.Caller, pending.Message, "Act is still syncing. Check the settler before retrying."); }
                    if (data != null && data.GetOwner() != 0 && Time.realtimeSinceStartup >= pending.ProbeAt) {
                        pending.ProbeAt = Time.realtimeSinceStartup + 2; pending.ProbeOwner = data.GetOwner();
                        Send(pending.ProbeOwner, new QuartermasterMessage { Kind = "funprobe", Request = pending.Message.Request, Npc = pending.Message.Npc, SourceDeadline = pending.Message.SourceDeadline });
                    }
                }
            }
        }
    }
}
