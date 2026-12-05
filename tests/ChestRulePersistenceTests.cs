using System;
namespace ValheimNpcCompanions.Tests
{
    public static class ChestRulePersistenceTests
    {
        private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
        public static void Run()
        {
            var chest = new ChestRule { Id = "chest", Label = "Wood" };
            chest.Categories.Add(ItemCategory.Wood); chest.Categories.Add(ItemCategory.Stone); chest.Items.Add("FineWood");
            var firstWorker = ChestRulePersistence.Copy(chest, "chest");
            firstWorker = null; // Removing the settler does not remove the chest-owned definition.
            var replacement = ChestRulePersistence.Copy(chest, "chest");
            Check(replacement.Categories.Count == 2 && replacement.Items[0] == "FineWood", "replacement inherits chest rules after settler death");
            replacement.Items.Clear(); replacement.Categories.Clear();
            Check(chest.Items.Count == 1 && chest.Categories.Count == 2, "editing draft does not mutate persisted chest rules");
            Check(ChestRulePersistence.Copy(chest, "relinked").Id == "relinked", "resolved chest identity overrides legacy reference");
            Check(!ChestRulePersistence.MayApply(4,5,"old","new"), "delayed older owner RPC cannot overwrite newer chest rules");
            Check(!ChestRulePersistence.MayApply(5,5,"other","current"), "same sequence from another operation is rejected");
            Check(ChestRulePersistence.MayApply(5,5,"current","current"), "same operation retry is idempotent");
            Check(ChestRulePersistence.MayApply(6,5,"next","current"), "newer validated owner write is accepted");
            var before = new QuartermasterConfig(); before.Chests.Add(ChestRulePersistence.Copy(chest, "legacy"));
            var after = new QuartermasterConfig(); after.Chests.Add(ChestRulePersistence.Copy(chest, "actual"));
            var staged = ChestRulePersistence.RulesToPersist(before, after, id => id == "actual");
            Check(staged != null && staged.Count == 1 && staged[0].Id == "actual", "legacy relink moves rule definition onto resolved chest before stripping old reference");
            after.Chests.Clear();
            Check(ChestRulePersistence.RulesToPersist(before, after, id => false) == null, "unresolved legacy rules cannot be silently erased");
            Check(ChestRulePersistence.RulesToPersist(before, after, id => true).Count == 1, "unassigning a real chest retains its canonical definition");
            var missingClientPacket = new ChestRule { Id = "chest" };
            var safe = ChestRulePersistence.ResolveEdit(chest, missingClientPacket, false);
            Check(safe.Categories.Count == 2 && safe.Items.Count == 1, "untouched empty guest projection cannot overwrite host chest definition");
            Check(ChestRulePersistence.ResolveEdit(chest, missingClientPacket, true).Items.Count == 0, "explicit validated clearing remains possible");
            Check(!ChestRulePersistence.SameDefinition(chest, missingClientPacket), "stale empty baseline rejects explicit destructive write");
        }
    }
}
