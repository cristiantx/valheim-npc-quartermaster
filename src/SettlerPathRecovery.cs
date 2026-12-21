using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ValheimNpcCompanions
{
    public sealed partial class Quartermaster
    {
        private static readonly FieldInfo NativePath = AccessTools.Field(typeof(BaseAI), "m_path");
        private static readonly FieldInfo NativePathTime = AccessTools.Field(typeof(BaseAI), "m_lastFindPathTime");
        private static readonly int DetourMask = LayerMask.GetMask("Default", "Default_small", "static_solid", "piece", "terrain", "vehicle");
        private readonly List<Vector3> detourPath = new List<Vector3>();
        private static readonly float[] DetourAngles = { 45f, -45f, 90f, -90f, 135f, -135f, 180f };
        private string recoveryRoute;
        private Vector3 recoveryProgressPosition;
        private float recoveryProgressAt, recoveryNextAttempt, detourUntil, detourCheckAt, recoveryBestDistance;
        private int recoveryAttempts;
        private Vector3? detourPoint;

        private void ResetPathRecovery()
        {
            recoveryRoute = null;
            detourPoint = null;
            recoveryAttempts = 0;
        }

        private void MoveWorkRoute(float dt, Vector3 approach, string route)
        {
            var position = transform.position;
            var distance = Vector3.Distance(position, approach);
            var now = Time.time;
            if (recoveryRoute != route) {
                ResetPathRecovery();
                recoveryRoute = route;
                recoveryProgressPosition = position;
                recoveryProgressAt = recoveryNextAttempt = now;
                recoveryBestDistance = distance;
            }
            if (detourPoint.HasValue) {
                var offset = detourPoint.Value - position;
                var horizontal = new Vector3(offset.x, 0, offset.z);
                if (now < detourUntil && humanoid.IsOnGround() && !humanoid.IsSwimming() &&
                    !SettlerPathRules.DetourReached(horizontal.magnitude, offset.y)) {
                    // Recheck a short segment while moving, in case someone places or
                    // removes a building piece during the escape.
                    if (now < detourCheckAt || ClearDetour(humanoid.GetCollider(), position, detourPoint.Value)) {
                        if (now >= detourCheckAt) detourCheckAt = now + .25f;
                        ai.MoveTowards(horizontal, false);
                        return;
                    }
                }
                detourPoint = null;
                recoveryProgressPosition = position;
                recoveryProgressAt = now;
                recoveryNextAttempt = now + 1f;
                InvalidateWorkPath();
            }
            if (Vector3.Distance(position, recoveryProgressPosition) >= .35f) {
                recoveryProgressPosition = position;
                recoveryProgressAt = now;
            }
            // Meaningful progress allows recovery at a different obstacle further down the route.
            if (recoveryBestDistance - distance >= 1.5f) {
                recoveryBestDistance = distance;
                recoveryAttempts = 0;
            }
            if (now >= recoveryNextAttempt && SettlerPathRules.CanAttemptDetour(now - recoveryProgressAt, recoveryAttempts,
                humanoid.IsOnGround() && !humanoid.IsSwimming() && !humanoid.IsAttached())) {
                recoveryNextAttempt = now + 3f;
                recoveryAttempts++;
                if (TryFindDetour(position, approach, out var waypoint)) {
                    detourPoint = waypoint;
                    detourUntil = now + 3f;
                    detourCheckAt = now + .25f;
                    Plugin.Log.LogInfo("Settler '" + DisplayName + "' walking around obstruction; waypoint=" + waypoint.ToString("F2"));
                    var direction = waypoint - position; direction.y = 0;
                    ai.MoveTowards(direction, false);
                    return;
                }
                if (recoveryAttempts == SettlerPathRules.MaxDetourAttempts)
                    Plugin.Log.LogInfo("Settler '" + DisplayName + "' found no clear local detour at " + position.ToString("F2"));
                // Geometry may have changed while the native result was cached.
                InvalidateWorkPath();
            }
            WorldAccess.Move.Invoke(ai, new object[] { dt, WorldAccess.MovementTarget(this, approach), .2f, false });
        }

        private void InvalidateWorkPath()
        {
            if (NativePathTime == null) return;
            (NativePath?.GetValue(ai) as List<Vector3>)?.Clear();
            NativePathTime.SetValue(ai, Time.time - 6f);
        }

        private bool TryFindDetour(Vector3 position, Vector3 approach, out Vector3 waypoint)
        {
            waypoint = position;
            var capsule = humanoid.GetCollider();
            if (!capsule || !capsule.enabled || !Pathfinding.instance) return false;
            var path = NativePath?.GetValue(ai) as List<Vector3>;
            // Use the direction into the actual blocked corner, not the distant chest bearing.
            var direction = (path != null && path.Count > 0 ? path[0] : approach) - position;
            direction.y = 0;
            if (direction.sqrMagnitude < .04f) {
                direction = approach - position; direction.y = 0;
                if (direction.sqrMagnitude < .04f) return false;
            }
            direction.Normalize();
            var length = recoveryAttempts == 1 ? 1.2f : 1.8f;
            var side = recoveryAttempts % 2 == 0 ? -1f : 1f;
            foreach (var angle in DetourAngles) {
                var candidate = position + Quaternion.AngleAxis(angle * side, Vector3.up) * direction * length;
                if (!Pathfinding.instance.GetPath(position, candidate, detourPath, ai.m_pathAgentType, true, false, false) || detourPath.Count == 0) continue;
                var end = detourPath[detourPath.Count - 1];
                if (!SettlerPathRules.ValidDetourEndpoint(Utils.DistanceXZ(position, end), Utils.DistanceXZ(candidate, end), end.y - position.y)) continue;
                if (!DirectDetour(position, end) || !ClearDetour(capsule, position, end)) continue;
                waypoint = end;
                return true;
            }
            return false;
        }

        private bool DirectDetour(Vector3 start, Vector3 end)
        {
            // Require a local, same-floor path that follows the escape segment. A full
            // navmesh path around a wall or via stairs is unsuitable for direct movement.
            var segment = end - start;
            segment.y = 0;
            foreach (var corner in detourPath) {
                var offset = corner - start;
                if (Mathf.Abs(offset.y) > .35f) return false;
                offset.y = 0;
                var along = Mathf.Clamp01(Vector3.Dot(offset, segment) / segment.sqrMagnitude);
                if ((offset - segment * along).sqrMagnitude > .35f * .35f) return false;
            }
            return true;
        }

        private static bool ClearDetour(CapsuleCollider capsule, Vector3 start, Vector3 end)
        {
            if (!capsule || !capsule.enabled) return false;
            var bounds = capsule.bounds;
            var radius = Mathf.Min(bounds.extents.x, bounds.extents.z) - .02f;
            if (radius <= .05f || bounds.size.y < radius * 2f) return false;
            // Lift the bottom slightly above the floor to allow ordinary floor seams.
            // The remainder of the physical capsule must fit around the obstacle.
            var bottom = bounds.center + Vector3.down * (bounds.extents.y - radius - .12f);
            var top = bounds.center + Vector3.up * (bounds.extents.y - radius);
            var delta = end - start;
            if (Physics.CapsuleCast(bottom, top, radius, delta.normalized, delta.magnitude, DetourMask, QueryTriggerInteraction.Ignore) ||
                Physics.CheckCapsule(bottom + delta, top + delta, radius, DetourMask, QueryTriggerInteraction.Ignore)) return false;
            // Verify continuous footing as a second check against navmesh links over gaps.
            var samples = Mathf.CeilToInt(delta.magnitude / .35f);
            for (var i = 1; i <= samples; i++) {
                var point = Vector3.Lerp(start, end, (float)i / samples);
                if (!Physics.Raycast(point + Vector3.up * .35f, Vector3.down, out var hit, .75f, DetourMask, QueryTriggerInteraction.Ignore) ||
                    hit.normal.y < .5f) return false;
            }
            return true;
        }
    }
}
