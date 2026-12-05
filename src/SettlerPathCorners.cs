using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace ValheimNpcCompanions
{
    [HarmonyPatch(typeof(BaseAI), "MoveTo")]
    internal static class SettlerPathCorners
    {
        private static readonly FieldInfo PathField = AccessTools.Field(typeof(BaseAI), "m_path");

        // Change only the path-corner dequeue threshold. Final arrival distance,
        // movement, collision, path queries and all other creatures stay native.
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var matches = new List<int>();
            for (int i = 1; i + 1 < code.Count; i++) {
                var method = code[i - 1].operand as MethodInfo;
                if (code[i].opcode == OpCodes.Ldloc_0 && method != null && method.DeclaringType == typeof(Utils) && method.Name == "DistanceXZ" &&
                    code[i + 1].opcode.FlowControl == FlowControl.Cond_Branch) matches.Add(i);
            }
            if (matches.Count != 1) {
                Plugin.Log.LogWarning("Settler corner fix: native MoveTo layout changed; leaving original method intact.");
                return code;
            }
            code.InsertRange(matches[0] + 1, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(SettlerPathCorners), "Tolerance")) });
            Plugin.Log.LogInfo("Settler path corners: tight tracking with bounded recovery for stalled work routes.");
            return code;
        }
        private static float Tolerance(float original, BaseAI ai)
        {
            var worker = ai ? ai.GetComponent<Quartermaster>() : null;
            if (!worker) return original;
            var tight = SettlerPathRules.CornerTolerance(true, original);
            if (!worker.WorkRouteStalled) return tight;

            var path = PathField?.GetValue(ai) as List<UnityEngine.Vector3>;
            if (path == null || path.Count < 2) return tight;

            var position = ai.transform.position;
            var corner = path[0];
            return SettlerPathRules.StalledCornerTolerance(original, path.Count,
                Utils.DistanceXZ(position, corner), corner.y - position.y);
        }
        internal static void LogStall(Quartermaster worker, BaseAI ai, UnityEngine.Vector3 target)
        {
            var path = PathField?.GetValue(ai) as List<UnityEngine.Vector3>;
            var capsule = ai.GetComponent<UnityEngine.CapsuleCollider>();
            Plugin.Log.LogInfo("Settler path stalled: " + worker.DisplayName + "; position=" + ai.transform.position.ToString("F2") +
                "; target=" + target.ToString("F2") + "; nextCorner=" + (path != null && path.Count > 0 ? path[0].ToString("F2") : "none") +
                "; corners=" + (path == null ? 0 : path.Count) + "; colliderRadius=" + (capsule ? capsule.radius : 0) + "; smooth=" + ai.m_smoothMovement);
        }
    }
}
