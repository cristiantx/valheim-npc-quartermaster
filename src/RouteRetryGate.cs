using System;
using System.Collections.Generic;

namespace ValheimNpcCompanions
{
    // Transient, per simulation owner. A failed query can merely request an async
    // navmesh build; never cache its result as proof that movement is impossible.
    public sealed class RouteRetryGate
    {
        private sealed class Failure { internal double First, Last; internal int Count; }
        private readonly Dictionary<string, Failure> failures = new Dictionary<string, Failure>(StringComparer.Ordinal);
        public bool Failed(string key, double now)
        {
            if (string.IsNullOrEmpty(key) || double.IsNaN(now) || double.IsInfinity(now)) return false;
            Failure failure;
            if (!failures.TryGetValue(key, out failure) || now < failure.Last || now - failure.Last > 15) {
                failure = new Failure { First = now, Last = now, Count = 1 };
                failures[key] = failure;
            } else if (now > failure.Last) { failure.Last = now; failure.Count++; }
            return Confirmed(key, now);
        }
        public bool Confirmed(string key, double now)
        {
            Failure failure;
            return key != null && !double.IsNaN(now) && !double.IsInfinity(now) && failures.TryGetValue(key, out failure) &&
                now >= failure.Last && now - failure.Last <= 15 && now - failure.First >= 10 && failure.Count >= 3;
        }
        public void Resolved(string key) { if (key != null) failures.Remove(key); }
        public void Clear() { failures.Clear(); }
        public void Prune(double now)
        {
            var expired = new List<string>();
            foreach (var pair in failures) if (now < pair.Value.Last || now - pair.Value.Last > 15) expired.Add(pair.Key);
            foreach (var key in expired) failures.Remove(key);
        }
    }
}
