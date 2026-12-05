using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ValheimNpcCompanions
{
    internal static partial class QuartermasterNetwork
    {
        internal const string DedicatedFarmSimulation = "dedicated-farm-peer";
        private static int peerFarmGeneration = -1;

        internal static bool CanSimulateFarm =>
            ZNet.instance.IsServer() || peerFarmGeneration == Generation;

        internal static void EnablePeerFarmSimulation()
        {
            peerFarmGeneration = Generation;
        }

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
            RequestFarmObject(worker, crop.View.GetZDO(), "farmcropowner", crop.Token);
        }

        internal static void RequestFarmHive(Quartermaster worker, ZDO hive)
        {
            if (!worker.IsOwner) return;
            RequestFarmObject(worker, hive, "farmhiveowner", null);
        }

        private static void RequestFarmObject(Quartermaster worker, ZDO data, string kind, string token)
        {
            var request = new QuartermasterMessage {
                Npc = worker.Id, Crop = WorldAccess.RuntimeKey(data.m_uid), Token = token,
                Revision = worker.GetConfig().Revision
            };
            if (!ZNet.instance.IsServer()) {
                if (!CanSimulateFarm) return;
                request.Kind = kind == "farmcropowner" ? "farmrequestcrop" : "farmrequesthive";
                Send(WorldAccess.Server, request);
                return;
            }
            if (!HostCanSimulate(data.GetPosition())) return;
            var owner = data.GetOwner();
            if (owner == 0 || owner == WorldAccess.Self || !Connected(owner)) return;
            request.Kind = kind;
            request.SourceDeadline = ZNet.instance.GetTimeSeconds() + 3;
            Send(owner, request);
        }

        private static void RequestDedicatedFarmObject(long sender, QuartermasterMessage message)
        {
            if (!ZNet.instance.IsServer() || !ZNet.instance.IsDedicated()) return;
            var peer = ZNet.instance.GetPeer(sender);
            var npc = WorldAccess.Data(message.Npc);
            if (peer == null || !WorldAccess.IsNpc(npc) || npc.GetOwner() != sender ||
                !ZNetScene.InActiveArea(npc.GetPosition(), peer.GetRefPos()) || IsEditing(message.Npc) ||
                npc.GetBool(RecruitmentVisitor.VisitorKey, false) || npc.GetFloat(ZDOVars.s_health, 1f) <= 0f ||
                npc.GetBool(WorldAccess.GuardKey, false) || npc.GetString(AlarmResponder.AlarmKey, "") != "" ||
                npc.GetString(SettlerFun.StateKey, "") != "" || FunBusy(message.Npc)) return;

            var config = WorldAccess.StoredConfig(npc);
            if (!FarmHarvestRules.CanHandOff(config, message.Revision)) return;

            var data = ZDOMan.instance.GetZDO(WorldAccess.ParseRuntime(message.Crop));
            if (data == null || !ZNetScene.InActiveArea(data.GetPosition(), peer.GetRefPos()) ||
                Vector3.Distance(data.GetPosition(), WorldAccess.Home(config)) > config.WorkRadius ||
                !WorldAccess.WardAccess(data, config.AccessPlayerId, out _)) return;

            var owner = data.GetOwner();
            if (owner == 0 || owner == sender || owner == WorldAccess.Self || !Connected(owner)) return;

            message.Kind = message.Kind == "farmrequestcrop" ? "farmcropowner" : "farmhiveowner";
            message.Worker = sender;
            message.FarmWorkerOwnerRevision = npc.OwnerRevision;
            message.FarmObjectOwnerRevision = data.OwnerRevision;
            message.SourceDeadline = ZNet.instance.GetTimeSeconds() + 3;
            Send(owner, message);
        }

        private static void TransferFarmObject(ZDO data, long server, QuartermasterMessage message)
        {
            if (message.Worker == 0) {
                PublishFarmOwner(data, server);
                return;
            }

            // The server routes the request. The current owner publishes the handoff through it.
            var npc = WorldAccess.Data(message.Npc);
            if (!WorldAccess.IsNpc(npc) ||
                !FarmHarvestRules.MatchesOwnership(message.Worker, npc.GetOwner(),
                    message.FarmWorkerOwnerRevision, npc.OwnerRevision, message.FarmObjectOwnerRevision, data.OwnerRevision) ||
                !FarmHarvestRules.CanHandOff(WorldAccess.StoredConfig(npc), message.Revision)) return;

            data.SetOwner(message.Worker);
            ZDOMan.instance.ForceSendZDO(server, data.m_uid);
        }

        private static bool ReceiveFarmOwnership(long sender, QuartermasterMessage message)
        {
            if (message.Kind == "farmrequestcrop" || message.Kind == "farmrequesthive") {
                if (ZNet.instance) RequestDedicatedFarmObject(sender, message);
                return true;
            }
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
                        TransferFarmObject(hive.GetZDO(), sender, message);
                    return true;
                }
                var crop = instance ? instance.GetComponent<Pickable>() : null;
                var view = crop ? crop.GetComponent<ZNetView>() : null;
                if (!view || !view.IsValid() || !view.IsOwner() || !FarmCrop.Supported(crop) || !crop.CanBePicked())
                    return true;
                var data = view.GetZDO();
                if (string.IsNullOrEmpty(message.Token) || data.GetString(FarmCrop.TokenKey, "") != message.Token) return true;
                TransferFarmObject(data, sender, message);
                return true;
            }
            if (!ZNet.instance.IsServer()) return true;

            var npc = WorldAccess.Data(message.Npc);
            if (string.IsNullOrEmpty(message.Request) || !WorldAccess.IsNpc(npc) ||
                npc.GetOwner() != sender || sender == WorldAccess.Self || !Connected(sender))
                return true;
            var config = WorldAccess.StoredConfig(npc);
            if (ZNet.instance.IsDedicated()) {
                if (FarmHarvestRules.CanHandOff(config, message.Revision))
                    Reply(sender, message, data: DedicatedFarmSimulation);
                return true;
            }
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
