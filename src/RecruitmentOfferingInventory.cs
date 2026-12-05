using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace ValheimNpcCompanions
{
    internal static class RecruitmentOfferingInventory
    {
        private static readonly Dictionary<Inventory, RecruitmentBoard> Boards = new Dictionary<Inventory, RecruitmentBoard>();
        private static readonly FieldInfo Loading = AccessTools.Field(typeof(Container), "m_loading");
        internal static void Register(Container container)
        { var board = container.GetComponent<RecruitmentBoard>(); if (board && container.GetInventory() != null) Boards[container.GetInventory()] = board; }
        internal static void Remove(RecruitmentBoard board)
        { foreach (var pair in Boards.Where(p => p.Value == board).ToArray()) Boards.Remove(pair.Key); }
        internal static bool MayMutate(Inventory inventory)
        {
            RecruitmentBoard board;
            if (inventory == null || !Boards.TryGetValue(inventory, out board) || !board) return true;
            if ((bool)Loading.GetValue(board.Offerings)) return true;
            var view = board.GetComponent<ZNetView>();
            return view && view.IsValid() && view.IsOwner() && !RecruitmentBoard.Locked(board.Offerings);
        }
    }
    [HarmonyPatch(typeof(Container), "Awake")]
    internal static class RegisterRecruitmentOfferingInventory
    { private static void Postfix(Container __instance) { RecruitmentOfferingInventory.Register(__instance); } }
    [HarmonyPatch]
    internal static class RecruitmentOfferingMutationGuard
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Inventory), "AddItem", new[] { typeof(ItemDrop.ItemData) });
            yield return AccessTools.Method(typeof(Inventory), "AddItem", new[] { typeof(ItemDrop.ItemData), typeof(Vector2i) });
            yield return AccessTools.Method(typeof(Inventory), "AddItem", new[] { typeof(ItemDrop.ItemData), typeof(int), typeof(int), typeof(int), typeof(bool) });
            yield return AccessTools.Method(typeof(Inventory), "RemoveItem", new[] { typeof(ItemDrop.ItemData) });
            yield return AccessTools.Method(typeof(Inventory), "RemoveItem", new[] { typeof(ItemDrop.ItemData), typeof(int) });
        }
        private static bool Prefix(Inventory __instance, ref bool __result)
        { if (RecruitmentOfferingInventory.MayMutate(__instance)) return true; __result = false; return false; }
    }
    [HarmonyPatch]
    internal static class RecruitmentOfferingMoveGuard
    {
        private static IEnumerable<MethodBase> TargetMethods()
        { return typeof(Inventory).GetMethods().Where(m => m.Name == "MoveItemToThis" || m.Name == "MoveAll"); }
        private static bool Prefix(Inventory __instance, Inventory fromInventory)
        { return RecruitmentOfferingInventory.MayMutate(__instance) && RecruitmentOfferingInventory.MayMutate(fromInventory); }
    }
    [HarmonyPatch(typeof(Humanoid), "DropItem")]
    internal static class RecruitmentOfferingDropGuard
    {
        private static bool Prefix(Inventory inventory, ref bool __result)
        { if (RecruitmentOfferingInventory.MayMutate(inventory)) return true; __result = false; return false; }
    }
    [HarmonyPatch(typeof(InventoryGui), "OnSelectedItem")]
    internal static class RecruitmentOfferingClickGuard
    {
        private static readonly FieldInfo Current = AccessTools.Field(typeof(InventoryGui), "m_currentContainer");
        private static bool Prefix(InventoryGui __instance)
        {
            var container = Current.GetValue(__instance) as Container;
            return !container || !container.GetComponent<RecruitmentBoard>() || RecruitmentOfferingInventory.MayMutate(container.GetInventory());
        }
    }
}
