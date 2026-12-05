using System;
using System.Collections.Generic;

namespace ValheimNpcCompanions
{
    public enum EquipmentSlot
    {
        Unsupported, Weapon, Shield
    }

    public static class EquipmentRules
    {
        public static EquipmentSlot Slot(string type)
        {
            if (string.Equals(type, "OneHandedWeapon", StringComparison.Ordinal) ||
                string.Equals(type, "TwoHandedWeapon", StringComparison.Ordinal) ||
                string.Equals(type, "TwoHandedWeaponLeft", StringComparison.Ordinal))
                return EquipmentSlot.Weapon;
            if (string.Equals(type, "Shield", StringComparison.Ordinal)) return EquipmentSlot.Shield;
            return EquipmentSlot.Unsupported;
        }

        public static EquipmentSlot Slot(string type, string skill, string attackType)
        {
            if (string.Equals(skill, "Bows", StringComparison.Ordinal) ||
                string.Equals(skill, "Crossbows", StringComparison.Ordinal) ||
                string.Equals(skill, "ElementalMagic", StringComparison.Ordinal) ||
                string.Equals(skill, "BloodMagic", StringComparison.Ordinal) ||
                (!string.IsNullOrEmpty(attackType) && attackType.IndexOf("Projectile", StringComparison.Ordinal) >= 0))
                return EquipmentSlot.Unsupported;
            return Slot(type);
        }

        public static bool IsTwoHanded(string type)
        {
            return string.Equals(type, "TwoHandedWeapon", StringComparison.Ordinal) ||
                string.Equals(type, "TwoHandedWeaponLeft", StringComparison.Ordinal);
        }

        public static bool CanPair(string weaponType, bool hasShield)
        {
            if (string.IsNullOrEmpty(weaponType)) return true; // Unarmed guards may carry a shield.
            if (Slot(weaponType) != EquipmentSlot.Weapon) return false;
            return !hasShield || !IsTwoHanded(weaponType);
        }

        public static bool CanAdd(string incomingType, IEnumerable<string> existingTypes, bool sameInventoryMove = false)
        {
            var incomingSlot = Slot(incomingType);
            if (incomingSlot == EquipmentSlot.Unsupported) return false;

            var hasWeapon = false;
            var hasShield = false;
            string existingWeapon = null;
            if (existingTypes != null)
            {
                foreach (var type in existingTypes)
                {
                    var slot = Slot(type);
                    if (slot == EquipmentSlot.Unsupported) return false;
                    if (slot == EquipmentSlot.Weapon)
                    {
                        if (hasWeapon) return false;
                        hasWeapon = true;
                        existingWeapon = type;
                    }
                    else
                    {
                        if (hasShield) return false;
                        hasShield = true;
                    }
                }
            }

            if (sameInventoryMove) return CanPair(existingWeapon, hasShield);
            if (incomingSlot == EquipmentSlot.Weapon && hasWeapon) return false;
            if (incomingSlot == EquipmentSlot.Shield && hasShield) return false;

            var weapon = incomingSlot == EquipmentSlot.Weapon ? incomingType : existingWeapon;
            return CanPair(weapon, incomingSlot == EquipmentSlot.Shield || hasShield);
        }
    }
}
