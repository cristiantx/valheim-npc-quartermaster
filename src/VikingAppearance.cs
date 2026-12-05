using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Jotunn.Managers;
using UnityEngine;

namespace ValheimNpcCompanions
{
    internal static class VikingVisual
    {
        private static IEnumerable<FieldInfo> SerializedFields(Type type)
        {
            return type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(f => !f.IsStatic && !f.IsInitOnly && !f.IsNotSerialized &&
                    (f.IsPublic || Attribute.IsDefined(f, typeof(SerializeField))));
        }
        private static Transform MapTransform(Transform value, Transform donor, Transform originalVisual, Transform clone, Transform npc)
        {
            if (value == donor) return npc;
            if (value == originalVisual) return clone;
            if (!value.IsChildOf(donor)) return value; // Shared asset, not a player instance reference.
            if (!value.IsChildOf(originalVisual)) return null;
            var names = new List<string>();
            for (var t = value; t != originalVisual; t = t.parent) names.Add(t.name);
            names.Reverse(); return clone.Find(string.Join("/", names.ToArray()));
        }
        private static object Remap(object value, Transform donor, Transform originalVisual, Transform clone, Transform npc)
        {
            var go = value as GameObject;
            if (go) { var mapped = MapTransform(go.transform, donor, originalVisual, clone, npc); return mapped ? mapped.gameObject : null; }
            var component = value as Component;
            if (component) {
                var mapped = MapTransform(component.transform, donor, originalVisual, clone, npc);
                if (!mapped) return null;
                if (component is Transform) return mapped;
                if (mapped == component.transform) return component;
                var originals = component.GetComponents(component.GetType());
                var copies = mapped.GetComponents(component.GetType());
                var index = Array.IndexOf(originals, component);
                return index >= 0 && index < copies.Length ? copies[index] : null;
            }
            var array = value as Array;
            if (array != null) {
                var copy = (Array)array.Clone();
                for (var i = 0; i < copy.Length; i++) copy.SetValue(Remap(copy.GetValue(i), donor, originalVisual, clone, npc), i);
                return copy;
            }
            var list = value as IList;
            if (list != null && !list.IsReadOnly && !list.IsFixedSize) {
                var copy = (IList)Activator.CreateInstance(value.GetType());
                foreach (var entry in list) copy.Add(Remap(entry, donor, originalVisual, clone, npc));
                return copy;
            }
            return value;
        }
        internal static bool Apply(GameObject npc)
        {
            GameObject human = null;
            Transform old = null;
            bool oldActive = true;
            var backups = new List<Action>();
            var added = new List<Component>();
            GameObject eyeAnchor = null;
            try {
                if (npc.activeInHierarchy) throw new InvalidOperationException("Visual swap requires an inactive prefab.");
                var donor = PrefabManager.Instance.GetPrefab("Player");
                var source = donor ? donor.transform.Find("Visual") : null;
                old = npc.transform.Find("Visual");
                if (old) oldActive = old.gameObject.activeSelf;
                var equipment = donor ? donor.GetComponent<VisEquipment>() : null;
                if (!source || !old || !equipment || equipment.m_models == null || equipment.m_models.Length < 2)
                    throw new InvalidOperationException("Vanilla player visual/female model is unavailable.");
                human = UnityEngine.Object.Instantiate(source.gameObject, npc.transform, false);
                human.name = "HumanVisualBuilding";
                if (!human.GetComponentInChildren<Animator>(true) || human.GetComponentInChildren<Player>(true))
                    throw new InvalidOperationException("Unexpected vanilla player visual layout.");
                foreach (var type in new[] { typeof(VisEquipment), typeof(ZSyncAnimation), typeof(FootStep) }) {
                    var src = donor.GetComponent(type);
                    if (!src) continue;
                    var dest = npc.GetComponent(type);
                    if (!dest) { dest = npc.AddComponent(type); added.Add(dest); }
                    foreach (var field in SerializedFields(type)) {
                        var prior = field.GetValue(dest); var savedTarget = dest; var savedField = field;
                        backups.Add(() => savedField.SetValue(savedTarget, prior));
                        field.SetValue(dest, Remap(field.GetValue(src), donor.transform, source, human.transform, npc.transform));
                    }
                }
                // Serialized callbacks on the visual must never retain a reference to the donor Player root.
                foreach (var behaviour in human.GetComponentsInChildren<MonoBehaviour>(true)) {
                    if (!behaviour) continue;
                    foreach (var field in SerializedFields(behaviour.GetType()))
                        field.SetValue(behaviour, Remap(field.GetValue(behaviour), donor.transform, source, human.transform, npc.transform));
                }
                var eye = AccessTools.Field(typeof(Character), "m_eye");
                var character = npc.GetComponent<Humanoid>();
                foreach (var field in SerializedFields(typeof(Humanoid))) {
                    var prior = field.GetValue(character); var savedField = field;
                    backups.Add(() => savedField.SetValue(character, prior));
                }
                var oldEye = eye.GetValue(character); backups.Add(() => eye.SetValue(character, oldEye));
                var sourceEye = eye.GetValue(donor.GetComponent<Player>()) as Transform;
                if (!sourceEye) throw new InvalidOperationException("Player eye anchor is unavailable.");
                var mappedEye = Remap(sourceEye, donor.transform, source, human.transform, npc.transform) as Transform;
                if (!mappedEye) {
                    eyeAnchor = new GameObject("VikingEye"); eyeAnchor.transform.SetParent(npc.transform, false);
                    eyeAnchor.transform.localPosition = donor.transform.InverseTransformPoint(sourceEye.position);
                    eyeAnchor.transform.localRotation = Quaternion.Inverse(donor.transform.rotation) * sourceEye.rotation;
                    mappedEye = eyeAnchor.transform;
                }
                if (!mappedEye.IsChildOf(npc.transform)) throw new InvalidOperationException("Player eye could not be rebound.");
                eye.SetValue(character, mappedEye);
                var vis = npc.GetComponent<VisEquipment>();
                if (!vis.m_bodyModel || !vis.m_bodyModel.transform.IsChildOf(human.transform) ||
                    !vis.m_leftHand || !vis.m_leftHand.IsChildOf(human.transform) ||
                    !vis.m_rightHand || !vis.m_rightHand.IsChildOf(human.transform))
                    throw new InvalidOperationException("Human body/equipment joints could not be rebound.");
                vis.m_isPlayer = true; // Enables human mesh/colors; the gameplay root remains Humanoid + MonsterAI.
                vis.m_playerComponent = null; vis.m_randomModelIndex = false;
                vis.m_npcHairChance = 1f; vis.m_npcBeardChance = 0f;
                AccessTools.Field(typeof(Humanoid), "m_hairItem").SetValue(character, "Hair2");
                AccessTools.Field(typeof(Humanoid), "m_beardItem").SetValue(character, "");
                character.m_defaultItems = new[] { PrefabManager.Instance.GetPrefab("ArmorRagsChest"), PrefabManager.Instance.GetPrefab("ArmorRagsLegs") }.Where(p => p).ToArray();
                character.m_randomWeapon = new GameObject[0]; character.m_randomArmor = new GameObject[0];
                character.m_randomShield = new GameObject[0]; character.m_randomSets = new Humanoid.ItemSet[0];
                character.m_randomItems = new Humanoid.RandomItem[0];
                var playerBody = donor.GetComponent<Humanoid>();
                character.m_damageModifiers = SettlerBodyRules.HumanDamage(playerBody.m_damageModifiers);
                character.m_acceleration = playerBody.m_acceleration;
                character.m_canSwim = playerBody.m_canSwim;
                character.m_swimDepth = playerBody.m_swimDepth;
                character.m_swimSpeed = playerBody.m_swimSpeed;
                character.m_swimTurnSpeed = playerBody.m_swimTurnSpeed;
                character.m_swimAcceleration = playerBody.m_swimAcceleration;
                character.m_tolerateSmoke = playerBody.m_tolerateSmoke;
                character.m_staggerDamageFactor = playerBody.m_staggerDamageFactor;
                character.m_killedForAchievements = Utils.AchievementInclusion.Excluded;
                character.m_unarmedWeapon = playerBody.m_unarmedWeapon;
                character.m_hitEffects = playerBody.m_hitEffects;
                character.m_critHitEffects = playerBody.m_critHitEffects;
                character.m_backstabHitEffects = playerBody.m_backstabHitEffects;
                character.m_pickupEffects = playerBody.m_pickupEffects;
                character.m_dropEffects = playerBody.m_dropEffects;
                character.m_consumeItemEffects = playerBody.m_consumeItemEffects;
                character.m_equipEffects = playerBody.m_equipEffects;
                var ai = npc.GetComponent<MonsterAI>();
                foreach (var field in SerializedFields(typeof(MonsterAI))) {
                    var saved = field.GetValue(ai); var savedField = field;
                    backups.Add(() => savedField.SetValue(ai, saved));
                }
                ai.m_idleSound = new EffectList(); ai.m_idleSoundChance = 0;
                ai.m_hearRange = 30f;
                ai.m_pathAgentType = Pathfinding.AgentType.HumanoidAvoidWater;
                ai.m_avoidWater = true;
                // Skeleton smooth movement advances along the facing direction,
                // which rounds off navmesh corners and collides with furniture.
                ai.m_smoothMovement = false;
                ai.m_alertedEffects = new EffectList(); ai.m_wakeupEffects = new EffectList(); ai.m_sleepEffects = new EffectList();
                foreach (var voice in npc.GetComponentsInChildren<RandomSpeak>(true)) {
                    var enabled = voice.enabled; var savedVoice = voice;
                    backups.Add(() => savedVoice.enabled = enabled); voice.enabled = false;
                }
                // Avoid emitting the skeleton's bone-shatter/death visuals from a human body.
                character.m_deathEffects = new EffectList();
                added.Add(npc.AddComponent<VikingAppearance>());
                old.name = "SkeletonVisualUnused";
                human.name = "Visual";
                old.gameObject.SetActive(false);
                UnityEngine.Object.DestroyImmediate(old.gameObject);
                Plugin.Log.LogInfo("Prepared female Viking player visuals for NPC prefab.");
                return true;
            }
            catch (Exception ex) {
                foreach (var restore in backups.AsEnumerable().Reverse()) restore();
                foreach (var component in added) if (component) UnityEngine.Object.DestroyImmediate(component);
                if (human) UnityEngine.Object.DestroyImmediate(human);
                if (eyeAnchor) UnityEngine.Object.DestroyImmediate(eyeAnchor);
                if (old) { old.name = "Visual"; old.gameObject.SetActive(oldActive); }
                Plugin.Log.LogError("Human NPC visual unavailable; retaining original appearance: " + ex);
                return false;
            }
        }
    }
    public sealed class VikingAppearance : MonoBehaviour
    {
        internal const string PresetKey = "npcqm_appearance_preset_v1";
        internal const string LegacyKey = "npcqm_female_viking_v1";
        private void Update()
        { InitializeOnce(); }

