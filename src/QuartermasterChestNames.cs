using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ValheimNpcCompanions
{
    internal static partial class QuartermasterNetwork
    {
        private const string ChestNameOperation = "npcqm_chest_name_operation_v1";
        private const string ChestNameRevision = "npcqm_chest_name_revision_v1";
        private sealed class NameObservation { internal string Name; internal QuartermasterMessage Reply; internal Action<QuartermasterMessage> Callback; internal float Expires; }
        private static readonly Dictionary<string, NameObservation> NameObservations = new Dictionary<string, NameObservation>();
        private static bool NameReady(ZDO data, QuartermasterMessage m, bool acknowledged, bool ownerMatches)
        {
            return data != null && ChestNameRules.Ready(acknowledged, ownerMatches, m.Name, data.GetString(WorldAccess.ChestNameKey, ""),
                m.Request, data.GetString(ChestNameOperation, ""), m.DataRevision, data.DataRevision);
        }
        private static void CompleteChestName(string id, ChestNameRequest pending)
        {
            var data = WorldAccess.Data(pending.Message.Chest);
            if (!NameReady(data, pending.Message, pending.Acknowledged, data != null && data.GetOwner() == pending.Owner)) return;
            ChestNameRequests.Remove(id);
            // Do not republish another owner's chest snapshot. Its native update is
            // the proof, and the requesting client also waits for that update.
            Send(pending.Caller, new QuartermasterMessage { Kind = "reply", Request = pending.Message.Request, Chest = pending.Message.Chest,
                Name = pending.Message.Name, DataRevision = pending.Message.DataRevision });
        }
        private static void ObserveChestName(string name, QuartermasterMessage reply, Action<QuartermasterMessage> callback)
        {
            if (reply.Error != null) { callback(reply); return; }
            reply.Name = name;
            NameObservations[reply.Request] = new NameObservation { Name = name, Reply = reply, Callback = callback, Expires = Time.realtimeSinceStartup + 6f };
            TickNameObservations();
        }
        private static void TickNameObservations()
        {
            foreach (var pair in NameObservations.ToArray()) {
                var observation = pair.Value;
                if (!NameReady(WorldAccess.Data(observation.Reply.Chest), observation.Reply, true, true)) {
                    if (Time.realtimeSinceStartup <= observation.Expires) continue;
                    observation.Reply.Error = "The saved chest name has not synced here. Your draft is retained; reopen or retry Save.";
                }
                NameObservations.Remove(pair.Key); observation.Callback(observation.Reply);
            }
        }
    }
}
