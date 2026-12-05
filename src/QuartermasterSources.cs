using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace ValheimNpcCompanions
{
    internal static partial class QuartermasterNetwork
    {
        private sealed class SourceChange {
            internal long Caller, Owner, ProbeOwner;
            internal QuartermasterMessage Message, Observed;
            internal bool Applied, Reported;
            internal uint Revision;
            internal float ProbeAt;
        }
        private static readonly Dictionary<string, SourceChange> SourceChanges = new Dictionary<string, SourceChange>(StringComparer.Ordinal);
        private static bool SourceConfigSaving(string chest)
        { return ConfigurationRequests.Values.Any(r => WorldAccess.Config(WorldAccess.Data(r.Message.Npc)).Chests.Any(c => c.Id == chest) || Newtonsoft.Json.JsonConvert.DeserializeObject<QuartermasterConfig>(r.Message.Config).Chests.Any(c => c.Id == chest)); }
        private static bool ReceiveSources(long sender, QuartermasterMessage m)
        {
            if (m.Kind == "sourceprobe") {
                if (sender != WorldAccess.Server || ZNet.instance.GetTimeSeconds() <= m.SourceDeadline + 1) return true;
                var probeData = WorldAccess.Data(m.Chest);
                if (probeData == null || probeData.GetOwner() != WorldAccess.Self) return true;
                m.DataRevision = probeData.DataRevision; m.Revision = probeData.GetInt(WorldAccess.SourceRevisionKey, 0);
                m.Token = probeData.GetString(WorldAccess.SourceOperationKey, ""); m.Data = probeData.GetBool(WorldAccess.SharedSourceKey, false) ? "shared" : "private";
                ZDOMan.instance.ForceSendZDO(WorldAccess.Server, probeData.m_uid);
                m.Kind = "sourceobserved"; Send(WorldAccess.Server, m); return true;
            }
            if (m.Kind == "applysource") {
                if (sender != WorldAccess.Server) return true;
                var chest = WorldAccess.Chest(m.Chest); var view = WorldAccess.View(chest); string reason;
                if (!view || !view.IsValid() || !view.IsOwner()) m.Error = "Chest ownership changed. Reopen and retry.";
                else if (ZNet.instance.GetTimeSeconds() > m.SourceDeadline) m.Error = "Source change expired. Reopen and retry.";
                else if (!WorldAccess.Eligible(chest, m.Player, out reason)) m.Error = reason;
                else if (view.GetZDO().GetString(WorldAccess.SourceOperationKey, "") == m.Request) { /* idempotent retry */ }
                else if (chest.IsInUse() || IsReserved(m.Chest) || WorldAccess.AssignedNpc(m.Chest) != "") m.Error = "Chest is busy or assigned. Unassign it and wait for transfers first.";
                else if (view.GetZDO().GetInt(WorldAccess.SourceRevisionKey, 0) != m.Revision) m.Error = "Source settings changed. Reopen the chest.";
                else {
                    view.GetZDO().Set(WorldAccess.SharedSourceKey, m.Data == "shared");
                    view.GetZDO().Set(WorldAccess.SourceRevisionKey, m.Revision + 1);
                    view.GetZDO().Set(WorldAccess.SourceOperationKey, m.Request);
                }
                if (view && view.IsValid()) { m.DataRevision = view.GetZDO().DataRevision; ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid); }
                m.Kind = "sourceapplied"; Send(WorldAccess.Server, m); return true;
            }
            if (m.Kind != "source" && m.Kind != "sourceapplied" && m.Kind != "sourceobserved") return false;
            if (!ZNet.instance || !ZNet.instance.IsServer()) return true;
            if (m.Kind == "sourceobserved") {
                SourceChange pending;
                if (SourceChanges.TryGetValue(m.Chest, out pending) && pending.ProbeOwner == sender && pending.Message.Request == m.Request)
                    pending.Observed = m;
                return true;
            }
            if (m.Kind == "sourceapplied") {
                SourceChange pending;
                if (!SourceChanges.TryGetValue(m.Chest, out pending) || pending.Owner != sender || pending.Message.Request != m.Request) return true;
                if (m.Error != null) { SourceChanges.Remove(m.Chest); Reply(pending.Caller, pending.Message, m.Error); }
                else { pending.Applied = true; pending.Revision = m.DataRevision; TickSources(); }
                return true;
            }
            var data = WorldAccess.Data(m.Chest); string access;
            if (data == null || !StableReferences.Ready(m.Chest) || !Nearby(sender, data) || PlayerId(sender) == 0) { Reply(sender, m, "Move near a synced chest and reopen its menu."); return true; }
            if (m.Data != "shared" && m.Data != "private") { Reply(sender, m, "Invalid source mode."); return true; }
            if (!WorldAccess.EligibleData(data, PlayerId(sender), out access)) { Reply(sender, m, access); return true; }
            WorldAccess.RefreshAssignments(true);
            if (SeedSupplyPending(m.Chest) || SourceChanges.ContainsKey(m.Chest) || !SourceRules.CanChange(IsReserved(m.Chest), WorldAccess.AssignedNpc(m.Chest) != "", SourceConfigSaving(m.Chest), m.Revision, data.GetInt(WorldAccess.SourceRevisionKey, 0)))
            { Reply(sender, m, "Chest settings changed, assigned, or busy. Unassign it first or reopen when the transfer finishes."); return true; }
            if (data.GetOwner() == 0) { Reply(sender, m, "Open this chest once, close it, and retry."); return true; }
            m.Player = PlayerId(sender); m.SourceDeadline = ZNet.instance.GetTimeSeconds() + 6;
            SourceChanges[m.Chest] = new SourceChange { Caller = sender, Owner = data.GetOwner(), Message = m };
            var apply = Newtonsoft.Json.JsonConvert.DeserializeObject<QuartermasterMessage>(Newtonsoft.Json.JsonConvert.SerializeObject(m));
            apply.Kind = "applysource"; Send(data.GetOwner(), apply); return true;
        }
        private static void TickSources()
        {
            if (!ZNet.instance || !ZNet.instance.IsServer()) return;
            foreach (var pair in SourceChanges.ToArray()) {
                var pending = pair.Value; var data = WorldAccess.Data(pair.Key);
                if (pending.Applied && data != null && data.DataRevision >= pending.Revision &&
                    data.GetString(WorldAccess.SourceOperationKey, "") == pending.Message.Request &&
                    data.GetInt(WorldAccess.SourceRevisionKey, 0) == pending.Message.Revision + 1 &&
                    data.GetBool(WorldAccess.SharedSourceKey, false) == (pending.Message.Data == "shared")) {
                    SourceChanges.Remove(pair.Key); Reply(pending.Caller, pending.Message, null, (pending.Message.Revision + 1).ToString());
                } else if (pending.Observed != null && data != null && data.GetOwner() == pending.ProbeOwner &&
                    data.DataRevision >= pending.Observed.DataRevision && data.GetString(WorldAccess.SourceOperationKey, "") == pending.Observed.Token &&
                    data.GetInt(WorldAccess.SourceRevisionKey, 0) == pending.Observed.Revision && data.GetBool(WorldAccess.SharedSourceKey, false) == (pending.Observed.Data == "shared")) {
                    SourceChanges.Remove(pair.Key);
                    var applied = pending.Observed.Token == pending.Message.Request && pending.Observed.Revision == pending.Message.Revision + 1;
                    Reply(pending.Caller, pending.Message, applied ? null : "Source change expired without applying. Reopen and retry.", pending.Observed.Revision.ToString());
                } else if (ZNet.instance.GetTimeSeconds() > pending.Message.SourceDeadline + 4) {
                    // Keep the write gate until a native packet proves the final state.
                    // A timeout alone cannot safely permit a new NPC assignment.
                    if (!pending.Reported) { pending.Reported = true; Reply(pending.Caller, pending.Message, "Source change is still syncing. Reopen shortly to check the saved setting."); }
                    if (data != null && data.GetOwner() != 0 && Time.realtimeSinceStartup >= pending.ProbeAt) {
                        pending.ProbeAt = Time.realtimeSinceStartup + 2; pending.ProbeOwner = data.GetOwner();
                        Send(pending.ProbeOwner, new QuartermasterMessage { Kind = "sourceprobe", Request = pending.Message.Request, Chest = pair.Key, SourceDeadline = pending.Message.SourceDeadline });
                    }
                }
            }
        }
    }
}

