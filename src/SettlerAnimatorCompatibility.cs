using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimNpcCompanions
{
    // MonsterAI/Character retain creature-only animation writes after the human visual swap.
    // Filter only settlers, before native getters can warn about an absent parameter.
    internal static class SettlerAnimatorCompatibility
    {
        private static readonly Dictionary<ZSyncAnimation, SettlerAnimatorParameterCache> Caches =
            new Dictionary<ZSyncAnimation, SettlerAnimatorParameterCache>();

        internal static void Forget(ZSyncAnimation sync)
        {
            if (!ReferenceEquals(sync, null)) Caches.Remove(sync);
        }

        private static SettlerAnimatorParameterCache Find(ZSyncAnimation sync)
        {
            SettlerAnimatorParameterCache cache;
            if (Caches.TryGetValue(sync, out cache) && cache) return cache;
            if (!sync.GetComponent<Quartermaster>()) return null;
            var animator = sync.GetComponentInChildren<Animator>(true);
            // Native Awake may not have run yet; retry once a visual exists.
            if (!animator) return null;
            cache = sync.GetComponent<SettlerAnimatorParameterCache>();
            if (!cache) cache = sync.gameObject.AddComponent<SettlerAnimatorParameterCache>();
            cache.Initialize(sync, animator);
            Caches[sync] = cache;
            return cache;
        }

        internal static bool Allows(ZSyncAnimation sync, int hash, AnimatorControllerParameterType type)
        {
            var cache = Find(sync);
            return !cache || cache.Contains(hash, type);
        }

        [HarmonyPatch(typeof(ZSyncAnimation), "Awake")]
        private static class Prime
        {
            private static void Postfix(ZSyncAnimation __instance) { Find(__instance); }
        }

        // Native string overloads delegate to these hash overloads.
        [HarmonyPatch(typeof(ZSyncAnimation), "SetBool", new[] { typeof(int), typeof(bool) })]
        private static class BoolWrite
        {
            private static bool Prefix(ZSyncAnimation __instance, int hash)
            { return Allows(__instance, hash, AnimatorControllerParameterType.Bool); }
        }

        [HarmonyPatch(typeof(ZSyncAnimation), "SetFloat", new[] { typeof(int), typeof(float) })]
        private static class FloatWrite
        {
            private static bool Prefix(ZSyncAnimation __instance, int hash)
            { return Allows(__instance, hash, AnimatorControllerParameterType.Float); }
        }

        [HarmonyPatch(typeof(ZSyncAnimation), "SetInt", new[] { typeof(int), typeof(int) })]
        private static class IntWrite
        {
            private static bool Prefix(ZSyncAnimation __instance, int hash)
            { return Allows(__instance, hash, AnimatorControllerParameterType.Int); }
        }

        [HarmonyPatch(typeof(ZSyncAnimation), "SetTrigger", new[] { typeof(string) })]
        private static class TriggerSend
        {
            private static bool Prefix(ZSyncAnimation __instance, string name)
            { return Allows(__instance, Animator.StringToHash(name), AnimatorControllerParameterType.Trigger); }
        }

        // Receivers bypass SetTrigger, so validate the network entry point as well.
        [HarmonyPatch(typeof(ZSyncAnimation), "RPC_SetTrigger", new[] { typeof(long), typeof(string) })]
        private static class TriggerReceive
        {
            private static bool Prefix(ZSyncAnimation __instance, string name)
            { return Allows(__instance, Animator.StringToHash(name), AnimatorControllerParameterType.Trigger); }
        }
    }

    internal sealed class SettlerAnimatorParameterCache : MonoBehaviour
    {
        private ZSyncAnimation sync;
        private readonly Dictionary<int, AnimatorControllerParameterType> parameters =
            new Dictionary<int, AnimatorControllerParameterType>();

        internal void Initialize(ZSyncAnimation owner, Animator animator)
        {
            sync = owner; parameters.Clear();
            foreach (var parameter in animator.parameters) parameters[parameter.nameHash] = parameter.type;
        }

        internal bool Contains(int hash, AnimatorControllerParameterType expected)
        {
            AnimatorControllerParameterType actual;
            return parameters.TryGetValue(hash, out actual) && actual == expected;
        }

        private void OnDestroy()
        {
            SettlerAnimatorCompatibility.Forget(sync); parameters.Clear(); sync = null;
        }
    }
}
