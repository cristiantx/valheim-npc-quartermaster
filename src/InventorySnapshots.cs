using System;
using System.Collections.Generic;
using UnityEngine;

namespace ValheimNpcCompanions
{
    internal static class InventorySnapshots
    {
        private sealed class Entry { internal int Prefab; internal ItemDrop.ItemData Item; }
        private static List<Entry> Read(string data)
        {
            var bytes = Convert.FromBase64String(data);
            var package = new ZPackage(bytes); var version = package.ReadInt();
            if (version != 109 && version != 110) return null;
            var count = package.ReadUShort(); if (count > 1024) return null;
            var result = new List<Entry>();
            for (int i = 0; i < count; i++) {
                var loaded = ItemDrop.ItemData.Load(package, (Version.Item)version);
                result.Add(new Entry { Prefab = loaded.Item1, Item = loaded.Item2 });
            }
            return package.GetPos() == bytes.Length ? result : null;
        }
        internal static bool IsReadable(string snapshot)
        {
            if (TransferRecovery.IsEmptySnapshot(snapshot)) return true;
            try { return Read(snapshot) != null; }
            catch (Exception) { return false; }
        }
        internal static bool Equivalent(string left, string right)
        {
            if (TransferRecovery.Equivalent(left, right)) return true;
            if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right)) return false;
            try {
                var a = Read(left); var b = Read(right);
                if (a == null || b == null || a.Count != b.Count) return false;
                // Keep order and slot positions strict. Only supported native version encoding may differ.
                for (int i = 0; i < a.Count; i++) {
                    var x = a[i].Item; var y = b[i].Item;
                    if (a[i].Prefab != b[i].Prefab || x.m_stack != y.m_stack || x.m_gridPos != y.m_gridPos ||
                        x.m_quality != y.m_quality || x.m_durability != y.m_durability || x.m_variant != y.m_variant ||
                        x.m_crafterID != y.m_crafterID || x.m_crafterName != y.m_crafterName || x.m_worldLevel != y.m_worldLevel ||
                        x.m_equipped != y.m_equipped || x.m_pickedUp != y.m_pickedUp || x.m_cheated != y.m_cheated ||
                        x.m_customData.Count != y.m_customData.Count) return false;
                    foreach (var pair in x.m_customData) { string value; if (!y.m_customData.TryGetValue(pair.Key, out value) || value != pair.Value) return false; }
                }
                return true;
            } catch (Exception) { return false; }
        }
        internal static RecoveryDecision Decide(string chest, string cargo, TransferJournal j)
        {
            if (Equivalent(chest, j.AfterChest) && Equivalent(cargo, j.AfterCargo)) return RecoveryDecision.AlreadyApplied;
            if ((Equivalent(chest, j.BeforeChest) || Equivalent(chest, j.AfterChest)) &&
                (Equivalent(cargo, j.BeforeCargo) || Equivalent(cargo, j.AfterCargo))) return RecoveryDecision.ApplyAfter;
            return RecoveryDecision.Conflict;
        }
        internal static bool SameCargoIdentity(string pickedUp, string remaining)
        {
            try {
                var a = Read(pickedUp); var b = Read(remaining);
                if (a == null || b == null || a.Count != 1 || b.Count != 1) return false;
                var x = a[0].Item; var y = b[0].Item;
                if (a[0].Prefab != b[0].Prefab || y.m_stack <= 0 || y.m_stack > x.m_stack ||
                    x.m_quality != y.m_quality || x.m_durability != y.m_durability || x.m_variant != y.m_variant ||
                    x.m_crafterID != y.m_crafterID || x.m_crafterName != y.m_crafterName || x.m_worldLevel != y.m_worldLevel ||
                    x.m_equipped != y.m_equipped || x.m_pickedUp != y.m_pickedUp || x.m_cheated != y.m_cheated ||
                    x.m_customData.Count != y.m_customData.Count) return false;
                foreach (var pair in x.m_customData) { string value; if (!y.m_customData.TryGetValue(pair.Key, out value) || value != pair.Value) return false; }
                return true; // Only stack reduction and cargo slot relocation are permitted.
            } catch (Exception) { return false; }
        }
    }
}
