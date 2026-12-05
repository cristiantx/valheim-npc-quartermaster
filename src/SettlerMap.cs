using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;

namespace ValheimNpcCompanions
{
    internal static class SettlerMap
    {
        private static ConfigEntry<bool> enabled;
        private static Minimap map;
        private static ZDOMan world;
        private static int generation = -1, requestEpoch;
        private static bool pending;
        private static float nextTick, nextRequest, receivedAt, cacheAt;
        private static string hostCache;
        private static readonly Dictionary<string, Minimap.PinData> pins = new Dictionary<string, Minimap.PinData>(StringComparer.Ordinal);
        private static List<SettlerMapEntry> entries = new List<SettlerMapEntry>();
        internal static void Configure(ConfigFile config) { enabled = config.Bind("Map", "ShowSettlers", true, "Show named gold settler markers on the minimap and world map."); }
        private static void ClearPins()
        {
            if (map) foreach (var pin in pins.Values) map.RemovePin(pin);
            pins.Clear();
        }
        internal static void Reset()
        {
            ClearPins(); map = null; world = null; entries.Clear(); hostCache = null;
            pending = false; nextTick = nextRequest = receivedAt = cacheAt = 0; generation = -1; requestEpoch++;
        }
        internal static bool Receive(long sender, QuartermasterMessage message)
        {
            if (message.Kind != "settler_map") return false;
            if (!ZNet.instance || !ZNet.instance.IsServer() || QuartermasterNetwork.PlayerId(sender) == 0) return true;
            if (sender != WorldAccess.Self && ZNet.instance.GetPeer(sender) == null) return true;
            EnsureWorld();
            if (hostCache == null || Time.realtimeSinceStartup >= cacheAt) {
                cacheAt = Time.realtimeSinceStartup + 2f;
                var records = new List<ZDO>(); int index = 0;
                while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(Plugin.PrefabName, records, ref index)) { }
                var snapshot = new List<SettlerMapEntry>();
                foreach (var record in records) {
                    if (!record.IsValid() || record.GetBool(RecruitmentVisitor.VisitorKey, false) || record.GetFloat(ZDOVars.s_health, 1) <= 0) continue;
                    var position = record.GetPosition();
                    snapshot.Add(new SettlerMapEntry { Id = record.m_uid.ToString(), Name = record.GetString(ZDOVars.s_tamedName, ""), X = position.x, Y = position.y, Z = position.z });
                }
                hostCache = JsonConvert.SerializeObject(snapshot);
            }
            QuartermasterNetwork.Reply(sender, message, null, hostCache); return true;
        }
        internal static void Tick()
        {
            EnsureWorld();
            if (!Player.m_localPlayer || world == null || !Minimap.instance || enabled == null || !enabled.Value) {
                ClearPins(); nextRequest = 0; return;
            }
            if (map != Minimap.instance) { ClearPins(); map = Minimap.instance; }
            if (Time.realtimeSinceStartup >= nextTick) {
                nextTick = Time.realtimeSinceStartup + 1f;
                if (receivedAt > 0 && Time.realtimeSinceStartup - receivedAt > 20f) { entries.Clear(); ClearPins(); }
                else Render();
            }
            if (pending || Time.realtimeSinceStartup < nextRequest) return;
            pending = true; nextRequest = Time.realtimeSinceStartup + 3f; var epoch = requestEpoch;
            QuartermasterNetwork.Request(new QuartermasterMessage { Kind = "settler_map" }, reply => {
                if (epoch != requestEpoch) return;
                pending = false;
                if (reply.Error != null || string.IsNullOrEmpty(reply.Data)) return;
                try {
                    var snapshot = JsonConvert.DeserializeObject<List<SettlerMapEntry>>(reply.Data);
                    if (snapshot == null || snapshot.Any(e => !SettlerMapRules.Valid(e))) return;
                    entries = snapshot.GroupBy(e => e.Id, StringComparer.Ordinal).Select(group => group.First()).ToList();
                    receivedAt = Time.realtimeSinceStartup;
                    if (enabled.Value && map && Player.m_localPlayer) Render();
                } catch (Exception ex) { Plugin.Log.LogWarning("Settler map snapshot rejected: " + ex.Message); }
            });
        }
        private static void EnsureWorld()
        {
            if (world == ZDOMan.instance && generation == QuartermasterNetwork.Generation) return;
            Reset(); world = ZDOMan.instance; generation = QuartermasterNetwork.Generation;
        }
        private static void Render()
        {
            if (!map) return;
            var positions = new Dictionary<string, Vector3>(StringComparer.Ordinal);
            var dead = new HashSet<string>(StringComparer.Ordinal);
            foreach (var character in Character.GetAllCharacters()) {
                if (!character || !character.GetComponent<Quartermaster>()) continue;
                var view = character.GetComponent<ZNetView>(); if (!view || !view.IsValid()) continue;
                var id = view.GetZDO().m_uid.ToString();
                if (character.GetHealth() <= 0 || view.GetZDO().GetBool(RecruitmentVisitor.VisitorKey, false)) dead.Add(id);
                else positions[id] = character.transform.position;
            }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in entries) {
                if (dead.Contains(entry.Id)) continue;
                seen.Add(entry.Id); var name = SettlerMapRules.Label(entry.Name);
                Vector3 position;
                if (!positions.TryGetValue(entry.Id, out position)) position = new Vector3(entry.X, entry.Y, entry.Z);
                Minimap.PinData pin;
                if (pins.TryGetValue(entry.Id, out pin) && pin.m_name != name) { map.RemovePin(pin); pins.Remove(entry.Id); pin = null; }
                if (pin == null) { pin = map.AddPin(position, Minimap.PinType.Player, name, false, false); pins[entry.Id] = pin; }
                pin.m_pos = position;
            }
            foreach (var id in pins.Keys.Where(id => !seen.Contains(id)).ToArray()) { map.RemovePin(pins[id]); pins.Remove(id); }
        }
        internal static void Paint(Minimap current)
        {
            if (current != map) return;
            foreach (var pin in pins.Values) {
                if (pin.m_iconElement) pin.m_iconElement.color = new Color(1f, .72f, .24f, 1f);
                if (pin.m_NamePinData != null && pin.m_NamePinData.PinNameText) pin.m_NamePinData.PinNameText.richText = false;
            }
        }
        internal static void PinsCleared(Minimap current) { if (current == map) { pins.Clear(); nextTick = 0; } }
    }
    [HarmonyPatch(typeof(Minimap), "UpdatePins")]
    internal static class PaintSettlerMapPins { private static void Postfix(Minimap __instance) { SettlerMap.Paint(__instance); } }
    [HarmonyPatch(typeof(Minimap), "ClearPins")]
    internal static class RebuildSettlerMapPins { private static void Postfix(Minimap __instance) { SettlerMap.PinsCleared(__instance); } }
}
