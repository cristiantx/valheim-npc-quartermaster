using System;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
namespace ValheimNpcCompanions
{
    internal sealed class SettlerAct
    {
        public string Id, Emote = "", Phrase = "";
        public long Target, PreviousFollow;
        public bool PreviousSorting, Said;
        public int PauseRevision;
        public double Until, EmoteUntil;
    }
    internal sealed class SettlerLine { public string Id, Text; public double Until; }
    public sealed class SettlerFun : MonoBehaviour
    {
        internal const string StateKey = "npcqm_fun_act_v1", SpeechKey = "npcqm_fun_speech_v1", OperationKey = "npcqm_fun_operation_v1";
        private Quartermaster worker; private ZNetView view; private MonsterAI ai; private Humanoid body; private Animator animator;
        private string cachedState, seenLine = "", appliedEmote = "";
        private SettlerAct cachedAct;
        private float nextOwnerCheck;
        private static double Now { get { return ZNet.instance ? ZNet.instance.GetTimeSeconds() : 0; } }
        private void Awake() { worker = GetComponent<Quartermaster>(); view = GetComponent<ZNetView>(); ai = GetComponent<MonsterAI>(); body = GetComponent<Humanoid>(); animator = GetComponentInChildren<Animator>(); }
        internal bool Active { get { return view && view.IsValid() && view.GetZDO().GetString(StateKey, "") != ""; } }
        private SettlerAct State()
        {
            var json = view.GetZDO().GetString(StateKey, "");
            if (json != cachedState) { cachedState = json; cachedAct = json == "" ? null : JsonConvert.DeserializeObject<SettlerAct>(json); }
            return cachedAct;
        }
        private void Save(SettlerAct act) { view.GetZDO().Set(StateKey, JsonConvert.SerializeObject(act)); }
        private static Player PlayerById(long id)
        { return id == 0 ? null : Player.GetAllPlayers().FirstOrDefault(p => p && !p.IsDead() && p.GetPlayerID() == id); }
        internal string ApplyOrder(QuartermasterMessage message)
        {
            if (!worker.IsOwner || body.IsDead()) return "Settler unavailable.";
            if (view.GetZDO().GetString(OperationKey, "") == message.Request) return null;
            if (Now > message.SourceDeadline) return "That act request expired. Try again.";
            if (worker.TransferPending || QuartermasterNetwork.IsEditing(worker.Id) || worker.Guarding || RecruitmentService.IsVisitor(worker)) return "Finish the current work or defense before starting an act.";
            if (worker.GetConfig().Revision != message.Revision) return "Settler settings changed. Retry the act.";
            var action = message.Data;
            if (!SettlerFunRules.ValidAction(action)) return "Unknown act.";
            if ((action == "follow" || action == "say") && !SettlerFunRules.ValidPhrase(message.Name)) return "Enter a plain-text phrase of 1–120 characters.";
            var player = action == "follow" ? PlayerById(message.Player) : null;
            if (action == "follow" && !player) return "That player is no longer nearby or connected.";
            if ((action == "dance" || action == "cheer") && !SettlerAnimations.CanPlay(animator, "emote_" + action)) return "This appearance does not have that animation.";
            if (action == "stop") {
                if (!worker.GetConfig().HasHome) return "Set a home before resuming storage.";
                Cancel(false);
                worker.ResumeAfterAct(true);
            }
            else if (action == "say") Speak(message.Name.Trim());
            else {
                var act = State();
                if (act == null) {
                    var config = worker.GetConfig(); var follow = ai.GetFollowTarget(); var following = follow ? follow.GetComponent<Player>() : null;
                    act = new SettlerAct { Id = message.Request, PreviousSorting = config.Enabled, PreviousFollow = following ? following.GetPlayerID() : view.GetZDO().GetLong(AlarmResponder.FollowKey, 0L) };
                    worker.PauseForFollow(false); act.PauseRevision = worker.GetConfig().Revision;
                }
                GetComponent<IdleRest>().Wake();
                if (action == "follow") {
                    act.Target = message.Player; act.Phrase = message.Name.Trim(); act.Said = false; act.Until = Now + SettlerFunRules.Duration(action);
                    act.Emote = ""; act.EmoteUntil = 0; ai.SetFollowTarget(player.gameObject);
                } else {
                    act.Emote = action; act.EmoteUntil = Now + SettlerFunRules.Duration(action);
                    if (act.Target == 0) act.Until = act.EmoteUntil;
                }
                Save(act);
            }
            view.GetZDO().Set(OperationKey, message.Request);
            ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid);
            return null;
        }
        internal void Cancel(bool resume)
        {
            if (!worker || !worker.IsOwner || !view || !view.IsValid()) return;
            var act = State(); if (act == null) return;
            view.GetZDO().Set(StateKey, ""); ApplyEmote("");
            ai.SetFollowTarget(null);
            if (resume) {
                var config = worker.GetConfig();
                if (SettlerFunRules.MayRestore(config.Revision, act.PauseRevision)) {
                    config.Enabled = act.PreviousSorting; config.Revision++;
                    view.GetZDO().Set(WorldAccess.ConfigKey, WorldAccess.SerializeConfig(config));
                    var previous = PlayerById(act.PreviousFollow);
                    if (!config.Enabled && act.PreviousFollow != 0) {
                        if (previous) ai.SetFollowTarget(previous.gameObject);
                        else view.GetZDO().Set(AlarmResponder.FollowKey, act.PreviousFollow);
                    }
                }
                worker.ResumeAfterAct(false);
                if (!config.Enabled) view.GetZDO().Set(WorldAccess.StatusKey, ai.GetFollowTarget() ? "Following previous player" :
                    view.GetZDO().GetLong(AlarmResponder.FollowKey, 0L) != 0 ? "Waiting for previous follow player" : "Paused");
            }
            ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid);
        }
        private void Speak(string text)
        {
            view.GetZDO().Set(SpeechKey, JsonConvert.SerializeObject(new SettlerLine { Id = Guid.NewGuid().ToString("N"), Text = text, Until = Now + 8 }));
            ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid);
        }
        private void ApplyEmote(string emote)
        {
            if (appliedEmote == emote || !animator) return;
            if (appliedEmote == "dance" && (!view || !view.IsValid() || view.GetZDO().GetString(WorldAccess.RestAnimationKey, "") != "emote_dance")) SettlerAnimations.Stop(animator, view, "emote_dance");
            if (appliedEmote != "" && (!view || !view.IsValid() || view.GetZDO().GetString(WorldAccess.RestAnimationKey, "") == "")) animator.SetTrigger("emote_stop");
            appliedEmote = emote;
            if (emote != "") {
                animator.ResetTrigger("emote_stop");
                SettlerAnimations.Start(animator, view, "emote_" + emote);
            }
        }
        private void Update()
        {
            if (!view || !view.IsValid()) return;
            var speech = view.GetZDO().GetString(SpeechKey, "");
            if (speech != "" && speech != seenLine && Chat.instance && Player.m_localPlayer) {
                seenLine = speech; var line = JsonConvert.DeserializeObject<SettlerLine>(speech);
                if (line != null && line.Until > Now && SettlerFunRules.ValidPhrase(line.Text) && Vector3.Distance(transform.position, Player.m_localPlayer.transform.position) <= 30)
                    Chat.instance.SetNpcText(gameObject, Vector3.up * 2.1f, 30, 8, worker.DisplayName, line.Text, false);
            }
            var act = State(); var emote = act != null && act.EmoteUntil > Now ? act.Emote : "";
            ApplyEmote(emote);
            if (!worker.IsOwner || act == null || Time.time < nextOwnerCheck) return;
            nextOwnerCheck = Time.time + .25f;
            if (QuartermasterNetwork.IsEditing(worker.Id) || worker.TransferPending) return;
            if (body.IsDead() || body.GetHealth() <= 0 || worker.Guarding || ai.GetTargetCreature() || Now >= act.Until) { Cancel(true); return; }
            if (act.Target != 0) {
                var target = PlayerById(act.Target);
                if (!target) { Cancel(true); return; }
                if (ai.GetFollowTarget() != target.gameObject) ai.SetFollowTarget(target.gameObject);
                if (!act.Said && Vector3.Distance(transform.position, target.transform.position) <= 4) { act.Said = true; Save(act); Speak(act.Phrase); }
            }
            view.GetZDO().Set(WorldAccess.StatusKey, emote != "" ? "Celebrating" : "Following a new friend");
        }
        internal bool Performing { get { var act = view && view.IsValid() ? State() : null; return act != null && act.Emote != "" && act.EmoteUntil > Now; } }
        internal bool DanceActive { get { var act = view && view.IsValid() ? State() : null; return act != null && act.Emote == "dance" && act.EmoteUntil > Now; } }
        internal void HoldStill() { body.SetMoveDir(Vector3.zero); body.SetRun(false); }
    }
}
