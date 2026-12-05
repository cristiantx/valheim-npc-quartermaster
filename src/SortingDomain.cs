using System;
using System.Collections.Generic;
using System.Linq;

namespace ValheimNpcCompanions
{
    public enum ItemCategory
    {
        Wood, Stone, Ores, Metals, Food, Farming, Trophies, Equipment, Other
    }

    public sealed class ChestRule
    {
        public string Id = "";
        public string Label = "";
        public List<ItemCategory> Categories = new List<ItemCategory>();
        public List<string> Items = new List<string>();
    }

    public enum SettlerRole { Sorter, Farmer }

    public sealed class QuartermasterConfig
    {
        public int SchemaVersion = 1;
        public int Revision = 0;
        public bool HasHome = false;
        public bool Enabled = false;
        public SettlerRole Role = SettlerRole.Sorter;
        public string SeedChest = "";
        public float HomeX, HomeY, HomeZ;
        public float WorkRadius = 30f;
        public long AccessPlayerId;
        public List<ChestRule> Chests = new List<ChestRule>();
    }

    public static class ChestAssignments
    {
        public const int MaximumAssignedChests = 64;

        // Only the host supplies confirmed missing IDs; client unloading is not evidence of deletion.
        public static bool RemoveMissing(QuartermasterConfig config, ISet<string> missing)
        {
            if (config == null || config.Chests == null || missing == null) return false;
            if (config.Chests.RemoveAll(c => c != null && missing.Contains(c.Id)) == 0) return false;
            config.Revision++;
            return true;
        }
    }

    public static class ChestEditScope
    {
        public static bool OnlyChangesChest(QuartermasterConfig before, QuartermasterConfig after, string chest)
        {
            if (before == null || after == null || string.IsNullOrEmpty(chest) ||
                before.SchemaVersion != after.SchemaVersion || before.Revision != after.Revision ||
                before.Enabled != after.Enabled || before.HasHome != after.HasHome ||
                before.HomeX != after.HomeX || before.HomeY != after.HomeY || before.HomeZ != after.HomeZ ||
                before.Role != after.Role || before.SeedChest != after.SeedChest || before.WorkRadius != after.WorkRadius || before.AccessPlayerId != after.AccessPlayerId || before.Chests == null || after.Chests == null) return false;
            var oldRules = before.Chests.Where(c => c.Id != chest).ToList();
            var newRules = after.Chests.Where(c => c.Id != chest).ToList();
            if (oldRules.Count != newRules.Count) return false;
            for (var i = 0; i < oldRules.Count; i++) {
                var a = oldRules[i]; var b = newRules[i];
                if (a.Id != b.Id || a.Label != b.Label || !a.Items.SequenceEqual(b.Items) || !a.Categories.SequenceEqual(b.Categories)) return false;
            }
            return true;
        }
    }

    public static class CategoryCatalog
    {
        private static readonly HashSet<string> Wood = Set(
            "Wood", "FineWood", "RoundLog", "YggdrasilWood", "AncientBark", "ElderBark",
            "CoreWood", "Blackwood");
        private static readonly HashSet<string> Stone = Set(
            "Stone", "Flint", "Obsidian", "BlackMarble", "Crystal", "Grausten");
        private static readonly HashSet<string> Ores = Set(
            "CopperOre", "TinOre", "IronScrap", "SilverOre", "BlackMetalScrap", "CopperScrap",
            "FlametalOre", "FlametalOreNew");
        private static readonly HashSet<string> Metals = Set(
            "Copper", "Tin", "Bronze", "Iron", "Silver", "BlackMetal", "Flametal", "FlametalNew");
        private static readonly HashSet<string> Farming = Set(
            "CarrotSeeds", "TurnipSeeds", "OnionSeeds", "Barley", "Flax", "Oat",
            "Carrot", "Turnip", "Onion", "BarleyFlour", "Vineberry", "VineberrySeeds",
            "Magecap", "JotunPuffs");
        private static readonly HashSet<string> Food = Set(
            "Raspberry", "Blueberries", "Cloudberry", "Mushroom", "MushroomYellow", "MushroomBlue",
            "RawMeat", "DeerMeat", "NeckTail", "WolfMeat", "LoxMeat", "SerpentMeat", "HareMeat",
            "ChickenMeat", "BugMeat", "VoltureMeat", "AsksvinMeat", "FishRaw", "Fish1", "Fish2",
            "Fish3", "Fish4", "Fish5", "Fish6", "Fish7", "Fish8", "Fish9", "Fish10", "Fish11",
            "Fish12", "Fish13", "Fish14", "Fish15", "Fish16", "Fish17", "Fish18", "Fish19");

