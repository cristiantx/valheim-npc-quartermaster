using System;
namespace ValheimNpcCompanions
{
    public sealed class SettlerMapEntry
    {
        public string Id, Name;
        public float X, Y, Z;
    }
    public static class SettlerMapRules
    {
        public static bool Valid(SettlerMapEntry entry)
        { return entry != null && !string.IsNullOrWhiteSpace(entry.Id) && entry.Id.Length <= 80 && Finite(entry.X) && Finite(entry.Y) && Finite(entry.Z); }
        public static string Label(string name)
        {
            var clean = (name ?? "").Replace("<", "").Replace(">", "").Replace('\n', ' ').Replace('\r', ' ').Trim();
            if (clean.Length > 32) clean = clean.Substring(0, 32);
            return "Settler · " + (clean.Length == 0 ? "Unnamed" : clean);
        }
        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
    }
}
