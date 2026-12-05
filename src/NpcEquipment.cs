using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ValheimNpcCompanions
{
    public sealed partial class NpcEquipment : MonoBehaviour
    {
        internal const string ProxyMarker = "npcqm_equipment_proxy";
        private const string OldMarker = "npcqm_guard_gear";
        private static readonly Dictionary<Inventory, NpcEquipment> Owners = new Dictionary<Inventory, NpcEquipment>();
        private static readonly FieldInfo Loading = AccessTools.Field(typeof(Container), "m_loading");
        private static readonly FieldInfo InUse = AccessTools.Field(typeof(Container), "m_inUse");
        private static readonly FieldInfo CurrentContainer = AccessTools.Field(typeof(InventoryGui), "m_currentContainer");
        private static Quartermaster session;
        private static bool shown, ownershipObserved;
        private static string initialOpenKey, observedOpenKey;
        private static float requested;
        private static Action<string> sessionError;
        private static Action sessionClosed;
        private Quartermaster worker;
        private Humanoid body;
        private ZNetView view;
        private Container storage;
        private ItemDrop.ItemData weaponProxy, shieldProxy;
        private string equippedSnapshot;
        private bool mutating;
        internal bool HasWeapon { get { return weaponProxy != null; } }
        internal bool HasShield { get { return shieldProxy != null && shieldProxy.m_equipped; } }
        private void Awake()
        {
            worker = GetComponent<Quartermaster>(); body = GetComponent<Humanoid>(); view = GetComponent<ZNetView>();
            storage = GetComponentInChildren<Container>(true);
        }
        internal static void ConfigurePrefab(GameObject prefab)
        {
            prefab.AddComponent<NpcEquipment>();
            var child = new GameObject("QuartermasterEquipment"); child.transform.SetParent(prefab.transform, false);
            var container = child.AddComponent<Container>();
            container.m_rootObjectOverride = prefab.GetComponent<ZNetView>();
            container.m_name = "Settler inventory";
            container.m_width = 4; container.m_height = 1; container.m_privacy = Container.PrivacySetting.Public;
            container.m_checkGuardStone = false; container.m_autoDestroyEmpty = false;
            container.m_defaultItems = new DropTable(); container.m_openEffects = new EffectList(); container.m_closeEffects = new EffectList();
        }
        internal static NpcEquipment Owner(Container container)
        { return container ? container.GetComponentInParent<NpcEquipment>() : null; }
        internal static NpcEquipment Owner(Inventory inventory)
        { NpcEquipment result; return inventory != null && Owners.TryGetValue(inventory, out result) && result ? result : null; }
        internal static void Register(Container container)
        {
            var owner = Owner(container); var inventory = container.GetInventory();
            if (owner && inventory != null) { owner.storage = container; Owners[inventory] = owner; }
        }
        internal static Container EquipmentContainer(Quartermaster npc)
        { var equipment = npc ? npc.GetComponent<NpcEquipment>() : null; return equipment ? equipment.storage ?? npc.GetComponentInChildren<Container>(true) : null; }
        internal static Inventory WorkingInventory(Quartermaster npc)
        { var data = npc ? WorldAccess.Data(npc.Id) : null; return WorldAccess.Inventory(data == null ? "" : data.GetString(WorldAccess.CargoKey, ""), 4, 1); }
        internal static string EquipmentSummary(Quartermaster npc)
        {
            var container = EquipmentContainer(npc); if (!container || container.GetInventory() == null) return "Equipment unavailable";
            Refresh(container);
            var items = container.GetInventory().GetAllItems();
            var weapon = items.FirstOrDefault(i => i.m_gridPos.x == 0 && Slot(i) == EquipmentSlot.Weapon);
            var shield = items.FirstOrDefault(i => i.m_gridPos.x == 1 && Slot(i) == EquipmentSlot.Shield);
            return "Weapon: " + (weapon == null ? "Unarmed" : WorldAccess.Name(weapon)) + " • Shield: " + (shield == null ? "None" : WorldAccess.Name(shield));
        }
        internal static bool Busy(Quartermaster npc)
        { var container = EquipmentContainer(npc); return !npc || npc.TransferPending || !container || container.IsInUse(); }
        internal static bool Open(Quartermaster npc, Action<string> error, Action closed)
        {
            if (!npc || !Player.m_localPlayer || !InventoryGui.instance || Busy(npc) || npc.Guarding) {
                error("Finish guarding or the current transfer before editing the inventory."); return false;
            }
            if (session) { error("Close the current settler inventory first."); return false; }
            if (!QuartermasterNetwork.IsEquipmentEditor(npc.Id, WorldAccess.Self)) {
                error("Editing session expired. Reopen settler management."); return false;
            }
            // Borrow management's existing lease; editing the inventory never commits its draft.
            session = npc; shown = ownershipObserved = false; requested = Time.realtimeSinceStartup;
            initialOpenKey = WorldAccess.Data(npc.Id).GetString(OpenKey, ""); observedOpenKey = "";
            sessionError = error; sessionClosed = closed;
            try {
                var container = EquipmentContainer(npc); container.m_name = npc.DisplayName + " • Inventory";
                if (container.Interact(Player.m_localPlayer, false, false)) return true;
                EndSession(false); error("Settler inventory could not open. Please try again."); return false;
            } catch (Exception ex) { EndSession(false); error(ex.Message); return false; }
        }
        internal static void Tick()
        {
            if (!session) { if (sessionError != null) EndSession(true); return; }
            var container = EquipmentContainer(session);
            var current = InventoryGui.instance ? CurrentContainer.GetValue(InventoryGui.instance) as Container : null;
            var actor = session.GetComponent<Character>();
            if (!container || !Player.m_localPlayer || !actor || actor.IsDead() || Player.m_localPlayer.IsDead() ||
                session.Guarding || Vector3.Distance(session.transform.position, Player.m_localPlayer.transform.position) > 8f) { EndSession(true); return; }
            if (shown && ((ownershipObserved && !session.IsOwner) || !QuartermasterNetwork.IsEquipmentEditor(session.Id, WorldAccess.Self))) { EndSession(true); return; }
            if (current == container) {
                shown = true;
                try { if (!ownershipObserved && session.IsOwner && container.GetComponentInParent<NpcEquipment>().ObserveInventoryOwnership()) ownershipObserved = true; }
                catch (Exception) { var error = sessionError; EndSession(true); if (error != null) error("Settler inventory could not synchronize safely. Items were retained; reopen to retry."); return; }
                NpcInventoryLabels.Show(session, ownershipObserved);
                if (!ownershipObserved && Time.realtimeSinceStartup - requested > 12f) {
                    var error = sessionError; EndSession(true); if (error != null) error("Settler ownership handoff timed out. Try again.");
                }
                return;
            }
            if (shown) EndSession(false);
            else if (Time.realtimeSinceStartup - requested > 12f) {
                var error = sessionError; EndSession(false); if (error != null) error("Settler inventory could not be opened. Try again.");
            }
        }
        internal static void Shutdown() { EndSession(true); Owners.Clear(); }
        internal static void CloseActive() { EndSession(true); }
        private static void EndSession(bool closeInventory)
        {
            var previous = session; var container = previous ? EquipmentContainer(previous) : null;
            var closed = sessionClosed;
            session = null; shown = ownershipObserved = false; sessionError = null; sessionClosed = null;
            initialOpenKey = observedOpenKey = null;
            NpcInventoryLabels.Hide();
            if (closeInventory && InventoryGui.instance && container && (CurrentContainer.GetValue(InventoryGui.instance) as Container) == container)
                InventoryGui.instance.Hide();
            // Management owns the lease and draft, including after returning from native inventory.
            if (closed != null) closed();
        }
        private void LateUpdate()
        {
            if (worker && worker.IsOwner) {
                FlushDurability();
                if (!worker.Guarding && equippedSnapshot != null) ClearCombatGear();
            } else {
                if (equippedSnapshot != null) ClearCombatGear();
                if (storage) InUse.SetValue(storage, false);
            }
        }
        private void OnDestroy()
        {
            foreach (var pair in Owners.Where(p => p.Value == this).ToArray()) Owners.Remove(pair.Key);
            // Unloading/ownership handoff never releases canonical gear into the world.
        }
        internal static EquipmentSlot Slot(ItemDrop.ItemData item)
        {
            return item == null || item.m_shared == null ? EquipmentSlot.Unsupported : EquipmentRules.Slot(
                item.m_shared.m_itemType.ToString(), item.m_shared.m_skillType.ToString(),
                item.m_shared.m_attack == null ? "" : item.m_shared.m_attack.m_attackType.ToString());
        }
        internal bool MayMutate()
        {
            if (mutating || (storage && (bool)Loading.GetValue(storage))) return true;
            return worker && worker.IsOwner && session == worker && ownershipObserved && observedOpenKey != "" && view.GetZDO().GetString(OpenKey, "") == observedOpenKey &&
                view.GetZDO().GetBool(LayoutKey, false) && !worker.Guarding && !worker.TransferPending &&
                QuartermasterNetwork.IsEquipmentEditor(worker.Id, WorldAccess.Self);
        }
        internal bool MayAdd(ItemDrop.ItemData item)
        {
            if (mutating || (storage && (bool)Loading.GetValue(storage))) return true;
            if (!MayMutate() || item == null || IsCargo(item) || SlotCapacity(item) <= 0) return false;
            if (IsFood(item)) return true;
            if (item.m_stack != 1 || Slot(item) == EquipmentSlot.Unsupported) return false;
            var items = storage.GetInventory().GetAllItems().Where(i => i.m_gridPos.x < 2).ToList();
            return EquipmentRules.CanAdd(item.m_shared.m_itemType.ToString(), items.Select(i => i.m_shared.m_itemType.ToString()), items.Contains(item));
        }
        internal bool AllowRequest(long sender, bool opening = false)
        {
            if (!worker || !worker.IsOwner || worker.Guarding || worker.TransferPending || body.IsDead() ||
                !QuartermasterNetwork.IsEquipmentEditor(worker.Id, sender) || !EnsureLayout()) return false;
            if (storage.IsInUse() && sender != WorldAccess.Self) return false;
            FlushDurability();
            if (opening) view.GetZDO().Set(OpenKey, QuartermasterNetwork.InventoryEditorToken(worker.Id) + ":" + System.Guid.NewGuid().ToString("N"));
            ZDOMan.instance.ForceSendZDO(sender, view.GetZDO().m_uid);
            return true;
        }
        internal bool AllowResponse()
        {
            return session == worker && worker && !worker.Guarding && !worker.TransferPending && !body.IsDead() &&
                Player.m_localPlayer && !Player.m_localPlayer.IsDead() &&
                Vector3.Distance(transform.position, Player.m_localPlayer.transform.position) <= 8f &&
                QuartermasterNetwork.IsEquipmentEditor(worker.Id, WorldAccess.Self);
        }
        internal void ResponseRejected()
        {
            if (session == worker && !shown && (!InventoryGui.instance || (CurrentContainer.GetValue(InventoryGui.instance) as Container) != storage)) EndSession(false);
        }
        internal static void Refresh(Container container)
        { if (container && container.GetInventory() != null && !container.IsInUse()) WorldAccess.LoadContainer.Invoke(container, null); }
        internal bool EquipCombatGear()
        {
            if (!worker || !worker.IsOwner || !storage || storage.GetInventory() == null || storage.IsInUse()) return false;
            if (!EnsureLayout()) return false;
            Refresh(storage);
            var snapshot = GearSnapshot();
            var items = storage.GetInventory().GetAllItems().Where(i => i.m_gridPos.x < 2).ToList();
            var weapon = items.FirstOrDefault(i => Slot(i) == EquipmentSlot.Weapon);
            var shield = items.FirstOrDefault(i => Slot(i) == EquipmentSlot.Shield);
            if (items.Any(i => Slot(i) == EquipmentSlot.Unsupported) ||
                items.Count(i => Slot(i) == EquipmentSlot.Weapon) > 1 || items.Count(i => Slot(i) == EquipmentSlot.Shield) > 1 ||
                !EquipmentRules.CanPair(weapon == null ? "" : weapon.m_shared.m_itemType.ToString(), shield != null)) { ClearCombatGear(); return false; }
            if ((weapon != null && weapon.m_shared.m_useDurability && weapon.m_durability <= 0) ||
                (shield != null && shield.m_shared.m_useDurability && shield.m_durability <= 0)) { ClearCombatGear(); return false; }
            if (snapshot == equippedSnapshot && (weapon == null || (weaponProxy != null && weaponProxy.m_equipped)) &&
                (shield == null || (shieldProxy != null && shieldProxy.m_equipped))) return true;
            ClearCombatGear();
            weaponProxy = EquipProxy(weapon);
            if (weapon != null && weaponProxy == null) { ClearCombatGear(); return false; }
            shieldProxy = EquipProxy(shield);
            if (shield != null && shieldProxy == null) { ClearCombatGear(); return false; }
            equippedSnapshot = snapshot; return true;
        }
        private ItemDrop.ItemData EquipProxy(ItemDrop.ItemData original)
        {
            if (original == null) return null;
            var item = original.Clone(); item.m_equipped = false; item.m_customData[ProxyMarker] = "1";
            var inventory = body.GetInventory();
            if (!inventory.AddItem(item)) return null;
            var actual = inventory.GetAllItems().FirstOrDefault(i => i.m_customData.ContainsKey(ProxyMarker) && Slot(i) == Slot(item) && WorldAccess.ItemPrefab(i) == WorldAccess.ItemPrefab(item));
            if (actual != null && body.EquipItem(actual, false)) return actual;
            if (actual != null) inventory.RemoveItem(actual); return null;
        }
        internal void FlushDurability()
        {
            if (!worker || !worker.IsOwner || !storage || storage.GetInventory() == null || storage.IsInUse()) return;
            bool changed = false;
            foreach (var proxy in new[] { weaponProxy, shieldProxy }) {
                if (proxy == null) continue;
                var original = storage.GetInventory().GetAllItems().FirstOrDefault(i => i.m_gridPos.x < 2 && Slot(i) == Slot(proxy) && WorldAccess.ItemPrefab(i) == WorldAccess.ItemPrefab(proxy) && i.m_quality == proxy.m_quality);
                if (original == null || original.m_durability == proxy.m_durability) continue;
                original.m_durability = proxy.m_durability; changed = true;
            }
            if (changed) {
                WorldAccess.SaveContainer.Invoke(storage, null); equippedSnapshot = GearSnapshot();
                ZDOMan.instance.ForceSendZDO(view.GetZDO().m_uid);
            }
        }
        internal void ClearCombatGear()
        {
            if (!body) body = GetComponent<Humanoid>();
            foreach (var item in body.GetInventory().GetAllItems().Where(i => i.m_customData.ContainsKey(ProxyMarker) || i.m_customData.ContainsKey(OldMarker)).ToArray()) {
                body.UnequipItem(item, false); body.GetInventory().RemoveItem(item);
            }
            weaponProxy = shieldProxy = null; equippedSnapshot = null;
        }
        internal void DropEquipment()
        {
            if (!worker || !worker.IsOwner || !storage || storage.GetInventory() == null) return;
            if (session == worker) EndSession(true);
            FlushDurability(); ClearCombatGear(); Refresh(storage);
            mutating = true;
            try {
                var inventory = storage.GetInventory();
                foreach (var item in inventory.GetAllItems().Where(i => i.m_gridPos.x != NpcCareRules.CargoSlot).ToArray()) {
                    var drop = ItemDrop.DropItem(item.Clone(), item.m_stack, transform.position + Vector3.up, transform.rotation);
                    if (drop) inventory.RemoveItem(item);
                }
                WorldAccess.SaveContainer.Invoke(storage, null); ZDOMan.instance.ForceSendZDO(view.GetZDO().m_uid);
            } finally { mutating = false; }
        }
    }
    [HarmonyPatch(typeof(Container), "Awake")]
    internal static class RegisterNpcEquipmentInventory
    { private static void Postfix(Container __instance) { if (NpcEquipment.Owner(__instance)) NpcEquipment.Register(__instance); } }
    [HarmonyPatch]
    internal static class NpcEquipmentOpenGuard
    {
        private static IEnumerable<MethodBase> TargetMethods()
        { foreach (var name in new[] { "RPC_RequestOpen", "RPC_RequestStack", "RPC_RequestTakeAll" }) yield return AccessTools.Method(typeof(Container), name); }
        private static bool Prefix(Container __instance, long __0, MethodBase __originalMethod)
        {
            var equipment = NpcEquipment.Owner(__instance); if (!equipment) return true;
            if (equipment.AllowRequest(__0, __originalMethod.Name == "RPC_RequestOpen")) return true;
            var view = __instance.m_rootObjectOverride;
            if (view && view.IsValid() && view.IsOwner()) view.InvokeRPC(__0, "RPC_OpenResponse", false);
            return false;
        }
    }
    [HarmonyPatch]
    internal static class NpcEquipmentResponseGuard
    {
        private static IEnumerable<MethodBase> TargetMethods()
        { foreach (var name in new[] { "RPC_OpenResponse", "RPC_StackResponse", "RPC_TakeAllResponse" }) yield return AccessTools.Method(typeof(Container), name); }
        private static bool Prefix(Container __instance, bool __1)
        {
            var equipment = NpcEquipment.Owner(__instance); if (!equipment) return true;
            if (!__1) { equipment.ResponseRejected(); return true; }
            return equipment.AllowResponse();
        }
    }
    [HarmonyPatch]
    internal static class NpcEquipmentInsertGuard
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Inventory), "AddItem", new[] { typeof(ItemDrop.ItemData) });
            yield return AccessTools.Method(typeof(Inventory), "AddItem", new[] { typeof(ItemDrop.ItemData), typeof(Vector2i) });
            yield return AccessTools.Method(typeof(Inventory), "AddItem", new[] { typeof(ItemDrop.ItemData), typeof(int), typeof(int), typeof(int), typeof(bool) });
            yield return AccessTools.Method(typeof(Inventory), "CanAddItem", new[] { typeof(ItemDrop.ItemData), typeof(int) });
        }
        private static bool Prefix(Inventory __instance, ItemDrop.ItemData item, ref bool __result)
        { var equipment = NpcEquipment.Owner(__instance); if (!equipment || equipment.MayAdd(item)) return true; __result = false; return false; }
    }
    [HarmonyPatch]
    internal static class NpcEquipmentRemoveGuard
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Inventory), "RemoveItem", new[] { typeof(ItemDrop.ItemData) });
            yield return AccessTools.Method(typeof(Inventory), "RemoveItem", new[] { typeof(ItemDrop.ItemData), typeof(int) });
        }
        private static bool Prefix(Inventory __instance, ref bool __result)
        { var equipment = NpcEquipment.Owner(__instance); if (!equipment || equipment.MayMutate()) return true; __result = false; return false; }
    }
    [HarmonyPatch]
    internal static class NpcEquipmentMoveGuard
    {
        private static IEnumerable<MethodBase> TargetMethods()
        { return typeof(Inventory).GetMethods().Where(m => m.Name == "MoveItemToThis"); }
        private static bool Prefix(Inventory __instance, Inventory fromInventory, ItemDrop.ItemData item, MethodBase __originalMethod, object[] __args)
        {
            var source = NpcEquipment.Owner(fromInventory); var destination = NpcEquipment.Owner(__instance);
            if (source && source == destination) return false;
            if (source && !source.MayMutate()) return false;
            if (source && !destination && Player.m_localPlayer && __instance == Player.m_localPlayer.GetInventory()) {
                if (__originalMethod.GetParameters().Length == 2) { source.ExtractTo(__instance, item); return false; }
                var target = __instance.GetItemAt((int)__args[3], (int)__args[4]);
                if (target != null && !WorldAccess.SameStack(target, item)) return false;
            }
            return (!source || source.MayMutate()) && (!destination || destination.MayAdd(item));
        }
    }
    [HarmonyPatch(typeof(Inventory), "MoveAll")]
    internal static class NpcEquipmentMoveAllGuard
    {
        private static bool Prefix(Inventory __instance, Inventory fromInventory)
        {
            var source = NpcEquipment.Owner(fromInventory); var destination = NpcEquipment.Owner(__instance);
            if (source && !destination && Player.m_localPlayer && __instance == Player.m_localPlayer.GetInventory()) {
                if (source.MayMutate()) foreach (var item in fromInventory.GetAllItems().ToArray()) source.ExtractTo(__instance, item);
                return false;
            }
            return (!source || source.MayMutate()) && (!destination || destination.MayMutate());
        }
    }
    [HarmonyPatch(typeof(Humanoid), "DropItem")]
    internal static class NpcEquipmentDropGuard
    {
        private static bool Prefix(Inventory inventory, ref bool __result)
        { var equipment = NpcEquipment.Owner(inventory); if (!equipment || equipment.MayMutate()) return true; __result = false; return false; }
    }
}
