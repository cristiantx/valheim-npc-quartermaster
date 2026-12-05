using System;

namespace ValheimNpcCompanions.Tests
{
    public static class EquipmentRulesTests
    {
        public static void Run()
        {
            SlotClassification();
            SkillAndAttackMetadataClassification();
            TwoHandedClassification();
            PairingRules();
            AddRules();
            SameInventoryMoveDoesNotDuplicateIncoming();
        }

        private static void SlotClassification()
        {
            Equal(EquipmentSlot.Weapon, EquipmentRules.Slot("OneHandedWeapon"), "one-handed weapon slot");
            Equal(EquipmentSlot.Weapon, EquipmentRules.Slot("TwoHandedWeapon"), "two-handed weapon slot");
            Equal(EquipmentSlot.Weapon, EquipmentRules.Slot("TwoHandedWeaponLeft"), "left two-handed weapon slot");
            Equal(EquipmentSlot.Shield, EquipmentRules.Slot("Shield"), "shield slot");
            Equal(EquipmentSlot.Unsupported, EquipmentRules.Slot("Bow"), "bows unsupported");
            Equal(EquipmentSlot.Unsupported, EquipmentRules.Slot("Staff"), "magic equipment unsupported");
            Equal(EquipmentSlot.Unsupported, EquipmentRules.Slot("Tool"), "tools unsupported");
            Equal(EquipmentSlot.Unsupported, EquipmentRules.Slot("Torch"), "torches unsupported");
            Equal(EquipmentSlot.Unsupported, EquipmentRules.Slot("Ammo"), "ammo unsupported");
            Equal(EquipmentSlot.Unsupported, EquipmentRules.Slot("onehandedweapon"), "slot names are case-sensitive");
            Equal(EquipmentSlot.Unsupported, EquipmentRules.Slot(null), "null is unsupported");
        }

        private static void TwoHandedClassification()
        {
            True(EquipmentRules.IsTwoHanded("TwoHandedWeapon"), "two-handed type recognized");
            True(EquipmentRules.IsTwoHanded("TwoHandedWeaponLeft"), "left two-handed type recognized");
            False(EquipmentRules.IsTwoHanded("OneHandedWeapon"), "one-handed type is not two-handed");
            False(EquipmentRules.IsTwoHanded("Shield"), "shield is not two-handed");
        }

        private static void SkillAndAttackMetadataClassification()
        {
            Equal(EquipmentSlot.Unsupported,
                EquipmentRules.Slot("TwoHandedWeaponLeft", "Crossbows", "Projectile"),
                "crossbow is not a melee weapon");
            Equal(EquipmentSlot.Unsupported,
                EquipmentRules.Slot("TwoHandedWeapon", "ElementalMagic", "Projectile"),
                "elemental staff is not a melee weapon");
            Equal(EquipmentSlot.Unsupported,
                EquipmentRules.Slot("TwoHandedWeapon", "BloodMagic", "Area"),
                "blood magic staff is not a melee weapon");
            Equal(EquipmentSlot.Weapon,
                EquipmentRules.Slot("OneHandedWeapon", "Swords", "Horizontal"),
                "one-handed sword remains a melee weapon");
            Equal(EquipmentSlot.Weapon,
                EquipmentRules.Slot("TwoHandedWeapon", "Spears", "Vertical"),
                "melee spear remains a weapon");
            Equal(EquipmentSlot.Unsupported,
                EquipmentRules.Slot("OneHandedWeapon", "Axes", "ProjectileBurst"),
                "projectile mod attack type is unsupported");
        }

        private static void PairingRules()
        {
            True(EquipmentRules.CanPair(null, true), "unarmed and shield can pair");
            True(EquipmentRules.CanPair("OneHandedWeapon", true), "one-handed weapon and shield can pair");
            True(EquipmentRules.CanPair("OneHandedWeapon", false), "one-handed weapon alone is valid");
            True(EquipmentRules.CanPair("TwoHandedWeapon", false), "two-handed weapon alone is valid");
            True(EquipmentRules.CanPair("TwoHandedWeaponLeft", false), "left two-handed weapon alone is valid");
            False(EquipmentRules.CanPair("TwoHandedWeapon", true), "two-handed weapon cannot pair with shield");
            False(EquipmentRules.CanPair("TwoHandedWeaponLeft", true), "left two-handed weapon cannot pair with shield");
            False(EquipmentRules.CanPair("Bow", true), "unsupported weapon type cannot pair");
            False(EquipmentRules.CanPair("Shield", false), "shield is not a weapon type");
        }

        private static void AddRules()
        {
            True(EquipmentRules.CanAdd("OneHandedWeapon", null), "first weapon can be added");
            True(EquipmentRules.CanAdd("Shield", new[] { "OneHandedWeapon" }), "shield can be added beside one-handed weapon");
            True(EquipmentRules.CanAdd("TwoHandedWeapon", new[] { "Shield" }) == false,
                "two-handed weapon cannot be added beside shield");
            True(EquipmentRules.CanAdd("TwoHandedWeapon", new[] { "OneHandedWeapon" }) == false,
                "second weapon cannot be added");
            True(EquipmentRules.CanAdd("Shield", new[] { "Shield" }) == false, "second shield cannot be added");
            True(EquipmentRules.CanAdd("Bow", null) == false, "unsupported incoming type is rejected");
            True(EquipmentRules.CanAdd("Shield", new[] { "Bow" }) == false, "invalid existing type is rejected");
            True(EquipmentRules.CanAdd("Shield", new[] { "TwoHandedWeapon" }) == false,
                "shield cannot be added beside two-handed weapon");
            True(EquipmentRules.CanAdd("OneHandedWeapon", new[] { "OneHandedWeapon", "Shield" }) == false,
                "incoming duplicate cannot make invalid loadout valid");
        }

        private static void SameInventoryMoveDoesNotDuplicateIncoming()
        {
            True(EquipmentRules.CanAdd("OneHandedWeapon", new[] { "OneHandedWeapon", "Shield" }, true),
                "same-inventory move validates existing pair without counting incoming again");
            True(EquipmentRules.CanAdd("TwoHandedWeapon", new[] { "TwoHandedWeapon" }, true),
                "same-inventory two-handed move does not duplicate incoming");
            False(EquipmentRules.CanAdd("OneHandedWeapon", new[] { "TwoHandedWeapon", "Shield" }, true),
                "same-inventory move still rejects an invalid existing pair");
            False(EquipmentRules.CanAdd("Bow", new[] { "OneHandedWeapon" }, true),
                "same-inventory move still rejects unsupported incoming types");
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            if (!object.Equals(expected, actual))
                throw new InvalidOperationException(message + ": expected " + expected + ", got " + actual + ".");
        }

        private static void True(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }

        private static void False(bool value, string message)
        {
            if (value) throw new InvalidOperationException(message);
        }
    }
}
