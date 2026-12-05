// Standalone behavioral harness; never compiled into the mod.
using System;
using System.Collections.Generic;
using System.Reflection;

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class HarmonyPatch : Attribute
    {
        public HarmonyPatch(Type type, string method) { }
        public HarmonyPatch(Type type, string method, Type[] arguments) { }
    }
}
namespace UnityEngine
{
    public class Object
    {
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null); }
    }
    public class GameObject : Object
    {
        private readonly Dictionary<Type, Component> components = new Dictionary<Type, Component>();
        public T AddComponent<T>() where T : Component
        {
            var value = (T)Activator.CreateInstance(typeof(T), true); value.gameObject = this;
            components[typeof(T)] = value; return value;
        }
        public T GetComponent<T>() where T : Component
        { Component value; return components.TryGetValue(typeof(T), out value) ? (T)value : null; }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public T GetComponent<T>() where T : Component { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>(bool inactive) where T : Component { return GetComponent<T>(); }
    }
    public class MonoBehaviour : Component { }
    public enum AnimatorControllerParameterType { Float = 1, Int = 3, Bool = 4, Trigger = 9 }
    public class AnimatorControllerParameter
    { public int nameHash; public AnimatorControllerParameterType type; }
    public class Animator : Component
    {
        public int Reads;
        public AnimatorControllerParameter[] Values;
        public AnimatorControllerParameter[] parameters { get { ++Reads; return Values; } }
        public static int StringToHash(string value)
        { unchecked { int h = 17; foreach (char c in value) h = h * 31 + c; return h; } }
    }
}
public class ZSyncAnimation : UnityEngine.MonoBehaviour { }
namespace ValheimNpcCompanions
{
    public class Quartermaster : UnityEngine.MonoBehaviour { }
}
namespace ValheimNpcCompanions.Tests
{
    public static class SettlerAnimatorCompatibilityHarness
    {
        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception(message); }
        private static bool Allowed(ZSyncAnimation sync, string name, UnityEngine.AnimatorControllerParameterType type)
        { return SettlerAnimatorCompatibility.Allows(sync, UnityEngine.Animator.StringToHash(name), type); }
        private static bool Prefix(string patch, ZSyncAnimation sync, object parameter)
        {
            var type = typeof(SettlerAnimatorCompatibility).GetNestedType(patch, BindingFlags.NonPublic);
            return (bool)type.GetMethod("Prefix", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new[] { sync, parameter });
        }
        public static string Run(string[] names, int[] types)
        {
            var actor = new UnityEngine.GameObject(); actor.AddComponent<Quartermaster>();
            var animator = actor.AddComponent<UnityEngine.Animator>();
            var sync = actor.AddComponent<ZSyncAnimation>();
            var values = new List<UnityEngine.AnimatorControllerParameter>();
            for (int i = 0; i < names.Length; ++i) values.Add(new UnityEngine.AnimatorControllerParameter {
                nameHash = UnityEngine.Animator.StringToHash(names[i]), type = (UnityEngine.AnimatorControllerParameterType)types[i] });
            animator.Values = values.ToArray();
            for (int i = 0; i < names.Length; ++i) {
                var type = (UnityEngine.AnimatorControllerParameterType)types[i];
                Check(Allowed(sync, names[i], type), "Supported native parameter rejected: " + names[i]);
                foreach (UnityEngine.AnimatorControllerParameterType wrong in Enum.GetValues(typeof(UnityEngine.AnimatorControllerParameterType)))
                    if (wrong != type) Check(!Allowed(sync, names[i], wrong), "Wrong-type write admitted: " + names[i]);
            }
            foreach (string name in new[] { "turn_speed", "tilt" })
                Check(!Allowed(sync, name, UnityEngine.AnimatorControllerParameterType.Float), "Unsupported float admitted: " + name);
            foreach (string name in new[] { "alert", "sleeping", "flying" })
                Check(!Allowed(sync, name, UnityEngine.AnimatorControllerParameterType.Bool), "Unsupported bool admitted: " + name);
            foreach (string name in new[] { "consume", "fly_takeoff", "fly_land" }) {
                Check(!Prefix("TriggerSend", sync, name), "Invalid outbound trigger admitted");
                Check(!Prefix("TriggerReceive", sync, name), "Invalid remote trigger admitted");
            }
            foreach (string name in new[] { "emote_dance", "emote_cheer", "swing_longsword0", "bow_fire", "jump" }) {
                Check(Prefix("TriggerSend", sync, name), "Valid outbound trigger rejected: " + name);
                Check(Prefix("TriggerReceive", sync, name), "Valid remote trigger rejected: " + name);
            }
            Check(Prefix("BoolWrite", sync, UnityEngine.Animator.StringToHash("blocking")), "Blocking rejected");
            Check(Prefix("FloatWrite", sync, UnityEngine.Animator.StringToHash("forward_speed")), "Movement rejected");
            Check(Prefix("IntWrite", sync, UnityEngine.Animator.StringToHash("statei")), "Weapon state rejected");
            Check(!Prefix("BoolWrite", sync, UnityEngine.Animator.StringToHash("emote_dance")), "Trigger accepted as bool");
            for (int i = 0; i < 1000; ++i) Allowed(sync, "forward_speed", UnityEngine.AnimatorControllerParameterType.Float);
            Check(animator.Reads == 1, "Parameters read again during cached writes");
            var creature = new UnityEngine.GameObject().AddComponent<ZSyncAnimation>();
            Check(Allowed(creature, "turn_speed", UnityEngine.AnimatorControllerParameterType.Float), "Non-settler behavior changed");
            var second = new UnityEngine.GameObject(); second.AddComponent<Quartermaster>();
            var secondAnimator = second.AddComponent<UnityEngine.Animator>();
            secondAnimator.Values = new UnityEngine.AnimatorControllerParameter[0];
            var secondSync = second.AddComponent<ZSyncAnimation>();
            Check(!Allowed(secondSync, "forward_speed", UnityEngine.AnimatorControllerParameterType.Float), "Cache leaked between instances");
            var cache = actor.GetComponent<SettlerAnimatorParameterCache>();
            typeof(SettlerAnimatorParameterCache).GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(cache, null);
            var dictionary = (System.Collections.IDictionary)typeof(SettlerAnimatorCompatibility)
                .GetField("Caches", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            Check(!dictionary.Contains(sync), "Destroyed actor retained in static cache");
            return "Animator compatibility: actual player parameters preserved; absent/type-mismatched writes, remote triggers, cache reuse, instance isolation and destruction verified.";
        }
    }
}
