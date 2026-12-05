using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ValheimNpcCompanions
{
    public sealed partial class NpcEquipment
    {
        private static readonly System.Reflection.MethodInfo AddAtMethod = AccessTools.Method(typeof(Inventory), "AddItem", new[] { typeof(ItemDrop.ItemData), typeof(int), typeof(int), typeof(int), typeof(bool) });
        internal static bool AddAt(Inventory inventory, ItemDrop.ItemData item, int x, int y)
        { return (bool)AddAtMethod.Invoke(inventory, new object[] { item, item.m_stack, x, y, false }); }
        internal const string LayoutKey = "npcqm_inventory_layout_v2";
        internal const string OpenKey = "npcqm_inventory_editor_snapshot_v1";
        private static readonly System.Reflection.MethodInfo InventoryChanged = AccessTools.Method(typeof(Inventory), "Changed", new[] { typeof(bool), typeof(bool) });
        internal bool ObserveInventoryOwnership()
        {
            var key = view.GetZDO().GetString(OpenKey, "");
            var editor = QuartermasterNetwork.InventoryEditorToken(worker.Id);
            if (!worker.IsOwner || editor == "" || key == initialOpenKey || !key.StartsWith(editor + ":", StringComparison.Ordinal)) return false;
            var bytes = view.GetZDO().GetByteArray(ZDOVars.s_items, null); if (bytes == null) return false;
            var snapshot = Convert.ToBase64String(bytes);
            WorldAccess.Inventory(snapshot, 4, 1); // Lossless validation before touching the visible native inventory.
            // Container.Load refuses while native GUI marks it in-use. Synchronization is
            // read-only and mutation remains disabled until the entire packet is verified.
            Loading.SetValue(storage, true);
            try { storage.GetInventory().Load(new ZPackage(bytes)); }
            finally { Loading.SetValue(storage, false); }
            if (!InventorySnapshots.Equivalent(WorldAccess.Serialize(storage.GetInventory()), snapshot) ||
                !InventorySnapshots.Equivalent(ProjectCargo(), view.GetZDO().GetString(WorldAccess.CargoKey, ""))) return false;
            observedOpenKey = key;
            return true;
        }
        internal bool InternalMutation { get { return mutating || storage && (bool)Loading.GetValue(storage); } }
        internal static bool IsFood(ItemDrop.ItemData item)
        { return item != null && item.m_stack > 0 && item.m_shared != null && item.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Consumable && NpcCareRules.IsFood(item.m_shared.m_food, item.m_shared.m_foodRegen, item.m_shared.m_foodBurnTime); }
        internal static int Destination(ItemDrop.ItemData item)
        { return IsFood(item) ? NpcCareRules.FoodSlot : Slot(item) == EquipmentSlot.Weapon ? 0 : Slot(item) == EquipmentSlot.Shield ? 1 : -1; }
        private ItemDrop.ItemData At(int slot) { return storage.GetInventory().GetItemAt(slot, 0); }
        internal bool IsCargo(ItemDrop.ItemData item)
        { return item != null && storage && storage.GetInventory().GetAllItems().Contains(item) && item.m_gridPos.x == NpcCareRules.CargoSlot; }
        internal bool EnsureLayout()
        {
            if (!worker || !worker.IsOwner || !storage || storage.GetInventory() == null || !view || !view.IsValid()) return false;
            if (view.GetZDO().GetBool(LayoutKey, false)) return true;
            if (storage.IsInUse()) return false;
            var saved = view.GetZDO().GetByteArray(ZDOVars.s_items, null);
            if (saved != null) WorldAccess.Inventory(Convert.ToBase64String(saved), 4, 1); // Fail before replacing unresolved legacy items.
            Refresh(storage);
            var inventory = storage.GetInventory();
            var items = inventory.GetAllItems().Select(i => i.Clone()).ToList();
            var placed = new HashSet<int>();
            foreach (var item in items) { var slot = Destination(item); if (slot < 0 || !placed.Add(slot)) return false; item.m_gridPos = new Vector2i(slot, 0); }
            if (!EquipmentRules.CanPair(items.Where(i => i.m_gridPos.x == 0).Select(i => i.m_shared.m_itemType.ToString()).FirstOrDefault(), placed.Contains(1))) return false;
            var cargo = WorldAccess.Inventory(view.GetZDO().GetString(WorldAccess.CargoKey, ""), 4, 1);
            if (cargo.NrOfItems() > 1) return false;
            foreach (var item in cargo.GetAllItems()) { var clone = item.Clone(); clone.m_gridPos = new Vector2i(NpcCareRules.CargoSlot, 0); items.Add(clone); }
            mutating = true;
            try {
                inventory.GetAllItems().Clear(); inventory.GetAllItems().AddRange(items);
                view.GetZDO().Set(LayoutKey, true);
                view.GetZDO().Set(WorldAccess.CargoKey, ProjectCargo());
                InventoryChanged.Invoke(inventory, new object[] { false, false });
                WorldAccess.SaveContainer.Invoke(storage, null);
                ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid);
            } finally { mutating = false; }
            return true;
        }
        private string ProjectCargo()
        {
            return WorldAccess.Serialize(NpcInventoryProjection.Cargo(storage.GetInventory()));
        }
        internal void ApplyCargo(string snapshot)
        {
            if (!EnsureLayout()) throw new InvalidOperationException("Settler inventory is not ready; cargo retained.");
            if (storage.IsInUse()) throw new InvalidOperationException("Settler inventory is open; cargo retained.");
            var native = view.GetZDO().GetByteArray(ZDOVars.s_items, null);
            if (native != null) WorldAccess.Inventory(Convert.ToBase64String(native), 4, 1);
            Refresh(storage); // A new simulation owner may still have stale gear/food in its Container.
            var cargo = WorldAccess.Inventory(snapshot, 4, 1);
            if (cargo.NrOfItems() > 1) throw new InvalidOperationException("Cargo has more than one stack; manual recovery required.");
            mutating = true;
            try {
                NpcInventoryProjection.ReplaceCargo(storage.GetInventory(), cargo);
                view.GetZDO().Set(WorldAccess.CargoKey, snapshot);
                InventoryChanged.Invoke(storage.GetInventory(), new object[] { false, false });
                WorldAccess.SaveContainer.Invoke(storage, null);
            } finally { mutating = false; }
        }
        internal void InventorySaved()
        {
            if (InternalMutation || !worker || !worker.IsOwner || !view.IsValid() || !view.GetZDO().GetBool(LayoutKey, false)) return;
            var projection = ProjectCargo();
            if (!InventorySnapshots.Equivalent(projection, view.GetZDO().GetString(WorldAccess.CargoKey, ""))) {
                if (worker.TransferPending) throw new InvalidOperationException("Cargo edit collided with an active transfer.");
                view.GetZDO().Set(WorldAccess.CargoKey, projection);
                worker.CargoEdited();
            }
            ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid);
        }
        internal bool MayAddAt(ItemDrop.ItemData item, int x, int y)
        { return InternalMutation || MayAdd(item) && y == 0 && x == Destination(item); }
        internal int SlotCapacity(ItemDrop.ItemData item)
        {
            var slot = Destination(item); if (slot < 0 || IsCargo(item)) return 0;
            var existing = At(slot);
            if (existing == item) return 0;
            if (existing == null) return Math.Min(item.m_stack, item.m_shared.m_maxStackSize);
            return IsFood(item) && WorldAccess.SameStack(existing, item) ? Math.Max(0, existing.m_shared.m_maxStackSize - existing.m_stack) : 0;
        }
        internal void ExtractTo(Inventory destination, ItemDrop.ItemData item)
        {
            if (!MayMutate() || !storage.GetInventory().GetAllItems().Contains(item)) return;
            mutating = true;
            try {
                var amount = WorldAccess.Put(destination, item, item.m_stack);
                if (amount > 0) storage.GetInventory().RemoveItem(item, amount);
            } finally { mutating = false; }
            InventorySaved();
        }
        internal ItemDrop.ItemData Food { get { return storage ? At(NpcCareRules.FoodSlot) : null; } }
        internal bool ConsumeFood(Action beforeSave)
        {
            if (!EnsureLayout() || worker.TransferPending || QuartermasterNetwork.IsEditing(worker.Id) || storage.IsInUse() || !IsFood(Food)) return false;
            mutating = true;
            try { beforeSave(); storage.GetInventory().RemoveItem(Food, 1); WorldAccess.SaveContainer.Invoke(storage, null); ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid); }
            finally { mutating = false; }
            return true;
        }
        private string GearSnapshot()
        {
            var inventory = new Inventory("Equipment", null, 2, 1);
            foreach (var item in storage.GetInventory().GetAllItems().Where(i => i.m_gridPos.x < 2)) inventory.GetAllItems().Add(item.Clone());
            return WorldAccess.Serialize(inventory);
        }
    }
    [HarmonyPatch(typeof(Container), "Save")]
    internal static class SaveNpcInventoryCargo
    { private static void Postfix(Container __instance) { var equipment = NpcEquipment.Owner(__instance); if (equipment) equipment.InventorySaved(); } }
    [HarmonyPatch(typeof(Inventory), "AddItem", new[] { typeof(ItemDrop.ItemData) })]
    internal static class NpcFixedAutoSlot
    {
        private static bool Prefix(Inventory __instance, ItemDrop.ItemData item, ref bool __result)
        {
            var equipment = NpcEquipment.Owner(__instance);
            if (!equipment || equipment.InternalMutation) return true;
            if (!equipment.MayAdd(item)) { __result = false; return false; }
            __result = NpcEquipment.AddAt(__instance, item, NpcEquipment.Destination(item), 0);
            return false;
        }
    }
    [HarmonyPatch(typeof(Inventory), "AddItem", new[] { typeof(ItemDrop.ItemData), typeof(Vector2i) })]
    internal static class NpcFixedPositionSlot
    {
        private static bool Prefix(Inventory __instance, ItemDrop.ItemData item, Vector2i pos, ref bool __result)
        {
            var equipment = NpcEquipment.Owner(__instance); if (!equipment || equipment.InternalMutation) return true;
            if (!equipment.MayAddAt(item, pos.x, pos.y)) { __result = false; return false; }
            __result = NpcEquipment.AddAt(__instance, item, pos.x, pos.y); return false;
        }
    }
    [HarmonyPatch(typeof(Inventory), "AddItem", new[] { typeof(ItemDrop.ItemData), typeof(int), typeof(int), typeof(int), typeof(bool) })]
    internal static class NpcFixedAmountSlot
    {
        private static bool Prefix(Inventory __instance, ItemDrop.ItemData item, int x, int y, ref bool __result)
        { var equipment = NpcEquipment.Owner(__instance); if (!equipment || equipment.MayAddAt(item, x, y)) return true; __result = false; return false; }
    }
}
