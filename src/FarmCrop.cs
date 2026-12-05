using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ValheimNpcCompanions
{
    internal sealed class FarmCrop
    {
        internal const string PlantKey = "npcqm_original_plant", TokenKey = "npcqm_crop_token";
        internal const string RotationKey = "npcqm_plant_rotation", CreatorKey = "npcqm_plant_creator";
        internal static readonly System.Reflection.MethodInfo SetPicked = AccessTools.Method(typeof(Pickable), "SetPicked", new[] { typeof(bool) });

        internal Pickable Mature;
        internal ZNetView View;
        internal GameObject Seedling;
        internal string Seed, Token;
        internal long Creator;
        internal Vector3 Position, Rotation;

        private static ObjectDB catalogDb;
        private static readonly Dictionary<int, GameObject> Seedlings = new Dictionary<int, GameObject>();
        private static readonly HashSet<string> PlantingItems = new HashSet<string>(StringComparer.Ordinal);
        private static float refreshAt;
        private static Pickable[] loaded = new Pickable[0];
        private static ZNetScene scene;
        private static Plant[] growing = Array.Empty<Plant>();
        private static ZNetScene growingScene;
        private static float refreshGrowingAt;

        private static void RefreshRecipes()
        {
            var db = ObjectDB.instance;
            if (!db || !ZNetScene.instance) return;
            if (catalogDb != db) { catalogDb = db; Seedlings.Clear(); PlantingItems.Clear(); }
            if (Seedlings.Count != 0) return;
            var tool = db.GetItemPrefab("Cultivator");
            var drop = tool ? tool.GetComponent<ItemDrop>() : null;
            var table = drop ? drop.m_itemData.m_shared.m_buildPieces : null;
            if (!table) return;
            foreach (var piece in table.m_pieces) {
                if (!piece || !piece.GetComponent<Plant>()) continue;
                var registered = ZNetScene.instance.GetPrefab(piece.name);
                string seed;
                if (!registered || !PlantingItem(registered, out seed)) continue;
                Seedlings[piece.name.GetStableHashCode()] = registered;
                PlantingItems.Add(seed);
            }
        }

        internal static bool Recipe(int hash, out GameObject prefab, out string seed)
        {
            RefreshRecipes();
            seed = null;
            if (!Seedlings.TryGetValue(hash, out prefab)) return false;
            return PlantingItem(prefab, out seed);
        }

        internal static HarvestStorage StorageFor(string prefab)
        {
            RefreshRecipes();
            return FarmHarvestRules.StorageFor(prefab, PlantingItems.Contains(prefab));
        }

        private static bool PlantingItem(GameObject prefab, out string seed)
        {
            seed = null;
            var plant = prefab.GetComponent<Plant>();
            var pieceData = prefab.GetComponent<Piece>();
            if (!plant || !pieceData || plant.m_attachDistance > 0 || plant.m_grownPrefabs == null || plant.m_grownPrefabs.Length == 0) return false;
            var cost = pieceData.m_resources;
            if (cost == null || cost.Length != 1 || cost[0] == null || !cost[0].m_resItem || cost[0].m_amount != 1) return false;
            seed = cost[0].m_resItem.gameObject.name;
            return !string.IsNullOrEmpty(seed);
        }

        internal static bool Supported(Pickable mature)
        {
            return mature && mature.m_harvestable && mature.m_itemPrefab && mature.m_amount > 0 &&
                mature.m_respawnTimeMinutes <= 0 && !mature.m_hideWhenPicked &&
                (mature.m_extraDrops == null || mature.m_extraDrops.IsEmpty());
        }

        internal static IEnumerable<FarmCrop> Nearby(Vector3 home, float radius)
        {
            return Nearby(position => (position - home).sqrMagnitude <= radius * radius);
        }

        private static IEnumerable<FarmCrop> Nearby(Func<Vector3, bool> inRange)
        {
            if (scene != ZNetScene.instance || Time.time >= refreshAt) {
                scene = ZNetScene.instance; refreshAt = Time.time + 1f;
                loaded = UnityEngine.Object.FindObjectsByType<Pickable>(FindObjectsSortMode.None);
            }
            foreach (var mature in loaded) {
                if (!mature || !inRange(mature.transform.position) || !Supported(mature) || !mature.CanBePicked()) continue;
                var view = mature.GetComponent<ZNetView>();
                if (!view || !view.IsValid()) continue;
                var data = view.GetZDO();
                var token = data.GetString(TokenKey, "");
                var creator = data.GetLong(CreatorKey, 0);
                GameObject seedling; string seed;
                if (token == "" || creator == 0 || !Recipe(data.GetInt(PlantKey, 0), out seedling, out seed)) continue;
                if (!seedling.GetComponent<Plant>().m_grownPrefabs.Any(prefab => prefab && prefab.name.GetStableHashCode() == data.GetPrefab())) continue;
                yield return new FarmCrop {
                    Mature = mature, View = view, Seedling = seedling, Seed = seed, Token = token,
                    Creator = creator, Position = mature.transform.position, Rotation = data.GetVec3(RotationKey, mature.transform.eulerAngles)
                };
            }
        }

        internal static Dictionary<string, int> PlantingDemand(QuartermasterConfig config)
        {
            var farms = WorldAccess.FarmsUsingSeedChest(config.SeedChest).Append(config)
                .Select(farm => new { Home = WorldAccess.Home(farm), RadiusSquared = farm.WorkRadius * farm.WorkRadius }).ToArray();
            bool InRange(Vector3 position) => farms.Any(farm => (position - farm.Home).sqrMagnitude <= farm.RadiusSquared);

            if (growingScene != ZNetScene.instance || Time.time >= refreshGrowingAt) {
                growingScene = ZNetScene.instance;
                refreshGrowingAt = Time.time + 1f;
                growing = UnityEngine.Object.FindObjectsByType<Plant>(FindObjectsSortMode.None);
            }
            var plantingItems = new List<string>();
            foreach (var plant in growing) {
                if (!plant || !InRange(plant.transform.position)) continue;
                var piece = plant.GetComponent<Piece>();
                var view = plant.GetComponent<ZNetView>();
                if (!piece || piece.GetCreator() == 0 || !view || !view.IsValid() ||
                    !Recipe(view.GetZDO().GetPrefab(), out var seedling, out var seed) ||
                    !seedling.GetComponent<Plant>().m_grownPrefabs.Any(prefab => prefab && Supported(prefab.GetComponent<Pickable>())))
                    continue;
                plantingItems.Add(seed);
            }
            plantingItems.AddRange(Nearby(InRange).Select(crop => crop.Seed));
            return plantingItems.GroupBy(item => item, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        }

        internal static void RefreshPlantingCounts()
        {
            refreshAt = refreshGrowingAt = 0;
        }

        private static readonly System.Reflection.MethodInfo UpdateHealth = AccessTools.Method(typeof(Plant), "UpdateHealth", new[] { typeof(double) });
        private static readonly System.Reflection.FieldInfo GrowthStatus = AccessTools.Field(typeof(Plant), "m_status");

        internal bool CanGrowHere(Plant replacement)
        {
            if (!replacement || UpdateHealth == null || GrowthStatus == null) return false;
            // The crop currently being replaced must not count against its own spacing.
            var oldColliders = Mature.GetComponentsInChildren<Collider>().Where(c => c.enabled).ToArray();
            try {
                foreach (var collider in oldColliders) collider.enabled = false;
                // Native health checks are deferred for the first ten seconds.
                UpdateHealth.Invoke(replacement, new object[] { 11d });
                return Convert.ToInt32(GrowthStatus.GetValue(replacement)) == 0;
            } finally {
                foreach (var collider in oldColliders) if (collider) collider.enabled = true;
            }
        }

        internal ItemDrop.ItemData Harvest()
        {
            var prefab = Mature.m_itemPrefab;
            var drop = prefab.GetComponent<ItemDrop>();
            if (!drop || !Game.instance) return null;
            var amount = Mature.m_dontScale ? Mature.m_amount : Mathf.Max(Mature.m_minAmountScaled, Game.instance.ScaleDrops(prefab, Mature.m_amount));
            if (amount <= 0 || amount > drop.m_itemData.m_shared.m_maxStackSize) return null;
            var item = drop.m_itemData.Clone();
            item.m_dropPrefab = prefab; item.m_stack = amount;
            return item;
        }
    }

    [HarmonyPatch(typeof(Plant), "Grow")]
    internal static class RememberPlayerPlant
    {
        private sealed class Planting
        {
            internal int Prefab;
            internal long Creator;
            internal Vector3 Rotation;
        }

        private static void Prefix(Plant __instance, out Planting __state)
        {
            __state = null;
            var piece = __instance.GetComponent<Piece>();
            var view = __instance.GetComponent<ZNetView>();
            if (!piece || !view || !view.IsValid() || !view.IsOwner()) return;
            var creator = piece.GetCreator();
            if (creator == 0) return;
            __state = new Planting { Prefab = view.GetZDO().GetPrefab(), Creator = creator, Rotation = __instance.transform.eulerAngles };
        }

        private static void Postfix(GameObject __result, Planting __state)
        {
            if (__state == null || !__result || !FarmCrop.Supported(__result.GetComponent<Pickable>())) return;
            GameObject prefab; string seed;
            if (!FarmCrop.Recipe(__state.Prefab, out prefab, out seed)) return;
            var view = __result.GetComponent<ZNetView>();
            if (!view || !view.IsValid() || !view.IsOwner()) return;
            var data = view.GetZDO();
            data.Set(FarmCrop.PlantKey, __state.Prefab);
            data.Set(FarmCrop.CreatorKey, __state.Creator);
            data.Set(FarmCrop.RotationKey, __state.Rotation);
            data.Set(FarmCrop.TokenKey, Guid.NewGuid().ToString("N"));
            FarmCrop.RefreshPlantingCounts();
        }
    }
}


