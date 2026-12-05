using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ValheimNpcCompanions
{
    internal static partial class QuartermasterNetwork
    {
        private static readonly Dictionary<string, double> FarmHandoffs = new Dictionary<string, double>();

        private static bool FarmHandoffPending(string id, ZDO npc)
        {
            double expires;
            if (!FarmHandoffs.TryGetValue(id, out expires)) return false;
            if (npc != null && npc.GetOwner() != WorldAccess.Self && ZNet.instance.GetTimeSeconds() < expires) return true;
            FarmHandoffs.Remove(id);
            return false;
        }

        private static void TickFarmHandoffs()
        {
            foreach (var id in FarmHandoffs.Keys.ToArray()) FarmHandoffPending(id, WorldAccess.Data(id));
        }

        private static bool HostCanSimulate(Vector3 position)
        {
            return ZNetScene.InActiveArea(position, ZNet.instance.GetReferencePosition());
        }

        internal static void RequestFarmCrop(Quartermaster worker, FarmCrop crop)
        {
            if (!worker.IsOwner) return;
            RequestFarmObject(crop.View.GetZDO(), "farmcropowner", crop.Token);
        }

        internal static void RequestFarmHive(ZDO hive)
        {
            RequestFarmObject(hive, "farmhiveowner", null);
        }

        private static void RequestFarmObject(ZDO data, string kind, string token)
        {
            if (!ZNet.instance.IsServer() || !HostCanSimulate(data.GetPosition())) return;
            var owner = data.GetOwner();
            if (owner == 0 || owner == WorldAccess.Self || !Connected(owner)) return;
            Send(owner, new QuartermasterMessage {
                Kind = kind, Crop = WorldAccess.RuntimeKey(data.m_uid), Token = token,
                SourceDeadline = ZNet.instance.GetTimeSeconds() + 3
            });
        }

        private static bool ReceiveFarmOwnership(long sender, QuartermasterMessage message)
        {
            if (message.Kind != "farmcropowner" && message.Kind != "farmhiveowner" && message.Kind != "farmsettlerowner") return false;
            if (!ZNet.instance) return true;
            if (message.Kind == "farmcropowner" || message.Kind == "farmhiveowner") {
                if (sender != WorldAccess.Server || ZNet.instance.IsServer() || ZNet.instance.GetTimeSeconds() > message.SourceDeadline)
                    return true;
                var id = WorldAccess.ParseRuntime(message.Crop);
                var instance = ZNetScene.instance ? ZNetScene.instance.FindInstance(id) : null;
                if (message.Kind == "farmhiveowner") {
                    var hive = instance ? Quartermaster.PlacedHiveView(instance.GetComponent<Beehive>()) : null;
                    if (hive && hive.IsOwner() && hive.GetZDO().GetInt(ZDOVars.s_level, 0) > 0)
                        PublishFarmOwner(hive.GetZDO(), sender);
                    return true;
                }
                var crop = instance ? instance.GetComponent<Pickable>() : null;
                var view = crop ? crop.GetComponent<ZNetView>() : null;
                if (!view || !view.IsValid() || !view.IsOwner() || !FarmCrop.Supported(crop) || !crop.CanBePicked())
                    return true;
                var data = view.GetZDO();
                if (string.IsNullOrEmpty(message.Token) || data.GetString(FarmCrop.TokenKey, "") != message.Token) return true;
                PublishFarmOwner(data, sender);
                return true;
            }
            if (!ZNet.instance.IsServer()) return true;

            var npc = WorldAccess.Data(message.Npc);
            if (string.IsNullOrEmpty(message.Request) || !WorldAccess.IsNpc(npc) ||
                npc.GetOwner() != sender || sender == WorldAccess.Self || !Connected(sender))
                return true;
            var config = WorldAccess.StoredConfig(npc);
            var workerObject = WorldAccess.Object(message.Npc);
            var worker = workerObject ? workerObject.GetComponent<Quartermaster>() : null;
            if (!worker || !HostCanSimulate(npc.GetPosition()) || !HostCanSimulate(WorldAccess.Home(config))) {
                Reply(sender, message, "Farming is waiting for the host to load the farm.");
                return true;
            }
            if (!FarmHarvestRules.CanHandOff(config, message.Revision) || FarmHandoffPending(message.Npc, npc) ||
                npc.GetBool(RecruitmentVisitor.VisitorKey, false) || npc.GetFloat(ZDOVars.s_health, 1f) <= 0f ||
                npc.GetBool(WorldAccess.GuardKey, false) || npc.GetString(AlarmResponder.AlarmKey, "") != "" ||
                npc.GetString(SettlerFun.StateKey, "") != "" || FunBusy(message.Npc) || NpcEquipment.Busy(worker) ||
                RemovalOwners.Values.Contains(sender) ||
                Editors.ContainsKey(message.Npc) || ConfigurationRequests.Values.Any(r => r.Message.Npc == message.Npc) ||
                GuardRequests.Values.Any(r => r.Message.Npc == message.Npc) || Leases.Values.Any(l => l.Npc == message.Npc)) {
                Reply(sender, message, "Farming is waiting for the settler to finish its current action.");
                return true;
            }
            message.SourceDeadline = ZNet.instance.GetTimeSeconds() + 3;
            FarmHandoffs[message.Npc] = message.SourceDeadline;
            Reply(sender, message);
            return true;
        }

        internal static void PublishFarmOwner(ZDO data, long host)
        {
            // Send from the old owner, so Valheim receives the last authoritative data with the ownership change.
            data.SetOwner(host);
            ZDOMan.instance.ForceSendZDO(host, data.m_uid);
        }
    }
}
