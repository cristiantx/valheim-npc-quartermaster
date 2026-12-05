using System;
namespace ValheimNpcCompanions
{
    public static class SettlerFunRules
    {
        public const int PhraseLimit = 120;
        public static bool ValidPhrase(string phrase)
        { return phrase != null && phrase.Trim().Length > 0 && phrase.Length <= PhraseLimit && phrase.IndexOfAny(new[] { '<', '>', '\r', '\n' }) < 0 && !Array.Exists(phrase.ToCharArray(), char.IsControl); }
        public static bool ValidAction(string action)
        { return action == "follow" || action == "say" || action == "dance" || action == "cheer" || action == "stop"; }
        public static double Duration(string action)
        { return action == "follow" ? 60 : action == "dance" ? 8 : action == "cheer" ? 4 : 0; }
        public static bool MayRestore(int currentRevision, int pausedRevision)
        { return currentRevision == pausedRevision; }
        public static bool ReturnHome(bool hasHome, float distance)
        { return hasHome && distance > 5f; }
        public static bool CanOrder(bool host, bool nearby, bool busy, bool guarding)
        { return host && nearby && !busy && !guarding; }
        public static bool DanceDue(bool canRest, bool resting, bool pending, bool dancing, double now, double next)
        { return canRest && resting && !pending && !dancing && !double.IsNaN(now) && now >= next; }
    }
}
