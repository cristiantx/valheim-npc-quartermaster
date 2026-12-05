using System;
using System.Collections.Generic;

namespace ValheimNpcCompanions.Tests
{
    // Framework-free checks so these rules can also be exercised in the game's Mono runtime.
    public static class SortingRulesTests
    {
        public static void Run()
        {
            CategoryPrecedence();
            UnknownFallback();
            StrictItemTier();
            NoRuleHasNoDestination();
            MixedInputOnlyRelocatesConfiguredItems();
            ChestEditorPreservesOtherSettings();
            MissingChestCleanupPreservesOtherAssignments();
            CorrectlyStoredDoesNotChurn();
            DuplicateIdentitiesAreHandled();
            PrefabIdentityIsCaseSensitive();
        }

        private static void CategoryPrecedence()
        {
            Equal(ItemCategory.Wood, CategoryCatalog.Classify("Wood", "Consumable"), "wood mapping precedes item type");
            Equal(ItemCategory.Ores, CategoryCatalog.Classify("CopperOre", "Material"), "ore mapping");
            Equal(ItemCategory.Metals, CategoryCatalog.Classify("Iron", "Material"), "metal mapping");
            Equal(ItemCategory.Farming, CategoryCatalog.Classify("CarrotSeeds", "Material"), "farming mapping");
            Equal(ItemCategory.Farming, CategoryCatalog.Classify("Carrot", "Material"), "cultivated crop mapping");
            Equal(ItemCategory.Food, CategoryCatalog.Classify("Cloudberry", "Material"), "foraged berry food mapping");
            Equal(ItemCategory.Other, CategoryCatalog.Classify("MorgenSinew", "Material"), "monster drop is not ore");
            Equal(ItemCategory.Other, CategoryCatalog.Classify("RoyalJelly", "Material"), "royal jelly is not ore");
            Equal(ItemCategory.Equipment, CategoryCatalog.Classify("UnknownItem", "Shoulder"), "shoulder equipment type");
            Equal(ItemCategory.Equipment, CategoryCatalog.Classify("UnknownItem", "AmmoNonEquipable"), "non-equippable ammo type");
            Equal(ItemCategory.Food, CategoryCatalog.Classify("UnknownFoodPrefab", "Fish"), "fish item type");
            Equal(ItemCategory.Trophies, CategoryCatalog.Classify("UnknownTrophyPrefab", "Trophy"), "trophy item type");
            Equal(ItemCategory.Equipment, CategoryCatalog.Classify("UnknownItem", "Helmet"), "armor slot");
            Equal(ItemCategory.Equipment, CategoryCatalog.Classify("UnknownItem", "TwoHandedWeapon"), "weapon type");
            Equal(ItemCategory.Equipment, CategoryCatalog.Classify("UnknownItem", "Utility"), "utility type");
        }

        private static void UnknownFallback()
        {
            Equal(ItemCategory.Other, CategoryCatalog.Classify("UnknownPrefab", "Material"), "unknown item fallback");
            Equal(ItemCategory.Other, CategoryCatalog.Classify(null, null), "null fallback");
        }

        private static void StrictItemTier()
        {
            var item = Rule("item", "FineWood");
            var category = RuleCategory("wood", ItemCategory.Wood);
            var matches = RuleResolver.MatchingDestinations(new List<ChestRule> { category, item }, "FineWood", ItemCategory.Wood);
            Equal(1, matches.Count, "individual item rules win as a global tier");
            Same(item, matches[0], "category match is excluded when any item rule exists");
        }

        private static void NoRuleHasNoDestination()
        {
            var source = new ChestRule { Id = "empty" };
            False(RuleResolver.IsCorrectlyStored(source, new List<ChestRule> { source }, "Wood", ItemCategory.Wood),
                "unruled source chest is not a destination");
            Equal(0, RuleResolver.MatchingDestinations(new List<ChestRule> { source }, "Wood", ItemCategory.Wood).Count,
                "no matching rule yields no destinations");
        }

        private static void MixedInputOnlyRelocatesConfiguredItems()
        {
            var input = new ChestRule { Id = "input" };
            var wood = RuleCategory("wood", ItemCategory.Wood);
            var iron = Rule("iron", "Iron");
            var rules = new List<ChestRule> { input, wood, iron };
            False(RuleResolver.ShouldRelocate(input, rules, "Stone", ItemCategory.Stone), "unconfigured category stays in input");
            False(RuleResolver.ShouldRelocate(input, rules, "UnknownPrefab", ItemCategory.Other), "unconfigured item stays in input");
            True(RuleResolver.ShouldRelocate(input, rules, "Wood", ItemCategory.Wood), "configured category still sorts in mixed input");
            True(RuleResolver.ShouldRelocate(input, rules, "Iron", ItemCategory.Metals), "configured individual item still sorts");
            False(RuleResolver.ShouldRelocate(input, rules, "Copper", ItemCategory.Metals), "individual rule does not enable the whole category");
            False(RuleResolver.ShouldRelocate(wood, rules, "Wood", ItemCategory.Wood), "correctly stored items stay in place");
            rules.Add(Rule("specific-wood", "Wood"));
            True(RuleResolver.ShouldRelocate(wood, rules, "Wood", ItemCategory.Wood), "strict individual priority still relocates category storage");
            False(RuleResolver.ShouldRelocate(input, new List<ChestRule> { input }, "Wood", ItemCategory.Wood), "no rules means no work");
        }

