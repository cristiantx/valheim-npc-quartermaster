using UnityEngine;

namespace ValheimNpcCompanions
{
    public sealed class RecruitmentVisitor : MonoBehaviour
    {
        internal const string VisitorKey = "npcqm_is_visitor", BoardKey = "npcqm_visitor_board", SponsorKey = "npcqm_visitor_sponsor";
        internal const string ExpiryKey = "npcqm_visitor_expiry", LeavingKey = "npcqm_visitor_leaving", OriginKey = "npcqm_visitor_origin", ApproachKey = "npcqm_visitor_approach";
        internal const string CancelledKey = "npcqm_visitor_cancelled_welcomes";
        private Quartermaster worker;
        private Humanoid body;
        private MonsterAI ai;
        private ZNetView view;
        private Vector3 lastPosition;
        private float lastProgress;
        private bool wasLeaving;
        private void Awake() { worker = GetComponent<Quartermaster>(); body = GetComponent<Humanoid>(); ai = GetComponent<MonsterAI>(); view = GetComponent<ZNetView>(); lastPosition = transform.position; lastProgress = Time.time; }
        internal void MoveAI(float dt)
        {
            if (!worker.IsOwner || !RecruitmentService.IsVisitor(worker)) return;
            var data = view.GetZDO(); var leaving = data.GetBool(LeavingKey, false);
            if (leaving != wasLeaving) { wasLeaving = leaving; lastPosition = transform.position; lastProgress = Time.time; }
            ai.SetFollowTarget(null); NativeGuardAI.SetTarget(ai, null); NativeGuardAI.SetAlerted(ai, false);
            body.SetRun(false);
            var destination = data.GetVec3(leaving ? OriginKey : ApproachKey, transform.position);
            if (Vector3.Distance(transform.position, destination) <= 1.7f) {
                body.SetMoveDir(Vector3.zero); data.Set(WorldAccess.StatusKey, leaving ? "Leaving the settlement" : "Traveller: waiting for an invitation"); return;
            }
            if (Vector3.Distance(transform.position, lastPosition) > .5f) { lastPosition = transform.position; lastProgress = Time.time; }
            if (Time.time - lastProgress > 30f) {
                body.SetMoveDir(Vector3.zero); data.Set(WorldAccess.StatusKey, leaving ? "Traveller: departing" : "Traveller waiting outside: clear a path or speak to me"); return;
            }
            data.Set(WorldAccess.StatusKey, leaving ? "Traveller: heading back to the road" : "Traveller: approaching the noticeboard");
            WorldAccess.Move.Invoke(ai, new object[] { dt, WorldAccess.MovementTarget(worker, destination), 1f, false });
        }
    }
}
