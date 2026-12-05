using System;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
namespace ValheimNpcCompanions
{
    internal sealed class CargoOrigin { public string Source, Snapshot; }
    internal sealed class CargoRetry { public string Prefab, Issue; public double Until; }
    internal static class CargoReturns
    {
        internal const string OriginKey = "npcqm_cargo_origin_v1", RetryKey = "npcqm_cargo_retry_v1";
        internal static T Read<T>(ZDO data, string key) where T : class
        { try { return data == null ? null : JsonConvert.DeserializeObject<T>(data.GetString(key, "")); } catch (Exception) { return null; } }
        internal static string Source(ZDO npc)
        {
            var origin = Read<CargoOrigin>(npc, OriginKey);
            return origin != null && WorldAccess.IsPersistentKey(origin.Source) && InventorySnapshots.SameCargoIdentity(origin.Snapshot, npc.GetString(WorldAccess.CargoKey, "")) ? origin.Source : null;
        }
        internal static bool CanReturnTo(ZDO npc, QuartermasterConfig config, string chest)
        {
            var data = WorldAccess.Data(chest);
            var available = data != null && (config.Chests.Any(c => c.Id == chest) || WorldAccess.CanCollectShared(chest, config) || Quartermaster.FarmSupply(config, chest));
            return BlockedCargoRules.MayReturn(Source(npc) == chest && chest != null, available,
                chest != null && WorldAccess.AssignmentOwners(chest).Any(other => other != WorldAccess.Key(npc.m_uid)),
                data != null && config.HasHome && Vector3.Distance(data.GetPosition(), WorldAccess.Home(config)) <= config.WorkRadius);
        }
    }
}


