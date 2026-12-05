using System;
namespace ValheimNpcCompanions.Tests
{
    public static class ScanMemoTests
    {
        private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        public static void Run()
        {
            var calls = 0; var scan = new ScanMemo<string, int?>();
            for (var stack = 0; stack < 100; stack++) Check(scan.Get("destination", () => { calls++; return 7; }) == 7, "route result preserved");
            Check(calls == 1, "one route calculation per chest per scan, even for 100 stacks");
            for (var stack = 0; stack < 100; stack++) Check(scan.Get("blocked", () => { calls++; return null; }) == null, "failed routes memoized too");
            Check(calls == 2, "blocked chest route calculated once");
            var nextScan = new ScanMemo<string, int?>();
            Check(nextScan.Get("blocked", () => { calls++; return 9; }) == 9 && calls == 3, "next scan rechecks route after obstruction changes");
            var otherNpc = new ScanMemo<string, int?>();
            Check(otherNpc.Get("destination", () => { calls++; return 4; }) == 4 && calls == 4, "NPCs never share position-dependent routes");
            var throwing = new ScanMemo<string, int>(); var thrown = false;
            try { throwing.Get("route", () => { throw new Exception(); }); } catch { thrown = true; }
            Check(thrown && throwing.Get("route", () => 5) == 5, "failed computation is not installed as a cached result");
        }
    }
}
