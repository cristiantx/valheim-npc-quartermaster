using System;
using System.Collections.Generic;
using System.Linq;

namespace ValheimNpcCompanions
{
    internal enum HarvestStorage { Normal, Seed, Reserve, Honey }

    internal static class FarmHarvestRules
    {
        internal const int MinimumProduceReserve = 3;

        internal static ItemCategory DeliveryCategory(HarvestStorage storage, ItemCategory itemCategory)
        {
            return storage == HarvestStorage.Honey ? ItemCategory.Farming : itemCategory;
        }

        internal static int HoneyUnitsForTrip(int hiveLevel, int yieldPerUnit, int stackLimit)
        {
            return yieldPerUnit > 0 ? Math.Min(Math.Max(0, hiveLevel), stackLimit / yieldPerUnit) : 0;
        }

        internal static bool CanHandOff(QuartermasterConfig config, int revision)
        {
            return config.Revision == revision && config.Role == SettlerRole.Farmer && config.Enabled &&
                config.HasHome && !string.IsNullOrEmpty(config.SeedChest);
        }

        internal static bool MatchesOwnership(long worker, long currentWorkerOwner,
            ushort workerRevision, ushort currentWorkerRevision, ushort objectRevision, ushort currentObjectRevision)
        {
            return worker != 0 && worker == currentWorkerOwner && workerRevision == currentWorkerRevision &&
                objectRevision == currentObjectRevision;
        }

        internal static string MissingPlantingMessage(IEnumerable<string> names)
        {
            var missing = names.Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();
            return missing.Length == 0 ? "" : "I need " + string.Join(", ", missing) + " in my seed chest.";
        }

        internal static HarvestStorage StorageFor(string prefab, bool plantingItem)
        {
            if (IsSeed(prefab)) return HarvestStorage.Seed;
            return plantingItem ? HarvestStorage.Reserve : HarvestStorage.Normal;
        }

        private static bool IsSeed(string prefab)
        {
            return prefab.EndsWith("Seeds", StringComparison.OrdinalIgnoreCase) ||
                prefab.EndsWith("Seed", StringComparison.OrdinalIgnoreCase);
        }

        internal static IOrderedEnumerable<T> OrderCrops<T>(IEnumerable<T> crops, Func<T, string> harvestPrefab, Func<T, float> distance)
        {
            return crops.OrderByDescending(crop => IsSeed(harvestPrefab(crop))).ThenBy(distance);
        }

        internal static int SeedChestAmount(HarvestStorage storage, int harvest, int inStock, int plantingDemand)
        {
            if (storage == HarvestStorage.Seed) return harvest;
            if (storage == HarvestStorage.Reserve)
                return Math.Min(harvest, Math.Max(0, Math.Max(MinimumProduceReserve, plantingDemand) - Math.Max(0, inStock)));
            return 0;
        }
    }
}
