using System;
using System.Collections.Generic;

namespace ValheimNpcCompanions.Tests
{
    public static class AppearancePresetsTests
    {
        public static void Run()
        {
            EveryPresetIsReachable();
            ValidSavedSelectionIsStable();
            LegacySelectionPreservesPrototype();
            NewSelectionUsesRandomIndex();
            PresetsAreReadableUniqueAndInRange();
            PresetsHaveThreeFemaleAndThreeMaleModels();
            InvalidRandomIndexThrowsOnlyWhenNeeded();
            InvalidPresetIndexThrows();
        }

        private static void EveryPresetIsReachable()
        {
            Equal(6, AppearancePresets.Count, "preset count");
            for (var i = 0; i < AppearancePresets.Count; i++)
                True(AppearancePresets.Get(i) != null, "preset " + i + " is reachable");
        }

        private static void ValidSavedSelectionIsStable()
        {
            for (var i = 0; i < AppearancePresets.Count; i++)
                Equal(i, AppearancePresets.Choose(i, false, -100), "valid saved choice takes precedence " + i);
            Equal(5, AppearancePresets.Choose(5, true, 99), "valid saved choice wins over legacy flag and random index");
        }

        private static void LegacySelectionPreservesPrototype()
        {
            Equal(0, AppearancePresets.Choose(-1, true, 5), "legacy companion gets original preset");
            Equal(0, AppearancePresets.Choose(99, true, -1), "legacy fallback ignores missing index and random input");
            var original = AppearancePresets.Get(0);
            Equal("Hair2", original.Hair, "legacy preset preserves prototype hairstyle");
            Equal(.90f, original.SkinR, "legacy preset preserves prototype skin red");
            Equal(.78f, original.SkinG, "legacy preset preserves prototype skin green");
            Equal(.68f, original.SkinB, "legacy preset preserves prototype skin blue");
            Equal(.32f, original.HairR, "legacy preset preserves prototype hair red");
            Equal(.19f, original.HairG, "legacy preset preserves prototype hair green");
            Equal(.10f, original.HairB, "legacy preset preserves prototype hair blue");
        }

        private static void NewSelectionUsesRandomIndex()
        {
            for (var i = 0; i < AppearancePresets.Count; i++)
                Equal(i, AppearancePresets.Choose(-1, false, i), "new spawn can select random preset " + i);
            Equal(3, AppearancePresets.Choose(-1, false, 3), "new spawn uses supplied random index");
        }

        private static void PresetsAreReadableUniqueAndInRange()
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            var hairs = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < AppearancePresets.Count; i++)
            {
                var preset = AppearancePresets.Get(i);
                True(!string.IsNullOrEmpty(preset.Name), "preset name is readable");
                True(!string.IsNullOrEmpty(preset.Hair), "preset hair identifier is readable");
                True(names.Add(preset.Name), "preset names are unique");
                True(hairs.Add(preset.Hair), "preset hairstyles are unique");
                InRange(preset.SkinR, "skin red " + preset.Name);
                InRange(preset.SkinG, "skin green " + preset.Name);
                InRange(preset.SkinB, "skin blue " + preset.Name);
                InRange(preset.HairR, "hair red " + preset.Name);
                InRange(preset.HairG, "hair green " + preset.Name);
                InRange(preset.HairB, "hair blue " + preset.Name);
            }
        }

        private static void PresetsHaveThreeFemaleAndThreeMaleModels()
        {
            var femaleCount = 0;
            var maleCount = 0;
            var maleBeards = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < AppearancePresets.Count; i++)
            {
                var preset = AppearancePresets.Get(i);
                if (preset.Model == 1)
                {
                    femaleCount++;
                    Equal("", preset.Beard, "female preset has no beard");
                }
                else if (preset.Model == 0)
                {
                    maleCount++;
                    True(!string.IsNullOrEmpty(preset.Beard), "male preset has a beard");
                    True(maleBeards.Add(preset.Beard), "male beard identifiers are varied");
                }
                else
                {
                    throw new InvalidOperationException("unexpected model value " + preset.Model + ".");
                }
            }
            Equal(3, femaleCount, "female preset count");
            Equal(3, maleCount, "male preset count");
        }

        private static void InvalidRandomIndexThrowsOnlyWhenNeeded()
        {
            Throws(delegate { AppearancePresets.Choose(-1, false, -1); }, "negative random index is rejected when used");
            Throws(delegate { AppearancePresets.Choose(-1, false, AppearancePresets.Count); }, "too-large random index is rejected when used");
            Equal(2, AppearancePresets.Choose(2, false, AppearancePresets.Count), "valid saved index ignores invalid random index");
            Equal(0, AppearancePresets.Choose(-1, true, AppearancePresets.Count), "legacy fallback ignores invalid random index");
        }

        private static void InvalidPresetIndexThrows()
        {
            Throws(delegate { AppearancePresets.Get(-1); }, "negative preset index is rejected");
            Throws(delegate { AppearancePresets.Get(AppearancePresets.Count); }, "too-large preset index is rejected");
        }

        private static void InRange(float value, string message)
        {
            True(value >= 0f && value <= 1f, message + " must be in [0, 1]");
        }

        private static void Throws(Action action, string message)
        {
            try { action(); }
            catch (ArgumentOutOfRangeException) { return; }
            throw new InvalidOperationException(message);
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException(message + ": expected " + expected + ", got " + actual + ".");
        }

        private static void True(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
