using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ValheimNpcCompanions
{
    internal sealed class RecruitmentSite
    {
        public bool HasFire, OnLand;
        public string Failure;
        public float OriginX, OriginY, OriginZ, ApproachX, ApproachY, ApproachZ;
        internal Vector3 Origin() { return new Vector3(OriginX, OriginY, OriginZ); }
        internal Vector3 Approach() { return new Vector3(ApproachX, ApproachY, ApproachZ); }
        internal static bool Fire(Vector3 position)
        { return Object.FindObjectsByType<Fireplace>(FindObjectsSortMode.None).Any(f => f && f.IsBurning() && Vector3.Distance(position, f.transform.position) <= 10f); }
        internal static RecruitmentSite Inspect(RecruitmentBoard board, bool findRoute)
        {
            var site = new RecruitmentSite { HasFire = Fire(board.transform.position), OnLand = !board.GetComponentInParent<Ship>() };
            if (!findRoute || !site.HasFire || !site.OnLand) return site;
            var prefab = ZNetScene.instance.GetPrefab(Plugin.PrefabName);
            if (!prefab || !Pathfinding.instance || !ZoneSystem.instance) return null;
            var agent = (Pathfinding.AgentType)AccessTools.Field(typeof(BaseAI), "m_pathAgentType").GetValue(prefab.GetComponent<MonsterAI>());
            var terrainMask = LayerMask.GetMask("terrain"); var solidMask = LayerMask.GetMask("Default", "static_solid", "piece", "character", "character_net");
            var phase = Random.Range(0, Mathf.PI * 2);
            var safeOrigins = 0;
            var path = new List<Vector3>();
            // The sign itself may be mounted inside a post or railing. Route to a
            // nearby standing position instead, without increasing permitted reach.
            var approaches = new List<Vector3> { board.transform.position };
            for (int j = 0; j < 8; j++) {
                var angle = j * Mathf.PI / 4;
                approaches.Add(board.transform.position + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * 1.5f);
            }
            for (int i = 0; i < 20; i++) {
                // Cover the whole perimeter on every retry instead of clustering
                // random probes on the same obstructed side of the settlement.
                var angle = phase + i * Mathf.PI / 10; var radius = i % 2 == 0 ? 24f : 32f;
                var candidate = board.transform.position + new Vector3(Mathf.Cos(angle) * radius, 40, Mathf.Sin(angle) * radius); RaycastHit hit;
                if (!Physics.Raycast(candidate, Vector3.down, out hit, 100, terrainMask, QueryTriggerInteraction.Ignore) || hit.normal.y < .8f || hit.point.y < ZoneSystem.instance.m_waterLevel + .5f) continue;
                candidate = hit.point + Vector3.up * .2f;
                if (Physics.CheckCapsule(candidate + Vector3.up * .45f, candidate + Vector3.up * 1.6f, .45f, solidMask, QueryTriggerInteraction.Ignore)) continue;
                safeOrigins++;
                foreach (var target in approaches.OrderBy(p => (p - candidate).sqrMagnitude)) {
                    path.Clear();
                    if (!Pathfinding.instance.GetPath(candidate, target, path, agent, true, false, false) || path.Count == 0) continue;
                    var approach = path[path.Count - 1];
                    var delta = candidate - board.transform.position;
                    if (!RecruitmentProbe.ValidSite(delta.x, delta.y, delta.z, Vector3.Distance(approach, board.transform.position))) continue;
                    if (Physics.CheckCapsule(approach + Vector3.up * .45f, approach + Vector3.up * 1.6f, .45f, solidMask, QueryTriggerInteraction.Ignore)) continue;
                    site.OriginX = candidate.x; site.OriginY = candidate.y; site.OriginZ = candidate.z;
                    site.ApproachX = approach.x; site.ApproachY = approach.y; site.ApproachZ = approach.z;
                    return site;
                }
            }
            site.Failure = safeOrigins == 0
                ? "No clear dry arrival ground 24–32 m from the board; retrying."
                : "No walking route from outside to a clear spot beside the board. Check gates and obstructions; retrying.";
            return site;
        }
    }
}
