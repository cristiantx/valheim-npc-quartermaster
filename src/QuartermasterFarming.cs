using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace ValheimNpcCompanions
{
    public sealed partial class Quartermaster
    {
        private const string FarmJobKey = "npcqm_farm_job_v1";
        internal const string HarvestCargoKey = "npcqm_farm_harvest_storage";
        private const string MissingPlantingItemsKey = "npcqm_farm_missing_planting_items";
        private const string SeedChestFullKey = "npcqm_farm_seed_chest_full";
        private const string SeedChestFullMessage = "My seed chest is full. Please make room.";
        private const float CropReach = 2.2f;
        private enum HarvestDelivery { Ready, SeedChestFull, CheckingSeedChestRoute, SeedChestUnreachable, CheckingStorageRoute, StorageBusy, StorageUnavailable }
        private sealed class FarmJob
        {
            public string Crop, Seed, Chest;
        }

        private Vector3? farmApproach;
        private string walkingCrop, unreachableCrop;
        private Vector3 farmProgressPosition;
        private float farmProgressAt, retryCropAt;
        private float nextFarmOwnershipRequest;

        private void RequestHostFarmOwnership(QuartermasterConfig config)
        {
            if (!FarmHarvestRules.CanHandOff(config, config.Revision) || Time.realtimeSinceStartup < nextFarmOwnershipRequest ||
                NpcEquipment.Busy(this) || ai.GetTargetCreature()) return;
            nextFarmOwnershipRequest = Time.realtimeSinceStartup + 4f;
            var epoch = workEpoch;
            QuartermasterNetwork.Request(new QuartermasterMessage { Kind = "farmsettlerowner", Npc = Id, Revision = config.Revision }, reply => {
                if (!this || !ZNet.instance || !IsOwner || epoch != workEpoch || Guarding || GetComponent<SettlerFun>().Active ||
                    NpcEquipment.Busy(this) || ai.GetTargetCreature() || QuartermasterNetwork.IsEditing(Id) ||
                    !FarmHarvestRules.CanHandOff(ReadConfig(), config.Revision)) return;
                if (reply.Data == QuartermasterNetwork.DedicatedFarmSimulation) {
                    QuartermasterNetwork.EnablePeerFarmSimulation();
                    nextScan = 0f;
                    return;
                }
                if (reply.Error != null) {
                    SetStatus(reply.Error);
                    return;
                }
                if (WorldAccess.Server == 0 || ZNet.instance.GetTimeSeconds() >= reply.SourceDeadline) return;
                SetStatus("Farming is handing control to the host.");
                QuartermasterNetwork.PublishFarmOwner(view.GetZDO(), WorldAccess.Server);
            });
        }
        private FarmJob ReadFarmJob()
        {
            var json = view.GetZDO().GetString(FarmJobKey, "");
            return json == "" ? null : JsonConvert.DeserializeObject<FarmJob>(json);
        }

        private void SaveFarmJob(FarmJob job)
        {
            view.GetZDO().Set(FarmJobKey, job == null ? "" : JsonConvert.SerializeObject(job));
        }

        internal static bool FarmSupply(QuartermasterConfig config, string chest)
        {
            return !string.IsNullOrEmpty(chest) && chest == config.SeedChest && config.HasHome &&
                !WorldAccess.SharedSource(chest) && WorldAccess.AssignedNpc(chest) == "" &&
                WorldAccess.Data(chest) is ZDO data && Vector3.Distance(data.GetPosition(), WorldAccess.Home(config)) <= config.WorkRadius;
        }

        internal static bool FarmHarvestDeposit(ZDO settler, QuartermasterConfig config, string chest)
        {
            var storage = (HarvestStorage)settler.GetInt(HarvestCargoKey, 0);
            return (storage == HarvestStorage.Seed || storage == HarvestStorage.Reserve) &&
                FarmSupply(config, chest) && !TransferRecovery.IsEmptySnapshot(settler.GetString(WorldAccess.CargoKey, ""));
        }

        private bool IsFarmSeed(ItemDrop.ItemData cargo, FarmJob job)
        {
            return cargo != null && job != null && cargo.m_stack == 1 &&
                WorldAccess.ItemPrefab(cargo) == job.Seed && CargoReturns.Source(view.GetZDO()) == job.Chest;
        }

        private bool CanHarvest(FarmCrop crop, QuartermasterConfig config)
        {
            return crop.View.IsOwner() && CanAccessCrop(crop, config);
        }

        private static bool CanAccessCrop(FarmCrop crop, QuartermasterConfig config)
        {
            string reason;
            return crop.Mature.CanBePicked() && WorldAccess.WardAccess(crop.View.GetZDO(), config.AccessPlayerId, out reason);
        }

        internal static IEnumerable<string> FarmerProblems(ZDO settler, QuartermasterConfig config)
        {
            if (config.Role != SettlerRole.Farmer || !config.Enabled || config.SeedChest == "") yield break;
            var missing = settler.GetString(MissingPlantingItemsKey, "");
            if (missing != "") yield return missing;
            if (settler.GetBool(SeedChestFullKey, false)) yield return SeedChestFullMessage;
        }

        private static string PlantingItemName(string prefab)
        {
            var item = ObjectDB.instance ? ObjectDB.instance.GetItemPrefab(prefab) : null;
            var drop = item ? item.GetComponent<ItemDrop>() : null;
            return SettlementRules.Plain(drop ? WorldAccess.Name(drop.m_itemData) : prefab, 48);
        }

        private void ReportMissingPlantingItems(IEnumerable<string> prefabs)
        {
            view.GetZDO().Set(MissingPlantingItemsKey, FarmHarvestRules.MissingPlantingMessage(prefabs.Select(PlantingItemName)));
        }

        private void ReportSeedChestFull(bool full)
        {
            view.GetZDO().Set(SeedChestFullKey, full);
        }

        private Container AvailableSeedChest(QuartermasterConfig config)
        {
            var id = config.SeedChest;
            var chest = FarmSupply(config, id) ? WorldAccess.Chest(id) : null;
            string reason;
            if (!chest || !WorldAccess.Eligible(chest, config.AccessPlayerId, out reason) ||
                chest.IsInUse() || QuartermasterNetwork.IsReserved(id)) return null;
            WorldAccess.LoadContainer.Invoke(chest, null);
            return chest;
        }

        private static int SeedChestAmount(HarvestStorage storage, ItemDrop.ItemData harvest, Inventory supply,
            QuartermasterConfig config, string plantingItem = null, Lazy<Dictionary<string, int>> demand = null)
        {
            if (storage != HarvestStorage.Reserve) return FarmHarvestRules.SeedChestAmount(storage, harvest.m_stack, 0, 0);
            var prefab = WorldAccess.ItemPrefab(harvest);
            var stock = supply.GetAllItems().Where(item => WorldAccess.ItemPrefab(item) == prefab).Sum(item => item.m_stack);
            if (prefab == plantingItem) stock--;
            var counts = demand?.Value ?? FarmCrop.PlantingDemand(config);
            counts.TryGetValue(prefab, out var planted);
            return FarmHarvestRules.SeedChestAmount(storage, harvest.m_stack, stock, planted);
        }

        private HarvestDelivery CheckHarvestDelivery(ItemDrop.ItemData harvest, QuartermasterConfig config, Container chest,
            ScanMemo<Container, Vector3?> routes, string plantingItem = null, bool checkRoutes = true,
            List<string> problems = null, Lazy<Dictionary<string, int>> demand = null)
        {
            var supply = chest.GetInventory();
            var storage = FarmCrop.StorageFor(WorldAccess.ItemPrefab(harvest));
            var toSeedChest = SeedChestAmount(storage, harvest, supply, config, plantingItem, demand);
            if (toSeedChest > 0) {
                var capacity = WorldAccess.Capacity(supply, harvest);
                if (capacity < toSeedChest && plantingItem != null) {
                    // Picking up the planting item can make room for the harvest.
                    var projected = WorldAccess.Inventory(WorldAccess.Serialize(supply), supply.GetWidth(), supply.GetHeight());
                    var plantingStack = projected.GetAllItems().FirstOrDefault(item => WorldAccess.ItemPrefab(item) == plantingItem);
                    if (plantingStack != null) projected.RemoveItem(plantingStack, 1);
                    capacity = WorldAccess.Capacity(projected, harvest);
                }
                if (capacity < toSeedChest) return HarvestDelivery.SeedChestFull;
                Vector3 approach;
                if (checkRoutes && !ScanRoute(chest, routes, out approach))
                    return routeRetries.Confirmed(config.SeedChest, Time.time) ? HarvestDelivery.SeedChestUnreachable : HarvestDelivery.CheckingSeedChestRoute;
            }
            var toStorage = harvest.m_stack - toSeedChest;
            if (!checkRoutes || toStorage == 0) return HarvestDelivery.Ready;
            var details = new List<string>();
            DestinationWait wait;
            if (FindDestinations(harvest, config, details, routes, toStorage, out wait).Count > 0) return HarvestDelivery.Ready;
            if (wait == DestinationWait.Route) return HarvestDelivery.CheckingStorageRoute;
            if (wait == DestinationWait.Busy) return HarvestDelivery.StorageBusy;
            problems?.AddRange(details.Count == 0
                ? new[] { "Add a harvest destination rule for " + WorldAccess.Name(harvest) + "." }
                : details.ToArray());
            return HarvestDelivery.StorageUnavailable;
        }

        private bool RouteHarvestToSeedChest(ItemDrop.ItemData cargo, QuartermasterConfig config, ScanMemo<Container, Vector3?> routes)
        {
            var storage = (HarvestStorage)view.GetZDO().GetInt(HarvestCargoKey, 0);
            if (storage != HarvestStorage.Seed && storage != HarvestStorage.Reserve) return false;
            var chest = AvailableSeedChest(config);
            if (!chest) {
                FarmStatus("Waiting for seed chest access. Harvest is still in cargo.", true);
                nextScan = Time.time + 5f + scanPhase;
                return true;
            }
            var count = SeedChestAmount(storage, cargo, chest.GetInventory(), config);
            if (count == 0) return false;
            if (WorldAccess.Capacity(chest.GetInventory(), cargo) == 0) {
                ReportSeedChestFull(true);
                FarmStatus("Seed chest full. Harvest is still in cargo.");
                nextScan = Time.time + 5f + scanPhase;
                return true;
            }
            Plan(chest, WorldAccess.ItemPrefab(cargo), count, true, routes);
            if (moving) SetProblems(new string[0]);
            return true;
        }

        private bool CropApproach(FarmCrop crop, out Vector3 point)
        {
            point = crop.Position;
            if (Vector3.Distance(transform.position, point) <= CropReach) return true;
            return WorldAccess.TryApproach(this, crop.Position, out point) ||
                GetComponent<SettlerDoors>().TryDoorWaypoint(transform.position, crop.Position, out point);
        }

        private void FarmStatus(string status, bool problem = false)
        {
            idleForRest = true;
            SetStatus(status);
            SetProblems(problem ? new[] { status } : new string[0]);
        }

        // Called only after the normal transfer recovery, pause, defense and editor gates.
        private bool ScanFarm(QuartermasterConfig config, ItemDrop.ItemData cargo, ScanMemo<Container, Vector3?> routes)
        {
            var job = ReadFarmJob();
            var carryingSeed = IsFarmSeed(cargo, job);
            if (cargo != null && !carryingSeed) return RouteHarvestToSeedChest(cargo, config, routes);
            if (config.Role != SettlerRole.Farmer && !carryingSeed) return false;

            if (carryingSeed && config.Role != SettlerRole.Farmer) {
                ReturnFarmSeed(cargo, config, job, routes); return true;
            }
            if (!FarmSupply(config, config.SeedChest)) {
                ReportMissingPlantingItems(new string[0]);
                ReportSeedChestFull(false);
                FarmStatus(carryingSeed ? "Seed supply unavailable. The seed is in cargo." : "Link an available seed chest inside my home radius", true);
                return true;
            }
            if (!QuartermasterNetwork.CanSimulateFarm) {
                FarmStatus("Waiting for the server to authorize farming.", true);
                RequestHostFarmOwnership(config);
                return true;
            }
            var home = WorldAccess.Home(config);
            var crops = FarmCrop.Nearby(home, config.WorkRadius).ToList();
            if (carryingSeed) {
                var crop = crops.FirstOrDefault(candidate => candidate.Token == job.Crop && candidate.Seed == job.Seed);
                var harvest = crop == null ? null : crop.Harvest();
                var seedChest = AvailableSeedChest(config);
                if (!seedChest) { FarmStatus("Waiting for seed chest access. The planting item is still in cargo."); return true; }
                Vector3 approach;
                if (harvest != null && CanAccessCrop(crop, config) && !crop.View.IsOwner()) {
                    FarmStatus("Waiting for crop simulation ownership.", true);
                    QuartermasterNetwork.RequestFarmCrop(this, crop);
                    return true;
                }
                if (harvest == null || !CanHarvest(crop, config) || !CropApproach(crop, out approach)) {
                    ReturnFarmSeed(cargo, config, job, routes); return true;
                }
                var deliveryProblems = new List<string>();
                var delivery = CheckHarvestDelivery(harvest, config, seedChest, routes, problems: deliveryProblems);
                if (delivery == HarvestDelivery.StorageBusy || delivery == HarvestDelivery.CheckingStorageRoute ||
                    delivery == HarvestDelivery.CheckingSeedChestRoute) {
                    FarmStatus(delivery == HarvestDelivery.StorageBusy ? "Waiting for harvest chest access" :
                        delivery == HarvestDelivery.CheckingStorageRoute ? "Checking route to harvest storage" : "Checking route to the seed chest");
                    return true;
                }
                if (delivery != HarvestDelivery.Ready) {
                    if (delivery == HarvestDelivery.SeedChestFull) ReportSeedChestFull(true);
                    if (delivery == HarvestDelivery.SeedChestUnreachable) deliveryProblems.Add("Can't reach the seed chest.");
                    SetProblems(deliveryProblems);
                    ReturnFarmSeed(cargo, config, job, routes); return true;
                }
                if (Vector3.Distance(transform.position, crop.Position) > CropReach) {
                    if (walkingCrop != crop.Token || Vector3.Distance(farmProgressPosition, transform.position) > .25f) {
                        walkingCrop = crop.Token;
                        farmProgressPosition = transform.position;
                        farmProgressAt = Time.time;
                    } else if (Time.time - farmProgressAt >= 30f) {
                        RetryCropLater(crop);
                        ReturnFarmSeed(cargo, config, job, routes);
                        return true;
                    }
                    GetComponent<IdleRest>().Wake();
                    farmApproach = approach;
                    SetStatus("Walking to crop to harvest and replant");
                    return true;
                }
                walkingCrop = null;
                var soil = Heightmap.FindHeightmap(crop.Position);
                if (crop.Seedling.GetComponent<Plant>().m_needCultivatedGround && (!soil || !soil.IsCultivated(crop.Position))) {
                    ReturnFarmSeed(cargo, config, job, routes); return true;
                }
                if (!HarvestAndReplant(crop)) {
                    RetryCropLater(crop); ReturnFarmSeed(cargo, config, job, routes); return true;
                }
                SetProblems(new string[0]);
                SetStatus("Replanted crop. Delivering harvest.");
                nextScan = 0;
                return true;
            }

            if (job != null) SaveFarmJob(null);
            if (crops.Count == 0) {
                ReportMissingPlantingItems(new string[0]);
                ReportSeedChestFull(false);
                if (ScanHoney(config, routes, new List<string>())) return true;
                FarmStatus("Farming: no mature tracked crops");
                return true;
            }
            var supply = AvailableSeedChest(config);
            if (!supply) {
                if (ScanHoney(config, routes, new List<string>())) return true;
                FarmStatus("Waiting for seed supply: " + ChestLabel(config.SeedChest), true); return true;
            }
            var seeds = new HashSet<string>(supply.GetInventory().GetAllItems().Select(WorldAccess.ItemPrefab), StringComparer.Ordinal);
            var missing = new HashSet<string>(crops.Where(crop => !seeds.Contains(crop.Seed) && CanHarvest(crop, config))
                .Select(crop => crop.Seed), StringComparer.Ordinal);
            ReportMissingPlantingItems(missing);
            bool seedChestFull = false, seedChestUnreachable = false, checkingSeedRoute = false,
                checkingStorageRoute = false, storageBusy = false, waitingForCropOwner = false, inaccessible = false;
            var storageProblems = new List<string>();
            var outputSpace = new Dictionary<string, HarvestDelivery>(StringComparer.Ordinal);
            var plantingDemand = new Lazy<Dictionary<string, int>>(() => FarmCrop.PlantingDemand(config));
            FarmCrop selected = null;
            FarmCrop cropToHandOff = null;
            foreach (var crop in FarmHarvestRules.OrderCrops(crops, candidate => candidate.Mature.m_itemPrefab.name,
                candidate => (transform.position - candidate.Position).sqrMagnitude)) {
                if (selected != null && seedChestFull) break;
                if (!seeds.Contains(crop.Seed)) continue;
                if (crop.Token == unreachableCrop && Time.time < retryCropAt) { inaccessible = true; continue; }
                Vector3 approach;
                if (!CanAccessCrop(crop, config)) { inaccessible = true; continue; }
                if (selected == null && !CropApproach(crop, out approach)) { inaccessible = true; continue; }
                var harvest = crop.Harvest();
                if (harvest == null) continue;
                var key = WorldAccess.ItemPrefab(harvest) + ":" + harvest.m_stack + ":" + crop.Seed;
                HarvestDelivery delivery;
                if (!outputSpace.TryGetValue(key, out delivery)) {
                    delivery = CheckHarvestDelivery(harvest, config, supply, routes, crop.Seed, selected == null, storageProblems, plantingDemand);
                    outputSpace[key] = delivery;
                }
                if (delivery != HarvestDelivery.Ready) {
                    seedChestFull |= delivery == HarvestDelivery.SeedChestFull;
                    seedChestUnreachable |= delivery == HarvestDelivery.SeedChestUnreachable;
                    checkingSeedRoute |= delivery == HarvestDelivery.CheckingSeedChestRoute;
                    checkingStorageRoute |= delivery == HarvestDelivery.CheckingStorageRoute;
                    storageBusy |= delivery == HarvestDelivery.StorageBusy;
                    continue;
                }
                if (!crop.View.IsOwner()) {
                    waitingForCropOwner = true;
                    if (cropToHandOff == null) cropToHandOff = crop;
                    continue;
                }
                if (selected == null) selected = crop;
            }
            ReportSeedChestFull(seedChestFull);
            if (cropToHandOff != null) QuartermasterNetwork.RequestFarmCrop(this, cropToHandOff);
            if (selected != null) {
                Plan(supply, selected.Seed, 1, false, routes);
                if (moving) {
                    SaveFarmJob(new FarmJob { Crop = selected.Token, Seed = selected.Seed, Chest = config.SeedChest });
                    SetProblems(new string[0]);
                    SetStatus("Collecting " + PlantingItemName(selected.Seed) + " to replant the crop that yields " +
                        PlantingItemName(selected.Mature.m_itemPrefab.name));
                }
                return true;
            }
            if (seedChestUnreachable) storageProblems.Add("Can't reach the seed chest.");
            if (waitingForCropOwner) storageProblems.Add("Waiting for crop simulation ownership.");
            if (inaccessible) storageProblems.Add("Waiting for access to mature crops.");
            if (ScanHoney(config, routes, storageProblems)) return true;
            var status = seedChestFull ? "Seed chest full" : missing.Count > 0 ? "Waiting for planting supplies" :
                checkingSeedRoute ? "Checking route to the seed chest" : checkingStorageRoute ? "Checking route to harvest storage" :
                storageBusy ? "Waiting for harvest chest access" : storageProblems.FirstOrDefault() ?? "Farming: no eligible crops";
            idleForRest = true;
            SetStatus(status);
            SetProblems(storageProblems);
            return true;
        }

        private void RetryCropLater(FarmCrop crop)
        {
            unreachableCrop = crop.Token;
            retryCropAt = Time.time + 20f;
            walkingCrop = null;
        }

        private void ReturnFarmSeed(ItemDrop.ItemData seed, QuartermasterConfig config, FarmJob job, ScanMemo<Container, Vector3?> routes)
        {
            var chest = FarmSupply(config, job.Chest) ? WorldAccess.Chest(job.Chest) : null;
            string reason;
            if (chest && WorldAccess.Eligible(chest, config.AccessPlayerId, out reason) &&
                !chest.IsInUse() && !QuartermasterNetwork.IsReserved(job.Chest)) {
                WorldAccess.LoadContainer.Invoke(chest, null);
                if (WorldAccess.Capacity(chest.GetInventory(), seed) > 0) {
                    returnIssue = "Crop unavailable or harvest storage full";
                    Plan(chest, job.Seed, 1, true, routes, true);
                    return;
                }
                ReportSeedChestFull(true);
            }
            FarmStatus("Cannot return planting item. It is still in cargo.", true);
        }

        // Host owns both records. Keep the crop, replacement and cargo changes in
        // one main-thread operation so a normal world-save snapshot cannot split them.
        private bool HarvestAndReplant(FarmCrop crop)
        {
            var inventory = new Inventory("Harvest cargo", null, 4, 1);
            var harvest = crop.Harvest();
            if (harvest == null || WorldAccess.Put(inventory, harvest, harvest.m_stack) != harvest.m_stack) return false;
            var after = WorldAccess.Serialize(inventory);
            var before = WorldAccess.Serialize(Cargo());
            var data = view.GetZDO();
            var originalSource = data.GetString(CargoReturns.OriginKey, "");
            var originalStorage = data.GetInt(HarvestCargoKey, 0);
            var replacement = UnityEngine.Object.Instantiate(crop.Seedling, crop.Position, Quaternion.Euler(crop.Rotation));
            var replacementView = replacement.GetComponent<ZNetView>();
            try {
                if (!replacementView || !replacementView.IsValid() || !replacementView.IsOwner())
                    throw new InvalidOperationException("Replacement did not create a locally owned plant.");
                if (!crop.CanGrowHere(replacement.GetComponent<Plant>())) {
                    ZNetScene.instance.Destroy(replacement);
                    return false;
                }
                replacement.GetComponent<Piece>().SetCreator(crop.Creator, default);
                if (replacement.GetComponent<Piece>().GetCreator() != crop.Creator)
                    throw new InvalidOperationException("Replacement could not retain planting provenance.");
                SetCargo(after);
                data.Set(CargoReturns.OriginKey, "");
                data.Set(HarvestCargoKey, (int)FarmCrop.StorageFor(WorldAccess.ItemPrefab(harvest)));
                FarmCrop.SetPicked.Invoke(crop.Mature, new object[] { true });
                FarmCrop.RefreshPlantingCounts();
            } catch (Exception ex) {
                var consumed = !crop.View || !crop.View.IsValid() || crop.Mature.GetPicked();
                if (!consumed) {
                    if (replacementView && replacementView.IsValid()) ZNetScene.instance.Destroy(replacement);
                    else UnityEngine.Object.Destroy(replacement);
                    SetCargo(before);
                    data.Set(CargoReturns.OriginKey, originalSource);
                    data.Set(HarvestCargoKey, originalStorage);
                } else {
                    // The crop was already consumed. Keep the harvest and replacement.
                    SaveFarmJob(null);
                    ZDOMan.instance.ForceSendZDO(data.m_uid);
                }
                Plugin.Log.LogWarning("Farm harvest could not finish normally: " + ex.Message);
                return consumed;
            }
            SaveFarmJob(null);
            ZDOMan.instance.ForceSendZDO(replacementView.GetZDO().m_uid);
            ZDOMan.instance.ForceSendZDO(data.m_uid);
            return true;
        }
    }
}


