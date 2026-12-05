using System;
using System.Reflection;
using System.Reflection.Emit;
public class PathTestObject { public static implicit operator bool(PathTestObject value) { return value != null; } }
public class BaseAI : PathTestObject
{
    public bool Settler;
    public ValheimNpcCompanions.Quartermaster Worker = new ValheimNpcCompanions.Quartermaster();
    public bool m_smoothMovement;
    public System.Collections.Generic.List<UnityEngine.Vector3> m_path = new System.Collections.Generic.List<UnityEngine.Vector3>();
    public UnityEngine.Transform transform = new UnityEngine.Transform();
    public T GetComponent<T>() where T : class
    { return Settler && typeof(T) == typeof(ValheimNpcCompanions.Quartermaster) ? Worker as T : null; }
}
namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public string ToString(string format) { return "point"; }
    }
    public class Transform { public Vector3 position; }
    public class CapsuleCollider : PathTestObject { public float radius; }
}
public static class Utils
{
    public static float DistanceXZ(UnityEngine.Vector3 a, UnityEngine.Vector3 b)
    {
        var dx = a.x - b.x;
        var dz = a.z - b.z;
        return (float)Math.Sqrt(dx * dx + dz * dz);
    }
}
namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class)] public sealed class HarmonyPatch : Attribute { public HarmonyPatch(Type type, string method) { } }
    public sealed class CodeInstruction
    {
        public OpCode opcode; public object operand;
        public CodeInstruction(OpCode code, object value = null) { opcode = code; operand = value; }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name, BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); }
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); }
    }
}
namespace ValheimNpcCompanions
{
    public sealed class Quartermaster : PathTestObject { public string DisplayName = "Test"; public bool WorkRouteStalled; }
    public sealed class TestPathLog { public int Warnings; public void LogWarning(string value) { Warnings++; } public void LogInfo(string value) { } }
    public static class Plugin { public static readonly TestPathLog Log = new TestPathLog(); }
}