        private static void ChestEditorPreservesOtherSettings()
        {
            var before = new QuartermasterConfig { AccessPlayerId = 42, HasHome = true, Enabled = true,
                Chests = new List<ChestRule> { Rule("other", "Wood") } };
            var after = new QuartermasterConfig { AccessPlayerId = 42, HasHome = true, Enabled = true,
                Chests = new List<ChestRule> { Rule("other", "Wood"), Rule("selected", "Iron") } };
            True(ChestEditScope.OnlyChangesChest(before, after, "selected"), "chest editor can assign selected chest");
            after.Chests.RemoveAt(1);
            True(ChestEditScope.OnlyChangesChest(before, after, "selected"), "chest editor can unassign selected chest");
            after.Chests[0].Items.Add("Stone");
            False(ChestEditScope.OnlyChangesChest(before, after, "selected"), "chest editor cannot modify another chest");
            after.Chests[0] = Rule("other", "Wood"); after.AccessPlayerId = 99;
            False(ChestEditScope.OnlyChangesChest(before, after, "selected"), "chest editor cannot replace worker access identity");
            after.AccessPlayerId = 42; after.Enabled = false;
            False(ChestEditScope.OnlyChangesChest(before, after, "selected"), "chest editor cannot pause worker");
            after.Enabled = true; after.WorkRadius = 100;
            False(ChestEditScope.OnlyChangesChest(before, after, "selected"), "chest editor cannot change the NPC home radius");
            after.WorkRadius = before.WorkRadius; after.HomeX = 10;
            False(ChestEditScope.OnlyChangesChest(before, after, "selected"), "chest editor cannot move home");
        }

        private static void MissingChestCleanupPreservesOtherAssignments()
        {
            var unloaded = RuleCategory("unloaded", ItemCategory.Wood);
            var config = new QuartermasterConfig { Revision = 7, Enabled = true, HasHome = true, HomeX = 12, AccessPlayerId = 42,
                Chests = new List<ChestRule> { Rule("destroyed", "Wood"), unloaded, Rule("loaded", "Iron") } };
            True(ChestAssignments.RemoveMissing(config, new HashSet<string> { "destroyed" }), "confirmed destruction removes link");
            Equal(2, config.Chests.Count, "other links survive deletion");
            Same(unloaded, config.Chests[0], "temporarily unloaded chest retains rules");
            Equal(8, config.Revision, "cleanup invalidates stale edits");
            True(config.Enabled && config.HasHome && config.HomeX == 12 && config.AccessPlayerId == 42, "cleanup preserves worker settings");
            False(ChestAssignments.RemoveMissing(config, new HashSet<string> { "destroyed" }), "repeat cleanup is idempotent");
            Equal(8, config.Revision, "idempotent cleanup does not churn revision");
            Equal(1, RuleResolver.MatchingDestinations(config.Chests, "Wood", ItemCategory.Wood).Count, "deleted individual rule no longer blocks surviving category rule");
        }

        private static void CorrectlyStoredDoesNotChurn()
        {
            var source = RuleCategory("wood", ItemCategory.Wood);
            True(RuleResolver.IsCorrectlyStored(source, new List<ChestRule> { source }, "Wood", ItemCategory.Wood),
                "winning category chest is correctly stored");
            var item = Rule("item", "Wood");
            False(RuleResolver.IsCorrectlyStored(source, new List<ChestRule> { source, item }, "Wood", ItemCategory.Wood),
                "an item rule supersedes the category chest");
            True(RuleResolver.IsCorrectlyStored(item, new List<ChestRule> { source, item }, "Wood", ItemCategory.Wood),
                "winning item chest is correctly stored");
        }

        private static void DuplicateIdentitiesAreHandled()
        {
            var first = Rule("one", "Wood");
            var duplicateEntry = Rule("one", "Wood");
            var matches = RuleResolver.MatchingDestinations(new List<ChestRule> { first, duplicateEntry }, "Wood", ItemCategory.Other);
            Equal(1, matches.Count, "duplicate chest identities are deduplicated");
            Same(first, matches[0], "the first matching chest identity is retained");
            True(RuleResolver.IsCorrectlyStored(duplicateEntry, new List<ChestRule> { first, duplicateEntry }, "Wood", ItemCategory.Other),
                "destination identity matching tolerates duplicate rule objects");
        }

        private static void PrefabIdentityIsCaseSensitive()
        {
            var rule = Rule("wood", "FineWood");
            Equal(1, RuleResolver.MatchingDestinations(new List<ChestRule> { rule }, "FineWood", ItemCategory.Other).Count,
                "exact prefab spelling matches");
            Equal(0, RuleResolver.MatchingDestinations(new List<ChestRule> { rule }, "finewood", ItemCategory.Other).Count,
                "prefab identities use ordinal case-sensitive comparison");
            Equal(ItemCategory.Other, CategoryCatalog.Classify("wood", "Material"), "catalog prefab mappings preserve case");
        }

        private static ChestRule Rule(string id, string prefab)
        {
            return new ChestRule { Id = id, Items = new List<string> { prefab, prefab } };
        }

        private static ChestRule RuleCategory(string id, ItemCategory category)
        {
            return new ChestRule { Id = id, Categories = new List<ItemCategory> { category, category } };
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException(message + ": expected " + expected + ", got " + actual + ".");
        }

        private static void Same(object expected, object actual, string message)
        {
            if (!object.ReferenceEquals(expected, actual)) throw new InvalidOperationException(message);
        }

        private static void True(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void False(bool condition, string message)
        {
            if (condition) throw new InvalidOperationException(message);
        }
    }
}
