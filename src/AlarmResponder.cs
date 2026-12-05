using System;
using System.Linq;
using UnityEngine;

namespace ValheimNpcCompanions
{
    public sealed class AlarmResponder : MonoBehaviour
    {
        internal const string AlarmKey = "npcqm_alarm_control", IgnoreKey = "npcqm_alarm_ignore", FollowKey = "npcqm_alarm_follow", ProblemKey = "npcqm_guard_problem";
        private Quartermaster worker;
        private ZNetView view;
        private float nextCheck;
        private void Awake() { worker = GetComponent<Quartermaster>(); view = GetComponent<ZNetView>(); }
        internal void ManualOverride()
        {
            if (!worker || !worker.IsOwner) return;
            var data = view.GetZDO();
            var tokens = AlarmService.Signals.Select(s => s.Token).Concat(data.GetString(AlarmKey, "").Split('|')).Where(t => t != "").Distinct().OrderBy(t => t);
            data.Set(IgnoreKey, string.Join("|", tokens)); data.Set(AlarmKey, ""); data.Set(FollowKey, 0L); data.Set(ProblemKey, "");
        }
        private void Update()
        {
            if (!worker || !worker.IsOwner || RecruitmentService.IsVisitor(worker) || Time.time < nextCheck ||
                !AlarmRules.SnapshotFresh(AlarmService.ReceivedAt, Time.realtimeSinceStartup)) return;
            nextCheck = Time.time + 0.5f;
            var body = GetComponent<Character>(); if (!body || body.IsDead()) return;
            var config = worker.GetConfig(); var data = view.GetZDO();
            var ignored = data.GetString(IgnoreKey, "").Split('|');
            var signals = AlarmService.Signals.Where(s => Vector3.Distance(s.Position, config.HasHome ? WorldAccess.Home(config) : transform.position) <= config.WorkRadius).ToArray();
            data.Set(IgnoreKey, string.Join("|", ignored.Where(t => signals.Any(s => s.Token == t))));
            var tokens = AlarmRules.ActiveTokens(signals.Select(s => s.Token), ignored);
            var controlled = data.GetString(AlarmKey, "") != "";
            if (tokens == "") {
                if (controlled && !worker.TransferPending && !QuartermasterNetwork.IsEditing(worker.Id)) {
                    data.Set(AlarmKey, ""); data.Set(ProblemKey, ""); worker.AlarmChanged(false);
                } else if (!worker.Guarding) data.Set(ProblemKey, "");
                // Keep a disconnected or unloaded follower as a deferred command; resolve their persistent player ID later.
                var follow = data.GetLong(FollowKey, 0L);
                if (!worker.Guarding && follow != 0 && !worker.TransferPending && !QuartermasterNetwork.IsEditing(worker.Id)) {
                    var player = Character.GetAllCharacters().OfType<Player>().FirstOrDefault(p => !p.IsDead() && p.GetPlayerID() == follow);
                    if (player) { GetComponent<MonsterAI>().SetFollowTarget(player.gameObject); data.Set(FollowKey, 0L); }
                }
                return;
            }
            // Explicitly ordered guards already have their own lifetime; a bell must not stand them down.
            if (!controlled && data.GetBool(WorldAccess.GuardKey, false)) return;
            if (!config.HasHome) { data.Set(ProblemKey, "I can't defend a home yet! Set my home near this base."); return; }
            if (worker.TransferPending || QuartermasterNetwork.IsEditing(worker.Id)) {
                data.Set(ProblemKey, "I need a moment! Finish with my inventory or management panel so I can defend."); return;
            }
            if (!controlled) {
                GetComponent<SettlerFun>().Cancel(true);
                var follow = GetComponent<MonsterAI>().GetFollowTarget(); var player = follow ? follow.GetComponent<Player>() : null;
                if (player) data.Set(FollowKey, player.GetPlayerID());
                data.Set(AlarmKey, tokens); worker.AlarmChanged(true);
            } else data.Set(AlarmKey, tokens);
        }
    }
}
