using HarmonyLib;
using UnityEngine;

namespace ValheimNpcCompanions
{
    // Vanilla TextInput supplies keyboard/controller input and restores controls on close.
    public sealed class ChestNameReceiver : MonoBehaviour, TextReceiver
    {
        public string GetText() { return WorldAccess.ChestName(WorldAccess.Key(GetComponent<Container>())); }
        public void SetText(string text)
        {
            if (!this) return;
            var chest = GetComponent<Container>();
            if (!chest) return;
            QuartermasterNetwork.Request(new QuartermasterMessage {
                Kind = "chestname", Chest = WorldAccess.Key(chest), Name = (text ?? "").Trim()
            }, reply => {
                if (MessageHud.instance) MessageHud.instance.ShowMessage(MessageHud.MessageType.Center,
                    reply.Error ?? "Chest name saved. Refresh chests in the helper panel.");
            });
        }
    }

    [HarmonyPatch(typeof(Container), "Interact")]
    internal static class RenameChestInteraction
    {
        private static bool Prefix(Container __instance, Humanoid character, bool hold, bool alt, ref bool __result)
        {
            if (!alt || hold || character != Player.m_localPlayer) return true;
            string reason;
            if (!WorldAccess.Eligible(__instance, Player.m_localPlayer.GetPlayerID(), out reason)) return true;
            __result = true;
            if (QuartermasterUI.IsOpen || QuartermasterNetwork.IsReserved(WorldAccess.Key(__instance))) return false;
            ChestStorageUI.Open(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(Container), "GetHoverText")]
    internal static class NamedChestHover
    {
        private static void Postfix(Container __instance, ref string __result)
        {
            if (!Player.m_localPlayer) return;
            string reason;
            if (!WorldAccess.Eligible(__instance, Player.m_localPlayer.GetPlayerID(), out reason)) return;
            var name = WorldAccess.ChestName(WorldAccess.Key(__instance));
            if (name.Length > 0) __result = name + "\n" + __result;
            __result += "\n[Shift+E] Manage storage";
        }
    }
}
