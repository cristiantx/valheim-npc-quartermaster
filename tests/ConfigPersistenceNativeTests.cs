using System;
using System.Collections.Generic;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ValheimNpcCompanions;

// Loaded by Run-InventoryTests with the installed game's Newtonsoft.Json and the built mod.
public static class ConfigPersistenceNativeTests
{
    public static void Run()
    {
        var type = typeof(QuartermasterConfig).Assembly.GetType("ValheimNpcCompanions.WorldAccess", true);
        var flags = BindingFlags.NonPublic | BindingFlags.Static;
        var serialize = type.GetMethod("SerializeConfig", flags);
        var hydrate = type.GetMethod("HydrateConfig", flags);
        if (serialize == null || hydrate == null) throw new Exception("Config persistence helpers are missing.");
        var config = new QuartermasterConfig {
            SchemaVersion = 2, Revision = 41, HasHome = true, Enabled = true,
            Role = SettlerRole.Farmer, SeedChest = "qm:seed-supply",
            HomeX = 12, HomeY = 3, HomeZ = -8, WorkRadius = 150, AccessPlayerId = 812345678901L,
            Chests = new List<ChestRule> { new ChestRule {
                Id = "qm:destination", Label = "Settler payload must not persist",
                Categories = new List<ItemCategory> { ItemCategory.Wood }, Items = new List<string> { "FineWood" }
            }, new ChestRule { Id = "qm:source" } }
        };
        string json = (string)serialize.Invoke(null, new object[] { config });
        var stored = JObject.Parse(json);
        var chests = (JArray)stored["Chests"];
        Check(chests.Count == 2, "Schema2 keeps every assignment reference.");
        foreach (JObject chest in chests) {
            Check(chest.Count == 1 && chest["Id"] != null, "Schema2 chest payload contains only Id.");
            Check(chest["Items"] == null && chest["Categories"] == null && chest["Label"] == null,
                "Schema2 must not duplicate rule data on settlers, even for empty source rules.");
        }
        var refs = JsonConvert.DeserializeObject<QuartermasterConfig>(json);
        Check(refs.Chests[0].Id == "qm:destination" && refs.Chests[1].Id == "qm:source", "Assignment IDs roundtrip unchanged.");
        Check(refs.Revision == 41 && refs.Enabled && refs.HasHome && refs.WorkRadius == 150 && refs.HomeZ == -8 &&
            refs.AccessPlayerId == 812345678901L, "Schema2 retains global settings and identity.");
        Check(refs.Role == SettlerRole.Farmer && refs.SeedChest == "qm:seed-supply", "Farmer and its seed supply survive native configuration storage.");
        Check(config.Chests[0].Items[0] == "FineWood" && config.Chests[0].Label != "", "Storage serialization never mutates the full runtime projection.");
        Check(JObject.Parse(JsonConvert.SerializeObject(config))["Chests"][0]["Items"] != null,
            "Normal transport JSON remains a full rules payload.");

        var canonical = new ChestRule { Id = "qm:destination", Label = "Chest food",
            Categories = new List<ItemCategory> { ItemCategory.Food }, Items = new List<string> { "Bread" } };
        Func<string, ChestRule> lookup = id => id == canonical.Id ? canonical : null;
        var projected = (QuartermasterConfig)hydrate.Invoke(null, new object[] { refs, lookup });
        Check(projected.Chests[0].Label == "Chest food" && projected.Chests[0].Items[0] == "Bread", "Schema2 reads rules from the canonical chest.");
        Check(projected.Chests[1].Id == "qm:source" && projected.Chests[1].Items.Count == 0 && projected.Chests[1].Categories.Count == 0,
            "Missing canonical schema2 chest stays an empty reference.");
        projected.Chests[0].Items.Add("Raspberry"); projected.Chests[0].Categories.Clear(); projected.Chests[0].Label = "Edited draft";
        Check(canonical.Items.Count == 1 && canonical.Categories.Count == 1 && canonical.Label == "Chest food",
            "Editing a hydrated draft never aliases canonical chest lists or labels.");

        for (var i = config.Chests.Count; i < 64; i++)
            config.Chests.Add(new ChestRule { Id = "qm:chest-" + i });
        var fullRoster = JsonConvert.DeserializeObject<QuartermasterConfig>((string)serialize.Invoke(null, new object[] { config }));
        Check(fullRoster.Chests.Count == 64 && fullRoster.Chests[63].Id == "qm:chest-63" && fullRoster.SeedChest == config.SeedChest,
            "All 64 assignment references and the separate seed chest survive storage.");
        fullRoster.Chests.Add(new ChestRule { Id = "qm:chest-64" });
        var validator = typeof(QuartermasterConfig).Assembly.GetType("ValheimNpcCompanions.QuartermasterNetwork", true)
            .GetMethod("ValidateConfig", flags);
        var error = (string)validator.Invoke(null, new object[] { fullRoster, config, 0L, null, "qm:settler", null });
        Check(error == "A settler can have up to 64 assigned chests.", "The host rejects the 65th assignment with the new limit.");

        var staleV2 = JsonConvert.DeserializeObject<QuartermasterConfig>("{\"SchemaVersion\":2,\"Chests\":[{\"Id\":\"missing\",\"Label\":\"stale\",\"Categories\":[0],\"Items\":[\"Wood\"]}]}");
        Func<string, ChestRule> missing = id => null;
        var empty = (QuartermasterConfig)hydrate.Invoke(null, new object[] { staleV2, missing });
        Check(empty.Chests[0].Items.Count == 0 && empty.Chests[0].Categories.Count == 0 && empty.Chests[0].Label == "",
            "Schema2 never resurrects stale settler rule payload when the chest is unavailable.");

        var legacy = JsonConvert.DeserializeObject<QuartermasterConfig>("{\"SchemaVersion\":1,\"Revision\":9,\"Chests\":[{\"Id\":\"qm:destination\",\"Label\":\"Legacy wood\",\"Categories\":[0],\"Items\":[\"Wood\"]}]}");
        Check(legacy.Role == SettlerRole.Sorter && legacy.SeedChest == "", "Existing settlers default to Sorter with no seed link.");
        string legacyJson = (string)serialize.Invoke(null, new object[] { legacy });
        Check((string)JObject.Parse(legacyJson)["Chests"][0]["Items"][0] == "Wood", "Schema1 persists legacy payload until migration is proven.");
        var fallback = (QuartermasterConfig)hydrate.Invoke(null, new object[] { JsonConvert.DeserializeObject<QuartermasterConfig>(legacyJson), missing });
        Check(fallback.SchemaVersion == 1 && fallback.Chests[0].Items[0] == "Wood" && fallback.Chests[0].Label == "Legacy wood",
            "Schema1 retains legacy rules when no canonical chest record exists.");
        var migrated = (QuartermasterConfig)hydrate.Invoke(null, new object[] { JsonConvert.DeserializeObject<QuartermasterConfig>(legacyJson), lookup });
        Check(migrated.SchemaVersion == 1 && migrated.Chests[0].Items[0] == "Bread", "Existing chest data is authoritative before schema migration too.");
    }
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
}

