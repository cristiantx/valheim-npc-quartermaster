using System;

namespace ValheimNpcCompanions
{
    public sealed class AppearancePreset
    {
        public readonly string Name;
        public readonly string Hair;
        public readonly int Model;
        public readonly string Beard;
        public readonly float SkinR, SkinG, SkinB;
        public readonly float HairR, HairG, HairB;

        public AppearancePreset(string name, string hair, int model, string beard, float skinR, float skinG, float skinB,
            float hairR, float hairG, float hairB)
        {
            Name = name;
            Hair = hair;
            Model = model;
            Beard = beard;
            SkinR = skinR;
            SkinG = skinG;
            SkinB = skinB;
            HairR = hairR;
            HairG = hairG;
            HairB = hairB;
        }
    }

    public static class AppearancePresets
    {
        public const int Count = 6;

        private static readonly AppearancePreset[] Presets =
        {
            // Preserve the prototype's existing Hair2 appearance for existing companions.
            new AppearancePreset("Astrid", "Hair2", 1, "", .90f, .78f, .68f, .32f, .19f, .10f),
            new AppearancePreset("Ingrid", "Hair1", 1, "", .94f, .82f, .72f, .78f, .64f, .38f),
            new AppearancePreset("Runa", "Hair3", 1, "", .88f, .66f, .52f, .60f, .25f, .12f),
            new AppearancePreset("Bjorn", "Hair4", 0, "Beard1", .72f, .52f, .40f, .09f, .07f, .06f),
            new AppearancePreset("Leif", "Hair5", 0, "Beard2", .96f, .84f, .73f, .58f, .55f, .48f),
            new AppearancePreset("Sten", "Hair6", 0, "Beard3", .82f, .65f, .52f, .45f, .28f, .16f)
        };

        public static AppearancePreset Get(int index)
        {
            if (index < 0 || index >= Presets.Length) throw new ArgumentOutOfRangeException("index");
            return Presets[index];
        }

        public static int Choose(int savedIndex, bool legacyInitialized, int randomIndex)
        {
            if (savedIndex >= 0 && savedIndex < Count) return savedIndex;
            if (legacyInitialized) return 0;
            if (randomIndex < 0 || randomIndex >= Count) throw new ArgumentOutOfRangeException("randomIndex");
            return randomIndex;
        }
    }
}
