using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimNpcCompanions
{
    public sealed class IdleRest : MonoBehaviour
    {
        private Quartermaster worker;
        private ZNetView view;
        private Humanoid body;
        private Animator animator;
        private Rigidbody physicsBody;
        private CapsuleCollider capsule;
        private Chair seat;
        private Vector3 approach, standingPosition;
        private Quaternion standingRotation;
        private Collider[] ignored = new Collider[0];
        private bool anchored, previousGravity, pending, active;
        private bool dancing, canDance;
        private float nextDance, danceUntil;
        private float idleSince, nextSearch, nextHeartbeat, walkStarted;
        private int epoch;
        private string appliedAnimation = "";
        private readonly Dictionary<string, float> deniedSeats = new Dictionary<string, float>();
        internal bool ControlsMovement { get { return active || pending; } }
        internal bool Seated { get { return anchored && worker && worker.IsOwner; } }
        internal bool Resting { get { return active && !dancing && (anchored || !seat) && worker && worker.IsOwner; } }
        internal Vector3 NavigationOrigin { get { return anchored ? standingPosition : transform.position; } }
        private void Awake()
        {
            worker = GetComponent<Quartermaster>(); view = GetComponent<ZNetView>(); body = GetComponent<Humanoid>();
            animator = GetComponentInChildren<Animator>(); physicsBody = GetComponent<Rigidbody>(); capsule = GetComponent<CapsuleCollider>();
            idleSince = Time.time;
            canDance = SettlerAnimations.CanPlay(animator, "emote_dance");
            nextDance = Time.time + Random.Range(45f, 100f);
        }
        internal void OwnershipChanged()
        {
            RestorePhysics(); active = pending = false; seat = null; epoch++; idleSince = Time.time; nextSearch = 0;
            if (worker.IsOwner) Wake();
        }
        private void OnDestroy() { RestorePhysics(); }
        internal void Wake()
        {
            var wasPending = pending;
            if (view && view.IsValid() && appliedAnimation == "") appliedAnimation = view.GetZDO().GetString(WorldAccess.RestAnimationKey, "");
            epoch++; pending = active = dancing = false; idleSince = Time.time;
            if (view && view.IsValid() && worker && worker.IsOwner && view.GetZDO().GetString(WorldAccess.RestModeKey, "") == "seat") {
                standingPosition = view.GetZDO().GetVec3(WorldAccess.RestStandKey, transform.position);
                standingRotation = Quaternion.Euler(view.GetZDO().GetVec3(WorldAccess.RestStandRotationKey, transform.eulerAngles));
                transform.SetPositionAndRotation(standingPosition, standingRotation);
                if (physicsBody) { physicsBody.position = standingPosition; physicsBody.rotation = standingRotation; }
            }
            RestorePhysics(); seat = null;
            if (view && view.IsValid() && view.IsOwner()) {
                if (wasPending || view.GetZDO().GetString(WorldAccess.RestSeatKey, "") != "")
                    QuartermasterNetwork.Send(WorldAccess.Server, new QuartermasterMessage { Kind = "seatrelease", Npc = worker.Id });
                view.GetZDO().Set(WorldAccess.RestSeatKey, ""); view.GetZDO().Set(WorldAccess.RestModeKey, "");
                view.GetZDO().Set(WorldAccess.RestAnimationKey, "");
            }
            ApplyAnimation("");
        }
        private void RestorePhysics()
        {
            foreach (var collider in ignored) if (collider && capsule) Physics.IgnoreCollision(capsule, collider, false);
            ignored = new Collider[0];
            if (anchored && physicsBody) physicsBody.useGravity = previousGravity;
            anchored = false;
        }
        private void ApplyAnimation(string animation)
        {
            if (appliedAnimation == animation || !animator) return;
            var fun = GetComponent<SettlerFun>();
            if (appliedAnimation != "" && !(appliedAnimation == "emote_dance" && fun && fun.DanceActive)) SettlerAnimations.Stop(animator, view, appliedAnimation);
            if (appliedAnimation.StartsWith("emote_") && (!fun || !fun.Performing)) animator.SetTrigger("emote_stop");
            appliedAnimation = animation;
            if (animation != "") SettlerAnimations.Start(animator, view, animation);
        }
        private void Update()
        {
            if (!view || !view.IsValid()) return;
            var data = view.GetZDO();
            ApplyAnimation(data.GetString(WorldAccess.RestAnimationKey, ""));
            if (!worker.IsOwner) return;
            if (!worker.CanRest || body.IsDead()) { if (active || pending || data.GetString(WorldAccess.RestModeKey, "") != "") Wake(); else idleSince = Time.time; return; }
            if (dancing) {
                if (Time.time >= danceUntil) Ground();
                else data.Set(WorldAccess.StatusKey, "Taking a little dance break; watching for work");
                return;
            }
            if (canDance && SettlerFunRules.DanceDue(worker.CanRest, active && (anchored || !seat), pending, dancing, Time.time, nextDance)) {
                Wake(); active = dancing = true; danceUntil = Time.time + Random.Range(6f, 10f); nextDance = Time.time + Random.Range(70f, 150f);
                data.Set(WorldAccess.RestModeKey, "dance"); data.Set(WorldAccess.RestAnimationKey, "emote_dance");
                data.Set(WorldAccess.StatusKey, "Taking a little dance break; watching for work"); ApplyAnimation("emote_dance"); return;
            }
            if (active) data.Set(WorldAccess.StatusKey, (anchored ? "Resting in a seat" : seat ? "Walking to a seat" : "Resting on the ground") + " • " + worker.RestContext);
            if (Time.time - idleSince < 3f || pending) return;
            if (seat) {
                if (SeatReservations.PlayerNearby(seat.m_attachPoint.position) || SeatReservations.Busy(SeatReservations.Key(seat), worker.Id)) { Ground(); return; }
                if (Time.time >= nextHeartbeat) { Claim(seat, true); return; }
                if (!anchored && Time.time - walkStarted > 30f) { Ground(); return; }
            } else if (anchored || data.GetString(WorldAccess.RestSeatKey, "") != "") { Ground(); return; }
            if (Time.time < nextSearch || seat) return;
            nextSearch = Time.time + 15f;
            var config = worker.GetConfig();
            if (config.HasHome) foreach (var candidate in UnityEngine.Object.FindObjectsByType<Chair>(FindObjectsSortMode.None)
                .Where(c => c && c.isActiveAndEnabled && !c.m_inShip && !c.GetComponentInParent<Ship>() && c.m_attachPoint && Vector3.Distance(c.transform.position, WorldAccess.Home(config)) <= config.WorkRadius)
                .OrderBy(c => Vector3.Distance(transform.position, c.transform.position))) {
                var key = SeatReservations.Key(candidate);
                if (key == "" || SeatReservations.PlayerNearby(candidate.m_attachPoint.position) || SeatReservations.Busy(key, worker.Id)) continue;
                float until; if (deniedSeats.TryGetValue(key, out until) && Time.time < until) continue;
                if (!WorldAccess.TryApproach(worker, candidate.m_attachPoint.position, out approach)) continue;
                Claim(candidate, false); return;
            }
            if (!active) Ground();
        }
        private void Claim(Chair candidate, bool heartbeat)
        {
            pending = true; var token = epoch; var key = SeatReservations.Key(candidate);
            QuartermasterNetwork.Request(new QuartermasterMessage { Kind = "seatclaim", Npc = worker.Id, Chest = key }, reply => {
                if (!this || token != epoch || !worker.IsOwner) return;
                pending = false;
                if (reply.Error != null || !candidate || !worker.CanRest) {
                    deniedSeats[key] = Time.time + 30f;
                    if (!worker.CanRest) { Wake(); return; }
                    Ground(); nextSearch = Time.time + 1f; idleSince = Time.time - 3f; return;
                }
                if (!heartbeat) {
                    ApplyAnimation(""); RestorePhysics(); seat = candidate; active = true; walkStarted = Time.time;
                    view.GetZDO().Set(WorldAccess.RestSeatKey, key); view.GetZDO().Set(WorldAccess.RestModeKey, "walking");
                    view.GetZDO().Set(WorldAccess.RestAnimationKey, "");
                    view.GetZDO().Set(WorldAccess.StatusKey, "Idle: walking to a seat");
                }
                nextHeartbeat = Time.time + 5f;
            });
        }
        private void Ground()
        {
            if (seat) deniedSeats[SeatReservations.Key(seat)] = Time.time + 30f;
            Wake(); active = true; nextSearch = Time.time + 15f;
            view.GetZDO().Set(WorldAccess.RestModeKey, "ground"); view.GetZDO().Set(WorldAccess.RestAnimationKey, "emote_sit");
            view.GetZDO().Set(WorldAccess.StatusKey, "Resting on the ground • " + worker.RestContext); ApplyAnimation("emote_sit");
        }
        internal void MoveAI(float dt)
        {
            if (!worker.CanRest) { Wake(); return; }
            if (!seat || anchored) { body.SetMoveDir(Vector3.zero); body.SetRun(false); return; }
            if (Vector3.Distance(transform.position, seat.m_attachPoint.position) <= 2.2f) {
                if (SeatReservations.PlayerNearby(seat.m_attachPoint.position)) { Ground(); return; }
                standingPosition = transform.position; standingRotation = transform.rotation;
                view.GetZDO().Set(WorldAccess.RestStandKey, standingPosition);
                view.GetZDO().Set(WorldAccess.RestStandRotationKey, standingRotation.eulerAngles);
                previousGravity = physicsBody && physicsBody.useGravity; anchored = true;
                if (physicsBody) physicsBody.useGravity = false;
                var root = seat.GetComponentInParent<ZNetView>();
                ignored = root ? root.GetComponentsInChildren<Collider>() : new Collider[0];
                foreach (var collider in ignored) if (collider && capsule && collider != capsule) Physics.IgnoreCollision(capsule, collider, true);
                view.GetZDO().Set(WorldAccess.RestModeKey, "seat");
                view.GetZDO().Set(WorldAccess.RestAnimationKey, seat.m_attachAnimation);
                view.GetZDO().Set(WorldAccess.StatusKey, "Resting in a seat • " + worker.RestContext);
                ApplyAnimation(seat.m_attachAnimation); Anchor(); return;
            }
            WorldAccess.Move.Invoke(GetComponent<MonsterAI>(), new object[] { dt, WorldAccess.MovementTarget(worker, approach), 0.2f, false });
        }
        internal void Anchor()
        {
            if (!seat || !seat.m_attachPoint || !worker.IsOwner) return;
            body.SetMoveDir(Vector3.zero); body.SetRun(false);
            transform.SetPositionAndRotation(seat.m_attachPoint.position, seat.m_attachPoint.rotation);
            if (physicsBody) {
                physicsBody.linearVelocity = Vector3.zero; physicsBody.angularVelocity = Vector3.zero;
                physicsBody.position = seat.m_attachPoint.position; physicsBody.rotation = seat.m_attachPoint.rotation;
            }
        }
    }
    [HarmonyPatch(typeof(Character), "UpdateMotion")]
    internal static class RestSeatMotion
    {
        private static bool Prefix(Character __instance)
        { var rest = __instance.GetComponent<IdleRest>(); if (!rest || !rest.Seated) return true; rest.Anchor(); return false; }
    }
}