        private static readonly HashSet<string> EquipmentTypes = Set(
            "Helmet", "Chest", "Legs", "Hands", "Shoulder", "Weapon", "Ammo", "AmmoNonEquipable",
            "Tool", "Utility", "Shield", "Bow", "Torch", "TwoHandedWeapon", "TwoHandedWeaponLeft",
            "OneHandedWeapon", "Attach_Atgeir");

        public static ItemCategory Classify(string prefab, string itemType)
        {
            if (prefab != null)
            {
                if (Wood.Contains(prefab)) return ItemCategory.Wood;
                if (Stone.Contains(prefab)) return ItemCategory.Stone;
                if (Ores.Contains(prefab)) return ItemCategory.Ores;
                if (Metals.Contains(prefab)) return ItemCategory.Metals;
                if (Farming.Contains(prefab)) return ItemCategory.Farming;
                if (Food.Contains(prefab)) return ItemCategory.Food;
            }

            if (itemType == "Consumable" || itemType == "Fish") return ItemCategory.Food;
            if (itemType == "Trophy" || itemType == "Trophies") return ItemCategory.Trophies;
            if (itemType != null && EquipmentTypes.Contains(itemType)) return ItemCategory.Equipment;
            return ItemCategory.Other;
        }

        private static HashSet<string> Set(params string[] values)
        {
            return new HashSet<string>(values, StringComparer.Ordinal);
        }
    }

    public static class RuleResolver
    {
        public static bool ShouldRelocate(ChestRule source, IList<ChestRule> all, string prefab, ItemCategory category)
        {
            var destinations = MatchingDestinations(all, prefab, category);
            if (destinations.Count == 0) return false;
            for (var i = 0; i < destinations.Count; i++)
                if (source != null && string.Equals(destinations[i].Id, source.Id, StringComparison.Ordinal)) return false;
            return true;
        }

        public static List<ChestRule> MatchingDestinations(IList<ChestRule> chests, string prefab, ItemCategory category)
        {
            var itemMatches = new List<ChestRule>();
            var categoryMatches = new List<ChestRule>();
            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            if (chests == null) return itemMatches;

            for (var i = 0; i < chests.Count; i++)
            {
                var chest = chests[i];
                if (chest == null) continue;
                if (!string.IsNullOrEmpty(chest.Id) && !seenIds.Add(chest.Id)) continue;
                if (ContainsPrefab(chest.Items, prefab)) itemMatches.Add(chest);
                if (ContainsCategory(chest.Categories, category)) categoryMatches.Add(chest);
            }

            return itemMatches.Count > 0 ? itemMatches : categoryMatches;
        }

        public static bool IsCorrectlyStored(ChestRule source, IList<ChestRule> all, string prefab, ItemCategory category)
        {
            if (source == null || string.IsNullOrEmpty(source.Id)) return false;
            var winners = MatchingDestinations(all, prefab, category);
            for (var i = 0; i < winners.Count; i++)
            {
                if (string.Equals(winners[i].Id, source.Id, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private static bool ContainsPrefab(List<string> items, string prefab)
        {
            if (items == null || prefab == null) return false;
            for (var i = 0; i < items.Count; i++)
                if (string.Equals(items[i], prefab, StringComparison.Ordinal)) return true;
            return false;
        }

        private static bool ContainsCategory(List<ItemCategory> categories, ItemCategory category)
        {
            if (categories == null) return false;
            for (var i = 0; i < categories.Count; i++)
                if (categories[i] == category) return true;
            return false;
        }
    }
}

