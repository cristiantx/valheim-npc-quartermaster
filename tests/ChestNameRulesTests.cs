using System;
using System.Collections.Generic;
namespace ValheimNpcCompanions.Tests
{
    public static class ChestNameRulesTests
    {
        private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        public static void Run()
        {
            Check(!ChestNameRules.Ready(true, true, "Wood", "Old", "a", "a", 10, 10), "RPC acknowledgement alone cannot confirm old native name");
            Check(!ChestNameRules.Ready(false, true, "Wood", "Wood", "a", "a", 10, 10), "native data still requires expected owner acknowledgement");
            Check(!ChestNameRules.Ready(true, false, "Wood", "Wood", "a", "a", 10, 10), "ownership change cannot silently report success");
            Check(!ChestNameRules.Ready(true, true, "Wood", "Wood", "a", "old", 10, 10), "same name from a different operation is not confirmation");
            Check(!ChestNameRules.Ready(true, true, "Wood", "Wood", "a", "a", 10, 9), "outdated native packet remains pending");
            Check(ChestNameRules.Ready(true, true, "Wood", "Wood", "a", "a", 10, 12), "unrelated later chest metadata does not block confirmed rename");
            Check(ChestNameRules.Ready(true, true, "", "", "a", "a", 10, 10), "clearing a name can be confirmed");
            Check(ChestNameRules.Ready(true, true, "Wood", "Wood", "a", "a", uint.MaxValue, 1), "native revision wrap supported");
            Check(!ChestNameRules.Ready(true, true, "wood", "Wood", "a", "a", 10, 10), "case changes must actually reach the chest");
            Check(ChestNameRules.MayApply("Old", "Old", "a", "", "Wood", 0, 0), "unchanged baseline can be renamed");
            Check(ChestNameRules.MayApply("Old", "Wood", "a", "a", "Wood", 0, 1), "repeat delivery is idempotent");
            Check(!ChestNameRules.MayApply("Old", "Food", "a", "b", "Wood", 0, 1), "stale request cannot overwrite concurrent rename");
            Check(!ChestNameRules.MayApply("Old", "Old", "a", "b", "Wood", 0, 2), "old request rejected even after another player renames back to the original name");
            Check(ChestNameRules.SaveValue("Old", true, "New") == "New", "Field reverting during focus changes cannot overwrite the staged rename");
            Check(ChestNameRules.SaveValue("", true, "Wood") == "Wood", "Initially unnamed chest retains a staged name when the field clears");
            Check(ChestNameRules.SaveValue("Wood", true, "") == "", "Intentional name clearing is preserved");
            Check(ChestNameRules.SaveValue("Food", false, null) == "Food", "Visible value is captured when no edit event was observed");
            var draftNames = new Dictionary<string, string> { { "one", "  New  " }, { "two", "" }, { "three", "Same" } };
            var pending = ChestNameRules.SnapshotRenames(draftNames, id => id == "three" ? "Same" : "Old");
            Check(pending.Count == 2, "Save skips unchanged names but includes explicit clearing");
            draftNames["one"] = "Old"; draftNames.Clear();
            Check(pending[0].Key == "one" && pending[0].Value == "New" && pending[1].Value == "", "Rule-save callbacks or field resets cannot alter frozen rename requests");
            var before = new QuartermasterConfig { SchemaVersion = 2, Enabled = true, HasHome = true };
            before.Chests.Add(new ChestRule { Id = "a", Label = "Old", Categories = new List<ItemCategory> { ItemCategory.Wood } });
            var after = new QuartermasterConfig { SchemaVersion = 2, Enabled = true, HasHome = true };
            after.Chests.Add(new ChestRule { Id = "a", Label = "New", Categories = new List<ItemCategory> { ItemCategory.Wood } });
            Check(!ChestNameRules.ConfigurationChanged(before, after), "Renaming a schema2 chest must not enter the settler/rule save pipeline");
            after.Chests[0].Items.Add("FineWood");
            Check(ChestNameRules.ConfigurationChanged(before, after), "Combined name and specific-item edits still save the actual rules");
            after.Chests[0].Items.Clear(); after.Enabled = false;
            Check(ChestNameRules.ConfigurationChanged(before, after), "Intentional pause still saves alongside names");
            after.Enabled = true; after.Chests[0].Id = "b";
            Check(ChestNameRules.ConfigurationChanged(before, after), "Reassignment is not skipped as a name-only change");
            Check(ChestNameRules.Display("New", true, "Old", "Chest") == "New", "Global chest name beats the migrated legacy label");
            Check(ChestNameRules.Display("", true, "Old", "Chest") == "Chest", "Explicitly clearing a name must not resurrect its old rule label");
            Check(ChestNameRules.Display("", false, "Old", "Chest") == "Old", "Unmigrated historical labels remain visible until renamed");
            Check(ChestNameRules.Capture("Wood", "Food", false), "Save captures typed text without an event");
            Check(ChestNameRules.Capture("Wood", "Wood", true), "previously staged name is retained");
            Check(!ChestNameRules.Capture("Chest", "Chest", false), "unchanged display fallback is not an unsolicited rename");
            Check(ChestNameRules.Capture("Wood", "", false), "cleared input is a real rename");
        }
    }
}



