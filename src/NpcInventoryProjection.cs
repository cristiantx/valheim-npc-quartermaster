using System;
using UnityEngine;
namespace ValheimNpcCompanions
{
    internal static class NpcInventoryProjection
    {
        internal static Inventory Cargo(Inventory inventory)
        {
            var result = new Inventory("Sorting cargo", null, 4, 1);
            var item = inventory.GetItemAt(NpcCareRules.CargoSlot, 0);
            if (item != null) { var clone = item.Clone(); clone.m_gridPos = new Vector2i(0, 0); result.GetAllItems().Add(clone); }
            return result;
        }
        internal static void ReplaceCargo(Inventory inventory, Inventory cargo)
        {
            if (cargo.NrOfItems() > 1) throw new InvalidOperationException("Only one sorting cargo stack is supported.");
            inventory.GetAllItems().RemoveAll(i => i.m_gridPos.x == NpcCareRules.CargoSlot && i.m_gridPos.y == 0);
            foreach (var item in cargo.GetAllItems()) { var clone = item.Clone(); clone.m_gridPos = new Vector2i(NpcCareRules.CargoSlot, 0); inventory.GetAllItems().Add(clone); }
        }
    }
}
