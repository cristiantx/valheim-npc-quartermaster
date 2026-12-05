using System;
using System.Collections.Generic;

namespace ValheimNpcCompanions
{
    public enum GuardTier
    {
        Wood, Bronze, Iron, Silver, BlackMetal, Mistlands, Ashlands
    }

    public static class GuardWeaponRules
    {
        private static readonly Dictionary<string, GuardTier> ResourceTiers = BuildResourceTiers();
        private static readonly Dictionary<string, GuardTier> WeaponTiers = BuildWeaponTiers();
        private static readonly string[] CanonicalWeapons =
        {
            "Club", "SwordBronze", "SwordIron", "SwordSilver", "SwordBlackmetal", "SwordMistwalker", "SwordNiedhogg"
        };

        public static GuardTier ResolveTier(string weaponPrefab, IEnumerable<string> recipeResourcePrefabs)
        {
            var weaponTier = GuardTier.Wood;
            var hasWeaponTier = weaponPrefab != null && WeaponTiers.TryGetValue(weaponPrefab, out weaponTier);
            if (!hasWeaponTier) weaponTier = GuardTier.Wood;

            var best = weaponTier;
            if (recipeResourcePrefabs != null)
            {
                foreach (var resource in recipeResourcePrefabs)
                {
                    GuardTier tier;
                    if (resource == null || !ResourceTiers.TryGetValue(resource, out tier)) continue;
                    if (tier > best) best = tier;
                }
            }
            return best;
        }

        public static string WeaponPrefab(GuardTier tier)
        {
            var index = (int)tier;
            return index >= 0 && index < CanonicalWeapons.Length ? CanonicalWeapons[index] : CanonicalWeapons[0];
        }

        private static Dictionary<string, GuardTier> BuildResourceTiers()
        {
            var result = new Dictionary<string, GuardTier>(StringComparer.Ordinal);
            Add(result, GuardTier.Wood, "Wood", "FineWood", "CoreWood", "RoundLog", "YggdrasilWood", "AncientBark", "Blackwood", "Stone", "Flint");
            Add(result, GuardTier.Bronze, "Copper", "Tin", "Bronze");
            Add(result, GuardTier.Iron, "Iron", "IronScrap");
            Add(result, GuardTier.Silver, "Silver");
            Add(result, GuardTier.BlackMetal, "BlackMetal", "BlackMetalScrap");
            Add(result, GuardTier.Mistlands, "RefinedEitr", "Carapace", "Mandible");
            Add(result, GuardTier.Ashlands, "Flametal", "FlametalNew");
            return result;
        }

        private static Dictionary<string, GuardTier> BuildWeaponTiers()
        {
            var result = new Dictionary<string, GuardTier>(StringComparer.Ordinal);
            Add(result, GuardTier.Wood, "Club", "Torch", "AxeStone", "AxeFlint", "AxeWood", "Bow", "BowFineWood", "SpearWood", "SpearFlint", "KnifeWood", "MaceWood", "SwordWood", "AtgeirWood", "BattleaxeWood", "THSwordWood", "SledgeStagbreaker", "PickaxeStone", "PickaxeAntler", "PlayerUnarmed");
            Add(result, GuardTier.Bronze, "SwordBronze", "AtgeirBronze", "AxeBronze", "MaceBronze", "SpearBronze", "KnifeCopper", "PickaxeBronze");
            Add(result, GuardTier.Iron, "SwordIron", "SwordIronFire", "AtgeirIron", "AxeIron", "MaceIron", "SpearElderbark", "Battleaxe", "BowHuntsman", "SledgeIron", "PickaxeIron");
            Add(result, GuardTier.Silver, "SwordSilver", "MaceSilver", "SpearWolfFang", "BowDraugrFang", "BattleaxeCrystal", "KnifeSilver");
            Add(result, GuardTier.BlackMetal, "SwordBlackmetal", "AtgeirBlackmetal", "AxeBlackMetal", "MaceNeedle", "KnifeBlackMetal", "BattleaxeBlackmetal", "CrossbowArbalest", "PickaxeBlackMetal");
            Add(result, GuardTier.Mistlands, "SwordMistwalker", "THSwordKrom", "AtgeirHimminAfl", "AxeJotunBane", "KnifeSkollAndHati", "SledgeDemolisher", "SpearCarapace", "BowSpineSnap", "StaffFireball", "StaffFrostOrbs", "StaffIceShards", "StaffShield", "StaffSkeleton", "StaffGreenRoots", "StaffLightning", "StaffSpiritCaller");
            Add(result, GuardTier.Ashlands, "SwordNiedhogg", "SwordNiedhoggBlood", "SwordNiedhoggNature", "SwordNiedhoggLightning", "AxeBerzerkr", "AxeBerzerkrBlood", "AxeBerzerkrLightning", "AxeBerzerkrNature", "BattleaxeSkullSplittur", "MaceEldner", "MaceEldnerBlood", "MaceEldnerLightning", "MaceEldnerNature", "BowAshlands", "BowAshlandsBlood", "BowAshlandsRoot", "BowAshlandsStorm", "CrossbowRipper", "CrossbowRipperBlood", "CrossbowRipperLightning", "CrossbowRipperNature", "SpearSplitner", "SpearSplitner_Blood", "SpearSplitner_Lightning", "SpearSplitner_Nature", "THSwordSlayer", "THSwordSlayerBlood", "THSwordSlayerLightning", "THSwordSlayerNature", "SwordDyrnwyn");
            return result;
        }

        private static void Add(Dictionary<string, GuardTier> map, GuardTier tier, params string[] prefabs)
        {
            for (var i = 0; i < prefabs.Length; i++) map[prefabs[i]] = tier;
        }
    }
}
