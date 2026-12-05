using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ValheimNpcCompanions
{
    public sealed partial class Quartermaster
    {
        private static Beehive[] loadedHives = Array.Empty<Beehive>();
        private static ZNetScene hiveScene;
        private static float refreshHivesAt;

        internal static ZNetView PlacedHiveView(Beehive hive)
        {
            if (!hive || !hive.m_honeyItem || hive.m_honeyItem.gameObject.name != "Honey") return null;
            var piece = hive.GetComponent<Piece>();
            var netView = hive.GetComponent<ZNetView>();
            return piece && piece.GetCreator() != 0 && netView && netView.IsValid() ? netView : null;
        }

        private bool ScanHoney(QuartermasterConfig config, ScanMemo<Container, Vector3?> routes, List<string> problems)
        {
            if (!Game.instance) return false;
            if (hiveScene != ZNetScene.instance || Time.time >= refreshHivesAt) {
                hiveScene = ZNetScene.instance;
                refreshHivesAt = Time.time + 2f;
                loadedHives = UnityEngine.Object.FindObjectsByType<Beehive>(FindObjectsSortMode.None);
            }
            var home = WorldAccess.Home(config);
            var hadHoney = false;
            var requestedOwnership = false;
            string waiting = null;
            foreach (var hive in loadedHives.Where(hive => hive &&
                (hive.transform.position - home).sqrMagnitude <= config.WorkRadius * config.WorkRadius)
                .OrderBy(hive => (hive.transform.position - transform.position).sqrMagnitude)) {
                var hiveView = PlacedHiveView(hive);
                if (!hiveView) continue;
                var hiveData = hiveView.GetZDO();
                var level = hiveData.GetInt(ZDOVars.s_level, 0);
                if (level <= 0) continue;
                hadHoney = true;
                if (!WorldAccess.WardAccess(hiveData, config.AccessPlayerId, out var reason)) {
                    problems.Add("Beehive with honey is inaccessible. " + reason);
                    continue;
                }
                var key = "beehive:" + WorldAccess.RuntimeKey(hiveData.m_uid);
                if (key == unreachableCrop && Time.time < retryCropAt) {
                    problems.Add("Can't reach a beehive with honey.");
                    continue;
                }
                var honey = hive.m_honeyItem.m_itemData.Clone();
                honey.m_dropPrefab = hive.m_honeyItem.gameObject;
                var yieldPerUnit = Game.instance.ScaleDrops(honey, 1);
                var units = FarmHarvestRules.HoneyUnitsForTrip(level, yieldPerUnit, honey.m_shared.m_maxStackSize);
                if (units == 0) continue;
                honey.m_stack = units * yieldPerUnit;
                var details = new List<string>();
                if (FindDestinations(honey, config, details, routes, honey.m_stack, out var wait, ItemCategory.Farming).Count == 0) {
                    if (wait == DestinationWait.Busy) waiting = "Waiting for honey chest access";
                    else if (wait == DestinationWait.Route) waiting = "Checking route to honey storage";
                    else if (details.Count > 0) problems.AddRange(details);
                    else problems.Add("Assign a harvest chest with a Farming or Honey rule.");
                    continue;
                }
                var position = hive.transform.position;
                if (Vector3.Distance(transform.position, position) > CropReach) {
                    if ((!WorldAccess.TryApproach(this, position, out var approach) &&
                        !GetComponent<SettlerDoors>().TryDoorWaypoint(transform.position, position, out approach)) ||
                        (walkingCrop == key && Vector3.Distance(farmProgressPosition, transform.position) <= .25f &&
                            Time.time - farmProgressAt >= 30f)) {
                        if (routeRetries.Failed(key, Time.time) || walkingCrop == key) {
                            unreachableCrop = key;
                            retryCropAt = Time.time + 20f;
                            walkingCrop = null;
                            problems.Add("Can't reach a beehive with honey.");
                        } else waiting = "Checking route to the beehive";
                        continue;
                    }
                    routeRetries.Resolved(key);
                    if (walkingCrop != key || Vector3.Distance(farmProgressPosition, transform.position) > .25f) {
                        walkingCrop = key;
                        farmProgressPosition = transform.position;
                        farmProgressAt = Time.time;
                    }
                    GetComponent<IdleRest>().Wake();
                    farmApproach = approach;
                    SetProblems(problems, false);
                    SetStatus("Walking to the beehive");
                    return true;
                }
                if (!hiveView.IsOwner()) {
                    if (!requestedOwnership) {
                        QuartermasterNetwork.RequestFarmHive(this, hiveData);
                        requestedOwnership = true;
                    }
                    waiting = "Waiting for beehive simulation ownership";
                    continue;
                }
                if (NpcEquipment.Busy(this)) { waiting = "Waiting for settler inventory access"; break; }
                CollectHoney(hiveData, level - units, honey);
                walkingCrop = null;
                SetProblems(problems, false);
                SetStatus("Collected honey. Delivering harvest.");
                nextScan = 0;
                return true;
            }
            if (!hadHoney) return false;
            idleForRest = true;
            SetProblems(problems);
            SetStatus(waiting ?? "Waiting to collect honey");
            return true;
        }

        private void CollectHoney(ZDO hive, int remaining, ItemDrop.ItemData honey)
        {
            var cargo = Cargo();
            if (cargo.NrOfItems() != 0 || WorldAccess.Put(cargo, honey, honey.m_stack) != honey.m_stack)
                throw new InvalidOperationException("Settler cargo changed before collecting honey.");
            var data = view.GetZDO();
            var before = data.GetString(WorldAccess.CargoKey, "");
            var after = WorldAccess.Serialize(cargo);
            // Both records are host-owned. Keep the hive and cargo writes in the same simulation tick.
            try {
                SetCargo(after);
                hive.Set(ZDOVars.s_level, remaining);
            } catch {
                if (hive.GetInt(ZDOVars.s_level, 0) != remaining &&
                    !InventorySnapshots.Equivalent(before, data.GetString(WorldAccess.CargoKey, ""))) SetCargo(before);
                throw;
            }
            data.Set(HarvestCargoKey, (int)HarvestStorage.Honey);
            data.Set(CargoReturns.OriginKey, "");
            ZDOMan.instance.ForceSendZDO(hive.m_uid);
            ZDOMan.instance.ForceSendZDO(data.m_uid);
        }
    }
}
