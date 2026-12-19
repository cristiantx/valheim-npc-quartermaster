using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ValheimNpcCompanions
{
    public sealed class ChestOption
    {
        public string Id = "", Label = "", Reason = "";
        public float Distance;
        public bool Assigned;
    }

    internal static class WorldAccess
    {
        private static Container[] loadedContainers = new Container[0];
        private static ZNetScene discoveryScene;
        private static float discoveryRefresh;
        internal static void InvalidateDiscovery() { discoveryScene = null; discoveryRefresh = -1; loadedContainers = new Container[0]; }
        internal static Container[] LoadedContainers()
        {
            if (discoveryScene != ZNetScene.instance || Time.unscaledTime >= discoveryRefresh) {
                discoveryScene = ZNetScene.instance; discoveryRefresh = Time.unscaledTime + .5f;
                loadedContainers = UnityEngine.Object.FindObjectsByType<Container>(FindObjectsSortMode.None);
            }
            return loadedContainers;
        }
        internal const string ConfigKey = "npcqm_config_v1";
        internal const string CargoKey = "npcqm_cargo_v1";
        internal const string JournalKey = "npcqm_transaction_v1";
        internal const string AssignmentKey = "npcqm_assignment_v1";
        internal const string ChestRulesKey = "npcqm_chest_rules_v1";
        internal const string AssignmentSequenceKey = "npcqm_assignment_sequence_v1";
        internal const string AssignmentOperationKey = "npcqm_assignment_operation_v1";
        private sealed class CachedChestRule { internal string Json; internal ChestRule Rule; }
        private static ZDOMan ruleWorld;
        private static readonly Dictionary<string, CachedChestRule> chestRuleCache = new Dictionary<string, CachedChestRule>(StringComparer.Ordinal);
        internal static ChestRule SavedChestRule(string id)
        {
            var data = Data(id); var json = data == null ? "" : data.GetString(ChestRulesKey, "");
            if (json == "") return ChestRulePersistence.Copy(null, id);
            if (ruleWorld != ZDOMan.instance) { ruleWorld = ZDOMan.instance; chestRuleCache.Clear(); }
            CachedChestRule cached;
            if (!chestRuleCache.TryGetValue(id, out cached) || cached.Json != json) {
                cached = new CachedChestRule { Json = json, Rule = JsonConvert.DeserializeObject<ChestRule>(json) };
                chestRuleCache[id] = cached;
            }
            return ChestRulePersistence.Copy(cached.Rule, id);
        }
        internal static bool HasSavedChestRules(string id)
        { var data = Data(id); return data != null && data.GetString(ChestRulesKey, "") != ""; }
        internal static Dictionary<string, ChestRule> RuleCatalog(QuartermasterConfig config, string extra)
        {
            var result = config.Chests.ToDictionary(c => c.Id, c => ChestRulePersistence.Copy(c, c.Id), StringComparer.Ordinal);
            foreach (var prefab in Chests) {
                var records = new List<ZDO>(); var index = 0;
                while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(prefab, records, ref index)) { }
                foreach (var record in records) {
                    if (Vector3.Distance(record.GetPosition(), Home(config)) > config.WorkRadius) continue;
                    var id = Key(record.m_uid); if (id == "" || result.ContainsKey(id)) continue;
                    result[id] = SavedChestRule(id);
                }
            }
            if (!string.IsNullOrEmpty(extra) && !result.ContainsKey(extra)) result[extra] = SavedChestRule(extra);
            return result;
        }
        internal const string StatusKey = "npcqm_status";
        internal const string ProblemKey = "npcqm_problem";
        internal const string LeaseKey = "npcqm_lease";
        internal const string CommitKey = "npcqm_commit";
        internal const string ChestNameKey = "npcqm_chest_name";
        internal const string SharedSourceKey = "npcqm_shared_source_v1";
        internal const string SourceRevisionKey = "npcqm_source_revision_v1";
        internal const string SourceOperationKey = "npcqm_source_operation_v1";
        internal static bool SharedSource(string id)
        { var data = Data(id); return data != null && data.GetBool(SharedSourceKey, false); }
        internal static bool CanCollectShared(string id, QuartermasterConfig config)
        {
            var data = Data(id);
            return data != null && !IsSeedSupply(id) && SourceRules.CanCollect(data.GetBool(SharedSourceKey, false), AssignedNpc(id) != "", config.HasHome,
                Vector3.Distance(data.GetPosition(), Home(config)), config.WorkRadius);
        }
        internal static List<ChestRule> Sources(QuartermasterConfig config)
        {
            var result = new List<ChestRule>(config.Chests);
            foreach (var chest in LoadedContainers()) {
                var view = View(chest);
                if (!view || !view.IsValid() || !view.GetZDO().GetBool(SharedSourceKey, false)) continue;
                var id = Key(chest);
                if (id != "" && !result.Any(r => r.Id == id) && CanCollectShared(id, config)) result.Add(new ChestRule { Id = id });
            }
            return result;
        }
        internal static List<string> ReservedChestIds()
        {
            var result = new List<string>();
            foreach (var prefab in Chests) {
                var records = new List<ZDO>(); var index = 0;
                while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(prefab, records, ref index)) { }
                // A durable reservation remains discoverable after a seed chest is unlinked.
                foreach (var record in records) if (TransferProtocolRules.TryReadReservation(record.GetString(LeaseKey, ""), out _, out _)) {
                    var id = Key(record.m_uid); if (id != "") result.Add(id);
                }
            }
            return result;
        }
        private static ZDOMan assignmentWorld;
        private static float assignmentRefresh;
        private static readonly Dictionary<string, List<string>> assignmentOwners = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        private static readonly HashSet<string> seedSupplies = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, List<QuartermasterConfig>> farmsBySeedChest = new Dictionary<string, List<QuartermasterConfig>>(StringComparer.Ordinal);
        internal static bool IsSeedSupply(string chest) { RefreshAssignments(); return seedSupplies.Contains(chest); }
        internal static IEnumerable<QuartermasterConfig> FarmsUsingSeedChest(string chest)
        {
            RefreshAssignments();
            return farmsBySeedChest.TryGetValue(chest, out var farms) ? (IEnumerable<QuartermasterConfig>)farms : Array.Empty<QuartermasterConfig>();
        }
        internal static void InvalidateAssignments() { assignmentRefresh = -1; }
        internal static void RefreshAssignments(bool force = false)
        {
            if (!force && assignmentWorld == ZDOMan.instance && Time.realtimeSinceStartup < assignmentRefresh) return;
            assignmentWorld = ZDOMan.instance; assignmentRefresh = Time.realtimeSinceStartup + 1f; assignmentOwners.Clear(); seedSupplies.Clear();
            farmsBySeedChest.Clear();
            if (assignmentWorld == null || !ZNetScene.instance) return;
            var npcs = new List<ZDO>(); var index = 0;
            while (!assignmentWorld.GetAllZDOsWithPrefabIterative(Plugin.PrefabName, npcs, ref index)) { }
            foreach (var npc in npcs) {
                var id = Key(npc.m_uid);
                var config = StoredConfig(npc);
                if (!string.IsNullOrEmpty(config.SeedChest)) {
                    seedSupplies.Add(config.SeedChest);
                    if (config.Role == SettlerRole.Farmer && config.HasHome && npc.GetFloat(ZDOVars.s_health, 1f) > 0f) {
                        if (!farmsBySeedChest.TryGetValue(config.SeedChest, out var farms))
                            farmsBySeedChest[config.SeedChest] = farms = new List<QuartermasterConfig>();
                        farms.Add(config);
                    }
                }
                foreach (var rule in config.Chests) {
                    List<string> owners;
                    if (!assignmentOwners.TryGetValue(rule.Id, out owners)) assignmentOwners[rule.Id] = owners = new List<string>();
                    if (!owners.Contains(id)) owners.Add(id);
                }
            }
            foreach (var owners in assignmentOwners.Values) owners.Sort(StringComparer.Ordinal);
        }
        internal static List<string> AssignmentOwners(string chest)
        {
            RefreshAssignments(); List<string> owners;
            return assignmentOwners.TryGetValue(chest, out owners) ? owners : new List<string>();
        }
        internal static string AssignedNpc(string chest)
        {
            var owners = AssignmentOwners(chest);
            var data = Data(chest); var marker = data == null ? "" : data.GetString(AssignmentKey, "");
            // Reverse markers are a replicated cache; never treat one as the assignment authority.
            return owners.Contains(marker) ? marker : owners.FirstOrDefault() ??
                (IsPersistentKey(marker) && Data(marker) == null ? marker : "");
        }
        internal static bool HasExplicitChestName(string id)
        { var data = Data(id); return data != null && data.GetString("npcqm_chest_name_operation_v1", "") != ""; }
        internal const string OwnerKey = "npcqm_owner"; // Legacy key: recruitment attribution, never player command authority.
        internal const string GuardKey = "npcqm_guard_home";
        internal const string GuardWeaponKey = "npcqm_guard_weapon";
        internal const string GuardQualityKey = "npcqm_guard_quality";
        internal const string RestSeatKey = "npcqm_rest_seat";
        internal const string RestModeKey = "npcqm_rest_mode";
        internal const string RestAnimationKey = "npcqm_rest_animation";
        internal const string RestStandKey = "npcqm_rest_stand";
        internal const string RestStandRotationKey = "npcqm_rest_stand_rotation";
        internal static string ChestName(string id)
        { var data = Data(id); return data == null ? "" : data.GetString(ChestNameKey, ""); }
        internal static readonly MethodInfo LoadContainer = AccessTools.Method(typeof(Container), "Load");
        internal static readonly MethodInfo SaveContainer = AccessTools.Method(typeof(Container), "Save");
        internal static readonly MethodInfo ContainerAccess = AccessTools.Method(typeof(Container), "CheckAccess");
        internal static readonly MethodInfo Move = AccessTools.Method(typeof(BaseAI), "MoveTo");
        private static readonly FieldInfo Wards = AccessTools.Field(typeof(PrivateArea), "m_allAreas");
        private static readonly MethodInfo WardEnabled = AccessTools.Method(typeof(PrivateArea), "IsEnabled");
        private static readonly MethodInfo WardInside = AccessTools.Method(typeof(PrivateArea), "IsInside");
        private static readonly MethodInfo WardPermitted = AccessTools.Method(typeof(PrivateArea), "IsPermitted");
        private static readonly HashSet<string> Chests = new HashSet<string>(StringComparer.Ordinal)
        { "piece_chest_wood", "piece_chest", "piece_chest_blackmetal", "piece_chest_barrel" };
        private static ZDOMan wardWorld;
        private static float wardRefresh;
        private static readonly List<ZDO> WardData = new List<ZDO>();

        internal static long Self { get { return ZNet.instance ? ZNet.GetUID() : 0; } }
        internal static long Server
        {
            get
            {
                if (!ZNet.instance) return 0;
                if (ZNet.instance.IsServer()) return Self;
                var peer = ZNet.instance.GetServerPeer();
                return peer == null ? 0 : peer.m_uid;
            }
        }
        internal static string RuntimeKey(ZDOID id) { return id.UserID.ToString(CultureInfo.InvariantCulture) + ":" + id.ID.ToString(CultureInfo.InvariantCulture); }
        internal static string Key(ZDOID id) { return StableReferences.Key(id); }
        internal static bool IsPersistentKey(string id) { return StableLinkRules.IsPersistent(id); }
        internal static ZDOID ParseRuntime(string id)
        {
            if (string.IsNullOrEmpty(id)) return ZDOID.None;
            var parts = id.Split(':');
            long user; uint number;
            if (parts.Length != 2 || !long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out user) ||
                !uint.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) return ZDOID.None;
            return new ZDOID(user, number);
        }
        internal static ZDOID Parse(string id) { var data = Data(id); return data == null ? ZDOID.None : data.m_uid; }
        internal static ZDO Data(string id) { return StableReferences.Resolve(id); }
        internal static GameObject Object(string id) { return ZNetScene.instance ? ZNetScene.instance.FindInstance(Parse(id)) : null; }
        internal static Container Chest(string id) { var obj = Object(id); return obj ? obj.GetComponent<Container>() : null; }
        internal static ZNetView View(Container chest) { return chest ? chest.GetComponent<ZNetView>() : null; }
        internal static string Key(Container chest) { var view = View(chest); return view && view.IsValid() ? Key(view.GetZDO().m_uid) : ""; }
        internal static bool IsNpc(ZDO zdo)
        {
            return zdo != null && ZNetScene.instance &&
                ZNetScene.instance.GetPrefab(zdo.GetPrefab()) == ZNetScene.instance.GetPrefab(Plugin.PrefabName);
        }
        internal static string Prefab(ZDO zdo)
        {
            var prefab = zdo != null && ZNetScene.instance ? ZNetScene.instance.GetPrefab(zdo.GetPrefab()) : null;
            return prefab ? prefab.name : "";
        }
        internal static QuartermasterConfig Config(ZDO zdo)
        {
            return HydrateConfig(StoredConfig(zdo), id => HasSavedChestRules(id) ? SavedChestRule(id) : null);
        }
        private static QuartermasterConfig HydrateConfig(QuartermasterConfig config, Func<string, ChestRule> canonical)
        {
            config.Chests = (config.Chests ?? new List<ChestRule>()).Where(rule => rule != null).Select(rule => {
                var saved = canonical(rule.Id);
                return ChestRulePersistence.Copy(saved ?? (config.SchemaVersion >= 2 ? null : rule), rule.Id);
            }).ToList();
            return config;
        }
        internal static QuartermasterConfig StoredConfig(ZDO zdo)
        {
            if (zdo == null) return new QuartermasterConfig();
            var json = zdo.GetString(ConfigKey, "");
            return string.IsNullOrEmpty(json) ? new QuartermasterConfig() : JsonConvert.DeserializeObject<QuartermasterConfig>(json) ?? new QuartermasterConfig();
        }
        internal static string SerializeConfig(QuartermasterConfig config)
        {
            if (config == null || config.SchemaVersion < 2) return JsonConvert.SerializeObject(config);
            // Keep the runtime/transport projection full, but persist only chest references on the settler.
            var stored = JObject.FromObject(config);
            stored["Chests"] = new JArray((config.Chests ?? new List<ChestRule>()).Where(rule => rule != null)
                .Select(rule => new JObject(new JProperty("Id", rule.Id ?? ""))));
            return stored.ToString(Formatting.None);
        }
        internal static T Copy<T>(T value) { return JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(value)); }
        internal static bool Eligible(Container chest, long playerId, out string reason)
        {
            reason = "";
            var view = View(chest);
            if (!view || !view.IsValid()) { reason = "Chest unavailable"; return false; }
            if (!EligibleData(view.GetZDO(), playerId, out reason)) return false;
            if (!Chests.Contains(Prefab(view.GetZDO()))) { reason = "Only shared placed vanilla chests are supported"; return false; }
            var piece = chest.GetComponent<Piece>();
            if (!piece || piece.GetCreator() == 0 || chest.m_privacy != Container.PrivacySetting.Public || chest.m_wagon)
            { reason = "Chest must be player-built and shared"; return false; }
            if (playerId == 0 || !(bool)ContainerAccess.Invoke(chest, new object[] { playerId }))
            { reason = "Chest access denied"; return false; }
            var areas = Wards.GetValue(null) as List<PrivateArea>;
            if (areas != null)
                foreach (var ward in areas)
                {
                    if (!ward || !(bool)WardEnabled.Invoke(ward, null) ||
                        !(bool)WardInside.Invoke(ward, new object[] { chest.transform.position, 0f })) continue;
                    var wardPiece = ward.GetComponent<Piece>();
                    if ((!wardPiece || wardPiece.GetCreator() != playerId) && !(bool)WardPermitted.Invoke(ward, new object[] { playerId }))
                    { reason = "Ward access denied"; return false; }
                }
            return true;
        }
        internal static bool EligibleData(ZDO data, long playerId, out string reason)
        {
            reason = "";
            var prefab = data != null && ZNetScene.instance ? ZNetScene.instance.GetPrefab(data.GetPrefab()) : null;
            var container = prefab ? prefab.GetComponent<Container>() : null;
            if (!container || !Chests.Contains(prefab.name) || !prefab.GetComponent<Piece>() ||
                container.m_privacy != Container.PrivacySetting.Public || container.m_wagon || data.GetLong(ZDOVars.s_creator, 0L) == 0L)
            { reason = "Chest must be a shared, player-built vanilla chest"; return false; }
            return WardAccess(data, playerId, out reason);
        }
        internal static bool WardAccess(ZDO data, long playerId, out string reason)
        {
            reason = "";
            if (data == null || playerId == 0) { reason = "Player identity unavailable"; return false; }
            if (wardWorld != ZDOMan.instance || Time.time >= wardRefresh)
            {
                wardWorld = ZDOMan.instance; wardRefresh = Time.time + 2f; WardData.Clear();
                var prefabs = HarmonyLib.AccessTools.Field(typeof(ZNetScene), "m_namedPrefabs").GetValue(ZNetScene.instance) as Dictionary<int, GameObject>;
                if (prefabs != null)
                    foreach (var wardPrefab in prefabs.Values.Where(p => p && p.GetComponent<PrivateArea>()).Distinct())
                    {
                        var index = 0;
                        while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(wardPrefab.name, WardData, ref index)) { }
                    }
            }
            foreach (var ward in WardData)
            {
                if (!ward.IsValid() || !ward.GetBool(ZDOVars.s_enabled, false)) continue;
                var wardPrefab = ZNetScene.instance.GetPrefab(ward.GetPrefab());
                var area = wardPrefab ? wardPrefab.GetComponent<PrivateArea>() : null;
                if (!area) continue;
                var delta = ward.GetPosition() - data.GetPosition(); delta.y = 0;
                if (delta.sqrMagnitude >= area.m_radius * area.m_radius || ward.GetLong(ZDOVars.s_creator, 0L) == playerId) continue;
                var permitted = false;
                for (var i = 0; i < ward.GetInt(ZDOVars.s_permitted, 0); i++)
                    if (ward.GetLong("pu_id" + i, 0L) == playerId) { permitted = true; break; }
                if (!permitted) { reason = "Ward access denied"; return false; }
            }
            return true;
        }
        internal static Vector3 Home(QuartermasterConfig config) { return new Vector3(config.HomeX, config.HomeY, config.HomeZ); }
        internal static string ItemPrefab(ItemDrop.ItemData item) { return item != null && item.m_dropPrefab ? item.m_dropPrefab.name : ""; }
        internal static ItemCategory Category(ItemDrop.ItemData item) { return CategoryCatalog.Classify(ItemPrefab(item), item.m_shared.m_itemType.ToString()); }
        internal static string Name(ItemDrop.ItemData item)
        { return Localization.instance == null ? item.m_shared.m_name : Localization.instance.Localize(item.m_shared.m_name); }
        internal static string Serialize(Inventory inventory)
        { var package = new ZPackage(); inventory.Save(package); return Convert.ToBase64String(package.GetArray()); }
        internal static Inventory Inventory(string data, int width, int height)
        {
            var inventory = new Inventory("Quartermaster", null, width, height);
            if (!string.IsNullOrEmpty(data)) {
                inventory.Load(new ZPackage(Convert.FromBase64String(data)));
                if (!InventorySnapshots.Equivalent(data, Serialize(inventory)))
                    throw new InvalidOperationException("Inventory could not be loaded without changing items or metadata. Resources retained in the saved snapshot.");
            }
            return inventory;
        }
        internal static void LoadSnapshot(Container chest, string data)
        {
            var loading = AccessTools.Field(typeof(Container), "m_loading");
            loading.SetValue(chest, true);
            try { chest.GetInventory().Load(new ZPackage(Convert.FromBase64String(data))); }
            finally { loading.SetValue(chest, false); }
            SaveContainer.Invoke(chest, null);
        }
        internal static bool SameStack(ItemDrop.ItemData a, ItemDrop.ItemData b)
        {
            // Match all item metadata, including custom mod data, before merging stacks.
            if (ItemPrefab(a) != ItemPrefab(b) || a.m_shared.m_name != b.m_shared.m_name || a.m_quality != b.m_quality || a.m_variant != b.m_variant ||
                a.m_durability != b.m_durability || a.m_crafterID != b.m_crafterID || a.m_crafterName != b.m_crafterName ||
                a.m_worldLevel != b.m_worldLevel || a.m_pickedUp != b.m_pickedUp || a.m_cheated != b.m_cheated) return false;
            return a.m_customData.Count == b.m_customData.Count && a.m_customData.All(pair => b.m_customData.ContainsKey(pair.Key) && b.m_customData[pair.Key] == pair.Value);
        }
        internal static int Capacity(Inventory inventory, ItemDrop.ItemData item)
        {
            var capacity = inventory.GetEmptySlots() * item.m_shared.m_maxStackSize;
            foreach (var existing in inventory.GetAllItems())
                if (SameStack(existing, item)) capacity += Math.Max(0, existing.m_shared.m_maxStackSize - existing.m_stack);
            return capacity;
        }
        internal static bool CompactStacks(Inventory inventory, bool preview)
        {
            var items = inventory.GetAllItems();
            var partials = items.Where(item => item.m_stack > 0 && item.m_stack < item.m_shared.m_maxStackSize)
                .OrderBy(item => item.m_gridPos.y).ThenBy(item => item.m_gridPos.x).ToArray();
            var changed = false;
            for (var targetIndex = 0; targetIndex < partials.Length - 1; targetIndex++) {
                var target = partials[targetIndex];
                if (target.m_stack == 0) continue;
                var room = target.m_shared.m_maxStackSize - target.m_stack;
                for (var sourceIndex = partials.Length - 1; sourceIndex > targetIndex && room > 0; sourceIndex--) {
                    var source = partials[sourceIndex];
                    if (source.m_stack == 0 || source.m_equipped != target.m_equipped || !SameStack(target, source)) continue;
                    if (preview) return true;
                    var moved = Math.Min(room, source.m_stack);
                    target.m_stack += moved;
                    source.m_stack -= moved;
                    room -= moved;
                    if (source.m_stack == 0) items.Remove(source);
                    changed = true;
                }
            }
            if (changed) NativeInventoryChanged.Method.Invoke(inventory, new object[] { false, false });
            return changed;
        }

        internal static int Put(Inventory inventory, ItemDrop.ItemData item, int count)
        {
            var remaining = count;
            foreach (var existing in inventory.GetAllItems())
            {
                if (!SameStack(existing, item)) continue;
                var add = Math.Min(remaining, existing.m_shared.m_maxStackSize - existing.m_stack);
                if (add <= 0) continue;
                existing.m_stack += add; remaining -= add;
                if (remaining == 0) break;
            }
            for (var y = 0; y < inventory.GetHeight() && remaining > 0; y++)
                for (var x = 0; x < inventory.GetWidth() && remaining > 0; x++)
                {
                    if (inventory.GetItemAt(x, y) != null) continue;
                    var copy = item.Clone(); copy.m_stack = Math.Min(remaining, copy.m_shared.m_maxStackSize);
                    // Native AddItem overloads may merge by name/quality without our full metadata checks.
                    // This detached planning inventory already has a verified empty cell and capacity.
                    copy.m_gridPos = new Vector2i(x, y);
                    inventory.GetAllItems().Add(copy);
                    remaining -= copy.m_stack;
                }
            if (remaining != count) NativeInventoryChanged.Method.Invoke(inventory, new object[] { false, false });
            return count - remaining;
        }
        private static class NativeInventoryChanged
        {
            internal static readonly MethodInfo Method = typeof(Inventory).GetMethod("Changed", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                null, new[] { typeof(bool), typeof(bool) }, null);
        }
        internal static bool Reachable(Quartermaster npc, Container chest)
        {
            Vector3 approach;
            return TryApproach(npc, chest, out approach);
        }
        internal static Vector3 MovementTarget(Quartermaster npc, Vector3 approach)
        {
            var from = npc.transform.position; var delta = approach - from; delta.y = 0;
            // Native MoveTo considers only horizontal distance when deciding it has arrived.
            // Use an intermediate corner to reach stairs when directly below/above the endpoint.
            if (delta.sqrMagnitude >= 0.75f * 0.75f || Mathf.Abs(from.y - approach.y) <= 0.5f || !Pathfinding.instance) return approach;
            var agent = (Pathfinding.AgentType)AccessTools.Field(typeof(BaseAI), "m_pathAgentType").GetValue(npc.GetComponent<MonsterAI>());
            var path = new List<Vector3>();
            if (Pathfinding.instance.GetPath(from, approach, path, agent, true, false, false))
                foreach (var corner in path) {
                    var offset = corner - from; offset.y = 0;
                    if (offset.sqrMagnitude > 0.75f * 0.75f) return corner;
                }
            return approach;
        }
        internal static bool TryApproach(Quartermaster npc, Container chest, out Vector3 approach)
        { return TryApproach(npc, chest.transform.position, ChestReachRules.InteractionRange, ChestReachRules.EndpointRange, out approach); }
        internal static bool InChestReach(Quartermaster npc, Container chest)
        { return npc && chest && ChestReachRules.InReach(Vector3.Distance(npc.transform.position, chest.transform.position)); }
        internal static bool TryApproach(Quartermaster npc, Vector3 target, out Vector3 approach)
        { return TryApproach(npc, target, 2.2f, 1.65f, out approach); }
        private static bool TryApproach(Quartermaster npc, Vector3 target, float reach, float endpointRange, out Vector3 approach)
        {
            approach = target;
            var rest = npc.GetComponent<IdleRest>();
            var from = rest ? rest.NavigationOrigin : npc.transform.position;
            if (Vector3.Distance(from, approach) <= reach) { approach = from; return true; }
            if (!Pathfinding.instance) return false;
            var ai = npc.GetComponent<MonsterAI>();
            var agent = (Pathfinding.AgentType)AccessTools.Field(typeof(BaseAI), "m_pathAgentType").GetValue(ai);
            var center = target;
            var points = new List<Vector3> { center };
            // Probe the near-side interaction boundary first, then the inner ring.
            // The chest centre may sit behind a railing or outside walkable mesh.
            if (endpointRange > 1.65f) {
                var toward = from - center; toward.y = 0;
                if (toward.sqrMagnitude > .001f) points.Add(center + toward.normalized * endpointRange);
                for (var i = 0; i < 8; i++) {
                    var angle = i * Mathf.PI / 4f;
                    points.Add(center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * endpointRange);
                }
            }
            for (var i = 0; i < 8; i++) {
                var angle = i * Mathf.PI / 4f;
                points.Add(center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * 1.5f);
            }
            var path = new List<Vector3>();
            foreach (var candidate in points.OrderBy(p => Vector3.Distance(from, p))) {
                if (!Pathfinding.instance.GetPath(from, candidate, path, agent, true, false, false) || path.Count == 0) continue;
                var end = path[path.Count - 1];
                // Full 3D distance rejects endpoints outside reach, including vertical offsets.
                // Keep 0.5m stopping margin for chests; seats retain their existing tolerance.
                var endDistance = Vector3.Distance(end, center);
                if (endpointRange > 1.65f ? !ChestReachRules.ValidEndpoint(endDistance) : endDistance > endpointRange) continue;
                approach = end; return true;
            }
            return false;
        }
    }
}


