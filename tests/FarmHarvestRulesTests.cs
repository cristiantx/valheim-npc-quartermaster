using System;
using System.Linq;

namespace ValheimNpcCompanions.Tests
{
    public static class FarmHarvestRulesTests
    {
        public static void Run()
        {
            var category = FarmHarvestRules.DeliveryCategory(HarvestStorage.Honey, ItemCategory.Food);
            var cropsChest = new ChestRule { Id = "crops", Categories = { ItemCategory.Farming } };
            var pantry = new ChestRule { Id = "pantry", Categories = { ItemCategory.Food } };
            var honeyChest = new ChestRule { Id = "honey", Items = { "Honey" } };
            if (RuleResolver.MatchingDestinations(new[] { cropsChest, pantry }, "Honey", category).Single().Id != "crops" ||
                RuleResolver.MatchingDestinations(new[] { cropsChest, pantry, honeyChest }, "Honey", category).Single().Id != "honey" ||
                FarmHarvestRules.DeliveryCategory(HarvestStorage.Normal, ItemCategory.Food) != ItemCategory.Food)
                throw new Exception("Farm honey uses the crop destination unless a specific honey rule applies.");
            if (FarmHarvestRules.HoneyUnitsForTrip(0, 1, 50) != 0 ||
                FarmHarvestRules.HoneyUnitsForTrip(4, 3, 50) != 4 ||
                FarmHarvestRules.HoneyUnitsForTrip(4, 3, 10) != 3)
                throw new Exception("Honey pickup must preserve empty hives and leave any units beyond one cargo stack.");

            foreach (var seed in new[] { "CarrotSeeds", "TurnipSeeds", "OnionSeeds", "KaleSeeds", "OatSeeds", "PoteitrSeeds" })
                Check(seed, true, 12, 9, 12);

            foreach (var produce in new[] { "Carrot", "Turnip", "Onion", "Barley", "Flax" }) {
                Check(produce, true, 4, 0, 3);
                Check(produce, true, 4, 2, 1);
                Check(produce, true, 1, 0, 1);
                Check(produce, true, 4, 3, 0);
                Check(produce, true, 4, 5, 0);
                Check(produce, true, 10, 3, 5, plantingDemand: 8);
                Check(produce, true, 2, 3, 2, plantingDemand: 8);
                Check(produce, true, 4, 8, 0, plantingDemand: 8);
            }
            Check("OnionSeeds", true, 12, 30, 12, plantingDemand: 8);
            Check("Bread", false, 5, 0, 0, plantingDemand: 8);
            Check("Kale", false, 3, 0, 0);
            Check("Poteitr", false, 3, 0, 0);
            Check("Carrot", false, 1, 0, 0);
            Check("CarrotSeeds", false, 4, 0, 4);
            var crops = new[] { "Onion", "OnionSeeds", "CarrotSeeds", "TurnipSeeds", "Carrot" };
            var ordered = FarmHarvestRules.OrderCrops(crops, crop => crop, crop => Array.IndexOf(crops, crop)).ToArray();
            if (!ordered.SequenceEqual(new[] { "OnionSeeds", "CarrotSeeds", "TurnipSeeds", "Onion", "Carrot" }))
                throw new Exception("Seed crops must be tried before produce, with nearer crops first within each group.");
            var missing = FarmHarvestRules.MissingPlantingMessage(new[] { "Turnip seeds", "Carrot", "Carrot", "" });
            if (missing != "I need Carrot, Turnip seeds in my seed chest.")
                throw new Exception("Missing supply message must name each distinct planting item in a stable order.");
            if (FarmHarvestRules.MissingPlantingMessage(new string[0]) != "")
                throw new Exception("A supplied farm must have no missing supply message.");
            var farmer = new QuartermasterConfig { Role = SettlerRole.Farmer, Revision = 7, Enabled = true, HasHome = true, SeedChest = "supply" };
            if (!FarmHarvestRules.CanHandOff(farmer, 7) || FarmHarvestRules.CanHandOff(farmer, 6))
                throw new Exception("A farm handoff must match the current work configuration.");
            farmer.Enabled = false;
            if (FarmHarvestRules.CanHandOff(farmer, 7))
                throw new Exception("A paused farmer must keep its current simulation owner.");
            farmer.Enabled = true;
            farmer.Role = SettlerRole.Sorter;
            if (FarmHarvestRules.CanHandOff(farmer, 7))
                throw new Exception("Sorting must keep native simulation ownership.");
            farmer.Role = SettlerRole.Farmer;
            farmer.SeedChest = "";
            if (FarmHarvestRules.CanHandOff(farmer, 7))
                throw new Exception("A farmer without a seed chest must keep its current simulation owner.");
            if (!FarmHarvestRules.MatchesOwnership(17, 17, 4, 4, 9, 9) ||
                FarmHarvestRules.MatchesOwnership(17, 21, 4, 4, 9, 9) ||
                FarmHarvestRules.MatchesOwnership(17, 17, 4, 6, 9, 9) ||
                FarmHarvestRules.MatchesOwnership(17, 17, 4, 4, 9, 11) ||
                FarmHarvestRules.MatchesOwnership(0, 0, 4, 4, 9, 9))
                throw new Exception("A delayed farm-object handoff must be rejected after either object changes ownership.");
            Console.WriteLine("Farm harvest routing tests passed.");
        }

        private static void Check(string prefab, bool plantingItem, int harvested, int stock, int expected, int plantingDemand = 0)
        {
            var storage = FarmHarvestRules.StorageFor(prefab, plantingItem);
            var actual = FarmHarvestRules.SeedChestAmount(storage, harvested, stock, plantingDemand);
            if (actual != expected)
                throw new Exception(prefab + " with " + stock + " in stock: expected " + expected + " for seed storage, got " + actual);
        }
    }
}
