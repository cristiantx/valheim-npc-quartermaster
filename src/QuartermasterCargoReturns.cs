using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
namespace ValheimNpcCompanions
{
    public sealed partial class Quartermaster
    {
        private bool returningCargo;
        private string returnIssue;
        private string cargoReturnWait;
        private CargoRetry scanCargoRetry;
        private bool returnedIssueAdded;
        private bool TryReturnCargo(ItemDrop.ItemData cargo, QuartermasterConfig config, List<string> problems, ScanMemo<Container, Vector3?> routes)
        {
            var source = CargoReturns.Source(view.GetZDO());
            if (source == null) { cargoReturnWait = "Cargo needs attention: remove it from my inventory"; problems.Add("Cargo source is unknown or no longer matches. Remove cargo from my inventory to free me for other work."); return false; }
            if (!CargoReturns.CanReturnTo(view.GetZDO(), config, source)) {
                cargoReturnWait = "Cargo needs attention: original source unavailable"; problems.Add("Original source is unavailable, reassigned or outside my work area. Remove cargo from my inventory to free me for other work."); return false;
            }
            var chest = WorldAccess.Chest(source); string reason;
            if (!chest || !WorldAccess.Eligible(chest, config.AccessPlayerId, out reason)) { cargoReturnWait = "Cargo needs attention: source inaccessible"; problems.Add("Original source cannot be accessed; cargo retained for manual removal."); return false; }
            if (chest.IsInUse() || QuartermasterNetwork.IsReserved(source)) { scanWaitingForChest = true; cargoReturnWait = "Waiting to return cargo: source chest in use"; return false; }
            WorldAccess.LoadContainer.Invoke(chest, null);
            if (WorldAccess.Capacity(chest.GetInventory(), cargo) == 0) { cargoReturnWait = "Cargo needs attention: original source also full"; problems.Add("Original source is also full. Remove cargo from my inventory or make space."); return false; }
            Vector3 approach;
            if (!ScanRoute(chest, routes, out approach)) {
                if (routeRetries.Confirmed(source, Time.time)) { cargoReturnWait = "Cargo needs attention: source unreachable"; problems.Add("Can't return cargo to " + ChestLabel(source) + ": route unavailable"); }
                else { scanCheckingRoutes = true; cargoReturnWait = "Checking return route; retrying"; }
                return false;
            }
            returnIssue = string.Join("\n", problems.Distinct().ToArray());
            Plan(chest, WorldAccess.ItemPrefab(cargo), cargo.m_stack, true, routes, true);
            return moving;
        }
        private bool SkipReturnedItem(ItemDrop.ItemData item, List<string> problems)
        {
            var retry = scanCargoRetry;
            if (retry == null || !BlockedCargoRules.CoolingDown(WorldAccess.ItemPrefab(item), retry.Prefab, retry.Until, ZNet.instance.GetTimeSeconds())) return false;
            if (!returnedIssueAdded && !string.IsNullOrEmpty(retry.Issue)) { problems.AddRange(retry.Issue.Split('\n')); returnedIssueAdded = true; }
            return true;
        }
        private void RecordReturnCooldown(TransferJournal transaction)
        {
            if (!transaction.ReturnToSource || !TransferRecovery.IsEmptySnapshot(transaction.AfterCargo)) return;
            view.GetZDO().Set(CargoReturns.RetryKey, JsonConvert.SerializeObject(new CargoRetry {
                Prefab = transaction.ReturnPrefab, Issue = transaction.ReturnIssue, Until = ZNet.instance.GetTimeSeconds() + 5
            }));
        }
    }
}
