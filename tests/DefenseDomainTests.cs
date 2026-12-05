using System;
using System.Collections.Generic;

namespace ValheimNpcCompanions.Tests
{
    public static class DefenseDomainTests
    {
        public static void Run()
        {
            ResourceTiers();
            HighestIngredientWins();
            RecipeInferenceIsWeaponAgnostic();
            UnknownsDefaultToWood();
            PrefabMatchingIsCaseSensitive();
            CanonicalWeaponPrefabs();
        }

        private static void ResourceTiers()
        {
            Tier(GuardTier.Wood, "Club", "Wood");
            Tier(GuardTier.Wood, "Club", "Stone");
            Tier(GuardTier.Wood, "Club", "Flint");
            Tier(GuardTier.Bronze, "SwordBronze", "Copper");
            Tier(GuardTier.Bronze, "SwordBronze", "Tin");
            Tier(GuardTier.Bronze, "SwordBronze", "Bronze");
            Tier(GuardTier.Iron, "SwordIron", "Iron");
            Tier(GuardTier.Iron, "SwordIron", "IronScrap");
            Tier(GuardTier.Silver, "SwordSilver", "Silver");
            Tier(GuardTier.BlackMetal, "SwordBlackmetal", "BlackMetal");
            Tier(GuardTier.BlackMetal, "SwordBlackmetal", "BlackMetalScrap");
            Tier(GuardTier.Mistlands, "SwordMistwalker", "RefinedEitr");
            Tier(GuardTier.Mistlands, "SwordMistwalker", "Carapace");
            Tier(GuardTier.Mistlands, "SwordMistwalker", "Mandible");
            Tier(GuardTier.Ashlands, "SwordNiedhogg", "Flametal");
            Tier(GuardTier.Ashlands, "SwordNiedhogg", "FlametalNew");
        }

        private static void HighestIngredientWins()
        {
            Equal(GuardTier.Ashlands, GuardWeaponRules.ResolveTier("SwordBronze",
                new[] { "Wood", "Bronze", "Carapace", "FlametalNew" }), "highest ingredient tier wins");
            Equal(GuardTier.Ashlands, GuardWeaponRules.ResolveTier("SwordNiedhogg",
                new[] { "Iron", "RefinedEitr", "Stone" }), "lower recipe ingredient does not downgrade weapon fallback");
            Equal(GuardTier.BlackMetal, GuardWeaponRules.ResolveTier("MaceNeedle",
                new[] { "Iron", "Needle" }), "recipe materials do not downgrade a known late-game weapon");
            Equal(GuardTier.Iron, GuardWeaponRules.ResolveTier("SwordBronze",
                new[] { "Bronze", "Iron" }), "higher recipe material upgrades a known lower-tier weapon");
        }

        private static void RecipeInferenceIsWeaponAgnostic()
        {
            Equal(GuardTier.Silver, GuardWeaponRules.ResolveTier("BowFineWood",
                new[] { "FineWood", "Silver", "DeerHide" }), "bow tier comes from recipe ingredients");
            Equal(GuardTier.Iron, GuardWeaponRules.ResolveTier("PickaxeStone",
                new[] { "Wood", "Iron" }), "tool tier comes from recipe ingredients");
        }

        private static void UnknownsDefaultToWood()
        {
            Equal(GuardTier.Wood, GuardWeaponRules.ResolveTier("UnknownWeapon", new[] { "UnknownMaterial" }),
                "unknown weapon and materials default safely to wood");
            Equal(GuardTier.Wood, GuardWeaponRules.ResolveTier("UnknownWeapon", null), "unknown weapon defaults safely to wood");
        }

        private static void PrefabMatchingIsCaseSensitive()
        {
            Equal(GuardTier.Wood, GuardWeaponRules.ResolveTier("UnknownWeapon", new[] { "copper" }),
                "resource prefab identity is ordinal and case-sensitive");
            Equal(GuardTier.Wood, GuardWeaponRules.ResolveTier("swordiron", null),
                "weapon prefab identity is ordinal and case-sensitive");
            Equal(GuardTier.Iron, GuardWeaponRules.ResolveTier("SwordIron", null), "exact weapon prefab matches");
        }

        private static void CanonicalWeaponPrefabs()
        {
            var tiers = new[] { GuardTier.Wood, GuardTier.Bronze, GuardTier.Iron, GuardTier.Silver,
                GuardTier.BlackMetal, GuardTier.Mistlands, GuardTier.Ashlands };
            var expected = new[] { "Club", "SwordBronze", "SwordIron", "SwordSilver", "SwordBlackmetal", "SwordMistwalker", "SwordNiedhogg" };
            for (var i = 0; i < tiers.Length; i++) Equal(expected[i], GuardWeaponRules.WeaponPrefab(tiers[i]), "canonical weapon for " + tiers[i]);
        }

        private static void Tier(GuardTier expected, string weapon, string resource)
        {
            Equal(expected, GuardWeaponRules.ResolveTier(weapon, new[] { resource }), "resource tier for " + resource);
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException(message + ": expected " + expected + ", got " + actual + ".");
        }
    }
}