        internal void InitializeOnce()
        {
            var view = GetComponent<ZNetView>();
            if (!view || !view.IsValid()) return;
            var data = view.GetZDO();
            var saved = data.GetInt(PresetKey, -1);
            if (saved >= 0 && saved < AppearancePresets.Count) { enabled = false; return; }
            if (!view.IsOwner()) return;
            var legacy = data.GetBool(LegacyKey, false);
            // Only the simulation owner rolls. The saved choice and native visual data replicate together.
            var index = AppearancePresets.Choose(saved, legacy, legacy ? 0 : UnityEngine.Random.Range(0, AppearancePresets.Count));
            if (!legacy) {
                if (!ObjectDB.instance) return; // Wait for cosmetic prefab availability before committing a choice.
                var preset = AppearancePresets.Get(index);
                var hair = AvailableItem(preset.Hair, "Hair2");
                var beard = preset.Model == 0 ? AvailableItem(preset.Beard, "") : "";
                data.Set(ZDOVars.s_modelIndex, preset.Model);
                data.Set(ZDOVars.s_skinColor, new Vector3(preset.SkinR, preset.SkinG, preset.SkinB));
                data.Set(ZDOVars.s_hairColor, new Vector3(preset.HairR, preset.HairG, preset.HairB));
                data.Set(ZDOVars.s_beardItem, beard.Length == 0 ? 0 : beard.GetStableHashCode());
                data.Set(ZDOVars.s_noBeard, beard.Length == 0);
                data.Set(ZDOVars.s_noHair, hair.Length == 0);
                data.Set(ZDOVars.s_hairItem, hair.Length == 0 ? 0 : hair.GetStableHashCode());
                data.Set(LegacyKey, true);
            }
            // Existing companions retain their exact native visual fields on upgrade.
            data.Set(PresetKey, index);
            ZDOMan.instance.ForceSendZDO(data.m_uid);
            enabled = false;
        }
        private static string AvailableItem(string preferred, string fallback)
        {
            if (preferred.Length == 0 || ObjectDB.instance.GetItemPrefab(preferred)) return preferred;
            Plugin.Log.LogWarning("NPC appearance cosmetic unavailable: " + preferred + "; using " + (fallback.Length == 0 ? "none" : fallback));
            return fallback.Length != 0 && ObjectDB.instance.GetItemPrefab(fallback) ? fallback : "";
        }
    }
}
