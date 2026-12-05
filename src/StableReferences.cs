using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ValheimNpcCompanions
{
    // Native IDs are session addresses in Valheim 1.0; arbitrary strings are NOT remapped on load.
    internal static class StableReferences
    {
        internal const string IdentityKey = "npcqm_stable_identity_v1";
        private sealed class Entry { internal ZDO Data; internal ZDOID Runtime; }
        private sealed class Write { internal ZDO Data; internal ZDOID Runtime; internal string Id, Request; internal long Owner; internal float Retry; internal bool Acknowledged; internal uint Revision; }
        private static readonly Dictionary<string, Entry> Index = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private static readonly HashSet<string> Seen = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<string> Confirmed = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Write> Writes = new Dictionary<string, Write>(StringComparer.Ordinal);
        private static readonly Dictionary<ZDOID, float> Requests = new Dictionary<ZDOID, float>();
        private static ZDOMan world;
        private static float nextIndex;
        private static void CheckWorld()
        {
            if (world == ZDOMan.instance) return;
            Reset(); world = ZDOMan.instance;
        }
        internal static void Reset() { Index.Clear(); Seen.Clear(); Confirmed.Clear(); Writes.Clear(); Requests.Clear(); world = null; nextIndex = 0; }
        private static bool Server { get { return ZNet.instance && ZNet.instance.IsServer(); } }
        private static bool Current(ZDO data, ZDOID captured) {
            return data != null && world != null && StableLinkRules.SameAddress(captured.UserID, captured.ID, data.m_uid.UserID, data.m_uid.ID, world.GetZDO(captured) == data);
        }
        private static void Register(string id, ZDO data) { Index[id] = new Entry { Data = data, Runtime = data.m_uid }; Seen.Add(id); }
        private static ZDO Find(string id)
        {
            Entry entry;
            if (!Index.TryGetValue(id, out entry) || !Current(entry.Data, entry.Runtime)) return null;
            var stored = entry.Data.GetString(IdentityKey, "");
            return stored == id || stored == "" && Writes.ContainsKey(id) ? entry.Data : null;
        }
        internal static string Key(ZDOID runtime)
        {
            CheckWorld(); var data = world == null ? null : world.GetZDO(runtime);
            if (data == null || WorldAccess.Server == 0) return "";
            string stored = data.GetString(IdentityKey, "");
            string known = Index.FirstOrDefault(pair => pair.Value.Data == data && Current(data, pair.Value.Runtime)).Key;
            if (!StableLinkRules.IsPersistent(stored) && !Server) {
                float next;
                if (!Requests.TryGetValue(runtime, out next) || Time.realtimeSinceStartup >= next) {
                    Requests[runtime] = Time.realtimeSinceStartup + 1f;
                    QuartermasterNetwork.Send(WorldAccess.Server, new QuartermasterMessage { Kind = "stableidentityrequest", Chest = WorldAccess.RuntimeKey(runtime) });
                }
                return "";
            }
            string id = StableLinkRules.Identity(StableLinkRules.IsPersistent(stored) ? stored : known, WorldAccess.Server, WorldAccess.RuntimeKey(runtime));
            Register(id, data);
            if (StableLinkRules.IsPersistent(stored)) {
                if (Server && !Writes.ContainsKey(id)) Confirmed.Add(id);
            } else if (data.IsOwner() || Server && data.GetOwner() == 0) {
                data.Set(IdentityKey, id); Confirmed.Add(id);
                ZDOMan.instance.ForceSendZDO(data.m_uid);
            } else if (Server && !Writes.ContainsKey(id)) {
                // The owner must persist this metadata before a configuration save can succeed.
                Writes[id] = new Write { Id = id, Data = data, Runtime = runtime, Request = Guid.NewGuid().ToString("N") };
            }
            return id;
        }
        private static void Reindex()
        {
            nextIndex = Time.realtimeSinceStartup + 1f;
            if (world == null) return;
            var objects = AccessTools.Field(typeof(ZDOMan), "m_objectsByID").GetValue(world) as Dictionary<ZDOID, ZDO>;
            if (objects == null) return;
            foreach (var data in objects.Values.ToArray()) {
                var id = data.GetString(IdentityKey, "");
                if (!StableLinkRules.IsPersistent(id)) continue;
                Entry existing;
                if (Index.TryGetValue(id, out existing) && Current(existing.Data, existing.Runtime) && existing.Data != data) {
                    Plugin.Log.LogError("Duplicate persistent NPC link identity; retaining unresolved data: " + id); continue;
                }
                Register(id, data);
                if (Server && !Writes.ContainsKey(id)) Confirmed.Add(id);
            }
        }
        internal static ZDO Resolve(string id)
        {
            CheckWorld(); if (!StableLinkRules.IsPersistent(id)) return null; // Never guess a legacy load-order address.
            ZDO data = Find(id);
            if (data != null) return data;
            if (Time.realtimeSinceStartup >= nextIndex) Reindex();
            data = Find(id); if (data != null) return data;
            return null;
        }
        internal static bool Ready(string id)
        {
            var data = Resolve(id); if (data == null) return false;
            Key(data.m_uid); return Confirmed.Contains(id) && !Writes.ContainsKey(id) && data.GetString(IdentityKey, "") == id;
        }
        internal static bool CanPrune(string id)
        { CheckWorld(); return StableLinkRules.CanPrune(id, Seen.Contains(id), Resolve(id) != null); }
        internal static void Tick()
        {
            CheckWorld(); if (!Server) return;
            foreach (var pair in Writes.ToArray()) {
                var write = pair.Value;
                if (!Current(write.Data, write.Runtime)) { Writes.Remove(pair.Key); continue; }
                if (Confirm(write)) continue;
                if (Time.realtimeSinceStartup < write.Retry) continue;
                write.Owner = write.Data.GetOwner(); write.Retry = Time.realtimeSinceStartup + 2f;
                if (write.Owner == 0 || write.Owner == WorldAccess.Self) {
                    write.Data.Set(IdentityKey, write.Id); Confirmed.Add(write.Id); Writes.Remove(pair.Key);
                    ZDOMan.instance.ForceSendZDO(write.Data.m_uid); continue;
                }
                QuartermasterNetwork.Send(write.Owner, new QuartermasterMessage { Kind = "stableidentity", Request = write.Request,
                    Chest = WorldAccess.RuntimeKey(write.Data.m_uid), Data = write.Id });
            }
        }
        internal static bool Receive(long sender, QuartermasterMessage m)
        {
            if (m.Kind != "stableidentity" && m.Kind != "stableidentityapplied" && m.Kind != "stableidentityrequest") return false;
            CheckWorld(); var data = world == null ? null : world.GetZDO(WorldAccess.ParseRuntime(m.Chest));
            if (m.Kind == "stableidentityrequest") {
                if (!Server || data == null || ZNet.instance.GetPeer(sender) == null) return true;
                var actor = QuartermasterNetwork.PlayerData(sender);
                if (actor == null || Vector3.Distance(actor.GetPosition(), data.GetPosition()) > 64f) return true;
                Key(data.m_uid); ZDOMan.instance.ForceSendZDO(sender, data.m_uid); return true;
            }
            if (m.Kind == "stableidentity") {
                if (sender != WorldAccess.Server || data == null || !data.IsOwner() || !StableLinkRules.IsPersistent(m.Data)) return true;
                var stored = data.GetString(IdentityKey, "");
                if (stored != "" && stored != m.Data) return true;
                data.Set(IdentityKey, m.Data); Register(m.Data, data);
                m.DataRevision = data.DataRevision; m.Kind = "stableidentityapplied";
                ZDOMan.instance.ForceSendZDO(WorldAccess.Server, data.m_uid);
                QuartermasterNetwork.Send(WorldAccess.Server, m); return true;
            }
            Write write;
            if (!Server || data == null || m.Data == null || !Writes.TryGetValue(m.Data, out write) || write.Data != data || !Current(data, write.Runtime) ||
                write.Request != m.Request || write.Owner != sender) return true;
            write.Acknowledged = true; write.Revision = m.DataRevision;
            Confirm(write); return true;
        }
        private static bool Confirm(Write write)
        {
            // Do not promote/publish a stale chest inventory merely to confirm metadata.
            // Wait for the owner's corresponding native full-ZDO packet to reach the host.
            if (!StableLinkRules.NativeConfirmed(write.Acknowledged, write.Revision, write.Data.DataRevision, write.Id, write.Data.GetString(IdentityKey, ""))) return false;
            Confirmed.Add(write.Id); Writes.Remove(write.Id); return true;
        }
    }
}
