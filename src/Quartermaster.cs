using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace ValheimNpcCompanions
{
    public sealed partial class Quartermaster : MonoBehaviour
    {
        private ZNetView view;
        private Humanoid humanoid;
        private MonsterAI ai;
        private string editToken;
        private QuartermasterConfig editConfig;
        private Dictionary<string, ChestRule> editChestRules;
        private float keepalive, nextScan, movementStart, lastProgress;
        private Vector3 lastMovementPosition;
        private float nextPathDiagnostic;
        private float scanPhase;
        private string readConfigJson;
        private QuartermasterConfig readConfig;
        private QuartermasterConfig ReadConfig()
        {
            var json = view && view.IsValid() ? view.GetZDO().GetString(WorldAccess.ConfigKey, "") : "";
            if (readConfig == null || json != readConfigJson) {
                readConfigJson = json;
                readConfig = string.IsNullOrEmpty(json) ? new QuartermasterConfig() : JsonConvert.DeserializeObject<QuartermasterConfig>(json) ?? new QuartermasterConfig();
            }
            return readConfig; // Internal read-only snapshot; GetConfig still returns fresh editable data.
        }
        private string jobChest, jobPrefab;
        private Vector3 jobApproach;
        private int jobCount;
        private bool depositing, pending, moving, recovering, stacking;
        private QuartermasterMessage grant;
        private TransferJournal journal;
        private float grantExpires;
        private bool wasOwner;
        private int networkGeneration = -1;
        private bool wasEditing;
        private bool idleForRest;
        private bool returningHome;
        private bool scanWaitingForChest;
        private bool scanCheckingRoutes;
        private float nextDoorRepath;
        private readonly RouteRetryGate routeRetries = new RouteRetryGate();
        private bool modeObserved, observedEnabled;
        internal string RestContext { get {
            if (!ReadConfig().Enabled) return ReadConfig().Role == SettlerRole.Farmer ? "Farming paused; choose Farming to resume" : "Storage paused; choose Sorting to resume";
            if (ProblemText != "") return "Storage blocked; inspect problems";
            return scanCheckingRoutes ? "Checking walking routes" : scanWaitingForChest ? "Waiting for chest access" : "Watching for work";
        } }
        internal bool CanRest { get { return IsOwner && humanoid.GetHealth() > 0 && !RecruitmentService.IsVisitor(this) && !Guarding && !TransferPending && !moving &&
            !QuartermasterNetwork.IsEditing(Id) && !(GetComponent<SettlerFun>() && GetComponent<SettlerFun>().Active) && !ai.GetFollowTarget() && !ai.GetTargetCreature() && (idleForRest || !ReadConfig().Enabled); } }
        private int workEpoch;
        private readonly HashSet<string> announced = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> blockedRoutes = new HashSet<string>(StringComparer.Ordinal);
        private GameObject highlight;
        private float highlightUntil;
        public string Id { get { return view && view.IsValid() ? WorldAccess.Key(view.GetZDO().m_uid) : ""; } }
        public bool IsOwner { get { return view && view.IsValid() && view.IsOwner(); } }
        public string DisplayName { get { return humanoid ? humanoid.GetHoverName() : "Quartermaster"; } }
        public string StatusText { get { return view && view.IsValid() ? view.GetZDO().GetString(WorldAccess.StatusKey, "Paused") : "Unavailable"; } }
        public string ProblemText { get { return view && view.IsValid() ? view.GetZDO().GetString(WorldAccess.ProblemKey, "") : ""; } }
        public string CargoSummary
        {
            get
            {
                if (!view || !view.IsValid()) return "None";
                var item = Cargo().GetAllItems().FirstOrDefault();
                return item == null ? "None" : WorldAccess.Name(item) + " ×" + item.m_stack;
            }
        }
        internal bool HasJournal { get { return view && view.IsValid() && !string.IsNullOrEmpty(view.GetZDO().GetString(WorldAccess.JournalKey, "")); } }
        internal bool TransferPending { get { return pending || HasJournal; } }
        internal bool Working { get { return IsOwner && ReadConfig().Enabled; } }
        public bool Guarding { get { return view && view.IsValid() && (view.GetZDO().GetBool(WorldAccess.GuardKey, false) || view.GetZDO().GetString(AlarmResponder.AlarmKey, "") != ""); } }
        public void OrderGuard(bool defend, Action<bool, string> callback)
        {
            QuartermasterNetwork.Request(new QuartermasterMessage { Kind = "guardorder", Npc = Id, Data = defend ? "defend" : "continue" },
                reply => callback(reply.Error == null, reply.Error ?? (defend ? "Defending home. Storage paused until Continue." : "Continuing storage work.")));
        }
        internal string ApplyGuardOrder(QuartermasterMessage message)
        {
            if (!IsOwner || TransferPending || QuartermasterNetwork.IsEditing(Id)) return "Settler is busy. Try the order again shortly.";
            var config = GetConfig();
            if (config.Revision != message.Revision) return "Settings changed. Please repeat the order.";
            var defend = message.Data == "defend";
            if (defend && !config.HasHome) return "Set a home position first.";
            GetComponent<IdleRest>().Wake(); idleForRest = false;
            var defender = GetComponent<HomeDefender>();
            if (!defender) return "Guard component unavailable.";
            if (defend && !GetComponent<NpcEquipment>().EquipCombatGear()) return "Equipment is incompatible or broken. Give this settler usable melee equipment.";
            GetComponent<SettlerFun>().Cancel(false);
            GetComponent<AlarmResponder>().ManualOverride();
            config.Enabled = !defend; config.Revision++;
            view.GetZDO().Set(WorldAccess.ConfigKey, WorldAccess.SerializeConfig(config));
            view.GetZDO().Set(WorldAccess.OwnerKey, message.Player);
            view.GetZDO().Set(WorldAccess.GuardWeaponKey, message.Name ?? "Club");
            view.GetZDO().Set(WorldAccess.GuardQualityKey, message.Height);
            view.GetZDO().Set(WorldAccess.GuardKey, defend);
            ClearSavedFollow();
            moving = returningHome = false; farmApproach = null; jobChest = null; nextScan = 0;
            ai.SetFollowTarget(null); NativeGuardAI.SetTarget(ai, null); NativeGuardAI.SetAlerted(ai, false);
            if (defend) NativeGuardAI.SetPatrolPoint(ai, WorldAccess.Home(config));
            else { defender.StopGuarding(); ai.ResetPatrolPoint(); }
            SetStatus(defend ? "On guard: storage paused until Continue" : "Scanning");
            ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid);
            return null;
        }
        internal void AlarmChanged(bool defend)
        {
            GetComponent<IdleRest>().Wake(); idleForRest = false;
            moving = returningHome = false; farmApproach = null; jobChest = null; nextScan = 0;
            ai.SetFollowTarget(null); NativeGuardAI.SetTarget(ai, null); NativeGuardAI.SetAlerted(ai, false);
            if (defend) NativeGuardAI.SetPatrolPoint(ai, WorldAccess.Home(GetConfig()));
            else { GetComponent<HomeDefender>().StopGuarding(); ai.ResetPatrolPoint(); }
            SetStatus(defend ? "Alarm: defending home" : GetConfig().Enabled ? "Scanning" : "Paused");
            ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid);
        }
        private void Awake()
        {
            view = GetComponent<ZNetView>(); humanoid = GetComponent<Humanoid>(); ai = GetComponent<MonsterAI>();
            scanPhase = ((uint)GetInstanceID() % 17) * .025f;
            if (humanoid) humanoid.m_onDeath += DropCargo;
        }
        private void OnDestroy()
        {
            if (highlight) Destroy(highlight);
            if (humanoid) humanoid.m_onDeath -= DropCargo;
        }
        public QuartermasterConfig GetConfig() { return WorldAccess.Config(view && view.IsValid() ? view.GetZDO() : null); }
        private Inventory Cargo()
        { return WorldAccess.Inventory(view.GetZDO().GetString(WorldAccess.CargoKey, ""), 4, 1); }
        private void SetCargo(string snapshot) { GetComponent<NpcEquipment>().ApplyCargo(snapshot); }
        internal void CargoEdited()
        {
            if (!IsOwner || TransferPending) return;
            if (TransferRecovery.IsEmptySnapshot(view.GetZDO().GetString(WorldAccess.CargoKey, "")))
                view.GetZDO().Set(HarvestCargoKey, 0);
            workEpoch++; moving = returningHome = false; farmApproach = null; jobChest = null; jobPrefab = null; nextScan = 0;
            SetStatus("Cargo changed; ready to rescan");
        }
        internal void ResumeAfterAct(bool startSorting)
        {
            if (!IsOwner || TransferPending || QuartermasterNetwork.IsEditing(Id)) return;
            var config = GetConfig();
            if (startSorting) {
                config.Enabled = true; config.Revision++;
                view.GetZDO().Set(WorldAccess.ConfigKey, WorldAccess.SerializeConfig(config));
                view.GetZDO().Set(AlarmResponder.FollowKey, 0L);
            }
            workEpoch++; moving = returningHome = false; jobChest = jobPrefab = null;
            nextScan = 0; idleForRest = false; blockedRoutes.Clear(); routeRetries.Clear();
            GetComponent<IdleRest>().Wake();
            if (config.Enabled) {
                ClearSavedFollow(); ai.SetFollowTarget(null); ai.ResetPatrolPoint();
                NativeGuardAI.ResetLoadedCreatureState(ai);
                if (SettlerFunRules.ReturnHome(config.HasHome, Vector3.Distance(transform.position, WorldAccess.Home(config)))) BeginReturnHome(config);
                else SetStatus("Scanning");
            }
            ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid);
        }
        private void BeginReturnHome(QuartermasterConfig config)
        {
            GetComponent<IdleRest>().Wake(); idleForRest = false;
            if (!WorldAccess.TryApproach(this, WorldAccess.Home(config), out jobApproach) && !GetComponent<SettlerDoors>().TryDoorWaypoint(transform.position, WorldAccess.Home(config), out jobApproach)) {
                var confirmed = routeRetries.Failed("home", Time.time);
                SetStatus(confirmed ? "Can't reach home to resume storage; retrying" : "Checking route home; retrying");
                nextScan = Time.time + (confirmed ? 5f : 2f); return;
            }
            routeRetries.Resolved("home");
            returningHome = moving = true; lastMovementPosition = transform.position; lastProgress = movementStart = Time.time;
            SetStatus("Returning home to resume storage");
        }
        public List<ChestOption> NearbyChests(QuartermasterConfig staged = null)
        {
            var config = staged ?? GetConfig();
            var home = config.HasHome ? WorldAccess.Home(config) : transform.position;
            var player = Player.m_localPlayer ? Player.m_localPlayer.GetPlayerID() : 0;
            var options = new Dictionary<string, ChestOption>(StringComparer.Ordinal);
            foreach (var chest in WorldAccess.LoadedContainers())
            {
                if (!chest) continue;
                var distance = Vector3.Distance(home, chest.transform.position);
                if (distance > config.WorkRadius) continue;
                var id = WorldAccess.Key(chest); if (id == "") continue;
                var assignment = config.Chests.FirstOrDefault(c => c.Id == id);
                string reason; WorldAccess.Eligible(chest, player, out reason);
                var data = WorldAccess.View(chest).GetZDO();
                if (WorldAccess.AssignmentOwners(id).Any(other => other != Id)) reason = "Assigned to another sorter";
                if (reason != "" && assignment == null) continue;
                var chestName = ChestNameRules.Display(WorldAccess.ChestName(id), WorldAccess.HasExplicitChestName(id), assignment == null ? "" : assignment.Label,
                    Localization.instance == null ? chest.m_name : Localization.instance.Localize(chest.m_name));
                if (WorldAccess.SharedSource(id)) chestName = (chestName != "" ? chestName : "Chest") + " • Shared source";
                options[id] = new ChestOption { Id = id, Label = chestName != "" ? chestName : assignment != null && assignment.Label != "" ? assignment.Label :
                    (Localization.instance == null ? chest.m_name : Localization.instance.Localize(chest.m_name)),
                    Distance = distance, Assigned = assignment != null, Reason = reason };
            }
            foreach (var assigned in config.Chests)
                if (!options.ContainsKey(assigned.Id)) options[assigned.Id] = new ChestOption { Id = assigned.Id, Label = ChestLabel(assigned.Id),
                    Assigned = true, Reason = "Unavailable or outside work area", Distance = float.PositiveInfinity };
            return options.Values.OrderBy(c => c.Distance).ThenBy(c => c.Id, StringComparer.Ordinal).ToList();
        }
        public void BeginEdit(Action<bool, string> callback, string chest = null)
        {
            editConfig = null; editChestRules = null;
            if (Id == "") { callback(false, "Settler unavailable."); return; }
            var token = System.Guid.NewGuid().ToString("N"); editToken = token;
            QuartermasterNetwork.Request(new QuartermasterMessage { Kind = "edit", Npc = Id, Chest = chest, Token = token }, reply =>
            {
                if (!this || editToken != token)
                { QuartermasterNetwork.Send(WorldAccess.Server, new QuartermasterMessage { Kind = "release", Npc = reply.Npc, Token = token }); callback(false, "Editing request cancelled."); return; }
                if (reply.Error != null) { editToken = null; callback(false, reply.Error); return; }
                try {
                    if (string.IsNullOrEmpty(reply.Config) || string.IsNullOrEmpty(reply.Data)) throw new InvalidOperationException("Host editor snapshot is missing.");
                    var config = JsonConvert.DeserializeObject<QuartermasterConfig>(reply.Config);
                    var rules = JsonConvert.DeserializeObject<Dictionary<string, ChestRule>>(reply.Data);
                    if (config == null || config.Chests == null || rules == null || rules.Any(pair => pair.Value == null))
                        throw new InvalidOperationException("Host editor snapshot is invalid.");
                    editConfig = WorldAccess.Copy(config);
                    editChestRules = rules.ToDictionary(pair => pair.Key, pair => ChestRulePersistence.Copy(pair.Value, pair.Key), StringComparer.Ordinal);
                } catch (Exception ex) {
                    ReleaseEdit(); callback(false, "Cannot read the host's editing snapshot. Reopen the panel. " + ex.Message); return;
                }
                keepalive = Time.realtimeSinceStartup + 5f;
                callback(true, "");
            });
        }
        public QuartermasterConfig ReadEditConfig()
        {
            if (editConfig == null) throw new InvalidOperationException("No authoritative editing snapshot. Reopen the panel.");
            return WorldAccess.Copy(editConfig);
        }
        public ChestRule ReadEditChestRule(string id)
        {
            ChestRule rule;
            return editChestRules != null && id != null && editChestRules.TryGetValue(id, out rule) ? ChestRulePersistence.Copy(rule, id) : null;
        }
        public void CommitEdit(QuartermasterConfig config, string name, Action<bool, string> callback, IEnumerable<string> editedRules = null)
        {
            QuartermasterNetwork.Request(new QuartermasterMessage { Kind = "config", Npc = Id, Token = editToken,
                Config = JsonConvert.SerializeObject(config), Name = name,
                EditedRules = JsonConvert.SerializeObject((editedRules ?? Enumerable.Empty<string>()).Distinct(StringComparer.Ordinal).ToArray()) },
                reply => callback(reply.Error == null, reply.Error ?? ""));
        }
        public void ReleaseEdit()
        {
            editConfig = null; editChestRules = null;
            if (string.IsNullOrEmpty(editToken)) return;
            QuartermasterNetwork.Send(WorldAccess.Server, new QuartermasterMessage { Kind = "release", Npc = Id, Token = editToken });
            editToken = null;
        }
        internal void ApplyConfiguration(string config, string name, bool rename = true, long owner = 0)
        {
            GetComponent<SettlerFun>().Cancel(false);
            view.GetZDO().Set(AlarmResponder.FollowKey, 0L);
            GetComponent<IdleRest>().Wake(); idleForRest = false;
            view.GetZDO().Set(WorldAccess.ConfigKey, config);
            ClearSavedFollow();
            WorldAccess.InvalidateAssignments();
            routeRetries.Clear(); scanCheckingRoutes = false;
            if (owner != 0 && view.GetZDO().GetLong(WorldAccess.OwnerKey, 0L) == 0) view.GetZDO().Set(WorldAccess.OwnerKey, owner);
            if (rename) GetComponent<Tameable>().SetText(name);
            ai.SetFollowTarget(null);
            if (Guarding) NativeGuardAI.SetPatrolPoint(ai, WorldAccess.Home(GetConfig())); else ai.ResetPatrolPoint();
            moving = returningHome = false; farmApproach = null; nextScan = 0; jobChest = null;
            SetStatus(Guarding ? "On guard: storage paused until Continue" : GetConfig().Enabled ? "Scanning" : "Paused");
            ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid);
        }
        internal void RemoveMissingChests(int revision, HashSet<string> missing)
        {
            if (!IsOwner || TransferPending || QuartermasterNetwork.IsEditing(Id) || GetComponent<SettlerFun>().Active) return;
            var config = GetConfig();
            if (config.Revision != revision || !ChestAssignments.RemoveMissing(config, missing)) return;
            view.GetZDO().Set(WorldAccess.ConfigKey, WorldAccess.SerializeConfig(config));
            blockedRoutes.RemoveWhere(id => missing.Contains(id));
            if (jobChest != null && missing.Contains(jobChest)) { moving = false; jobChest = null; }
            nextScan = 0;
            SetProblems(new string[0]);
            if (config.Enabled) SetStatus("Scanning");
            // No inventory, cargo, home, following, or enabled-state changes.
            ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid);
        }
        public void HighlightChest(string id)
        {
            if (highlight) Destroy(highlight);
            var chest = WorldAccess.Chest(id); if (!chest) return;
            highlight = new GameObject("Quartermaster chest selection");
            var line = highlight.AddComponent<LineRenderer>();
            line.material = new Material(Shader.Find("Sprites/Default"));
            line.startColor = line.endColor = new Color(1f, 0.7f, 0.15f, 1f);
            line.startWidth = line.endWidth = 0.06f; line.positionCount = 5;
            var p = chest.transform.position + Vector3.up * 0.3f;
            line.SetPositions(new[] { p + new Vector3(-0.8f, 0,-0.6f), p + new Vector3(0.8f,0,-0.6f),
                p + new Vector3(0.8f,0,0.6f), p + new Vector3(-0.8f,0,0.6f), p + new Vector3(-0.8f,0,-0.6f) });
            highlightUntil = Time.realtimeSinceStartup + 4f;
        }
        private void Update()
        {
            if (!view || !view.IsValid()) return;
            if (RecruitmentService.IsVisitor(this)) return;
            if (highlight && Time.realtimeSinceStartup > highlightUntil) Destroy(highlight);
            if (editToken != null && Time.realtimeSinceStartup >= keepalive)
            { keepalive = Time.realtimeSinceStartup + 5f; QuartermasterNetwork.Send(WorldAccess.Server, new QuartermasterMessage { Kind = "keepalive", Npc = Id, Token = editToken }); }
            if (SettlerLifecycleRules.ResetWork(wasOwner, IsOwner, networkGeneration, QuartermasterNetwork.Generation))
            {
                networkGeneration = QuartermasterNetwork.Generation;
                wasOwner = IsOwner; workEpoch++;
                var defender = GetComponent<HomeDefender>(); if (defender) defender.OwnershipChanged(IsOwner);
                var rest = GetComponent<IdleRest>(); if (rest) rest.OwnershipChanged();
                moving = returningHome = pending = recovering = false; farmApproach = null;
                grant = null; journal = null; jobChest = null; jobPrefab = null;
                nextScan = Time.time + scanPhase; announced.Clear(); blockedRoutes.Clear(); routeRetries.Clear(); scanCheckingRoutes = false; wasEditing = idleForRest = false;
                if (IsOwner) {
                    NativeGuardAI.ResetLoadedCreatureState(ai);
                    if (ReadConfig().Enabled) { ClearSavedFollow(); ai.SetFollowTarget(null); ai.ResetPatrolPoint(); }
                }
            }
            if (!IsOwner) return;
            if (humanoid.GetHealth() <= 0) return;
            var enabledNow = ReadConfig().Enabled;
            if (!modeObserved || enabledNow != observedEnabled) {
                modeObserved = true; observedEnabled = enabledNow;
                Plugin.Log.LogInfo("Settler '" + DisplayName + "' storage " + (enabledNow ? "enabled" : "paused") +
                    "; revision=" + ReadConfig().Revision + "; guarding=" + Guarding + "; editing=" + QuartermasterNetwork.IsEditing(Id) + "; transfer=" + TransferPending);
            }
            try
            {
                if (!GetComponent<NpcEquipment>().EnsureLayout()) { SetStatus("Inventory upgrade pending; items retained"); return; }
                if (grant != null)
                {
                    var chest = WorldAccess.Chest(grant.Chest);
                    if (chest && WorldAccess.View(chest).IsOwner()) { var ready = grant; grant = null; ExecuteTransfer(ready, chest); }
                    else if (Time.realtimeSinceStartup > grantExpires) { grant = null; pending = false; SetStatus("Waiting for chest ownership"); nextScan = Time.time + 5f + scanPhase; }
                    return;
                }
                if (pending) { SetStatus(HasJournal ? "Waiting for safe transfer confirmation" : "Waiting for chest access"); return; }
                if (QuartermasterNetwork.IsEditing(Id))
                {
                    if (!wasEditing) { routeRetries.Clear(); scanCheckingRoutes = false; }
                    wasEditing = true; lastMovementPosition = transform.position; lastProgress = movementStart = Time.time;
                    SetStatus("Paused for management"); return;
                }
                if (wasEditing)
                { wasEditing = false; SetStatus(ReadConfig().Enabled ? (moving ? "Resuming delivery" : "Scanning") : "Paused"); }
                if (HasJournal)
                {
                    if (Time.time < nextScan) return;
                    journal = JsonConvert.DeserializeObject<TransferJournal>(view.GetZDO().GetString(WorldAccess.JournalKey, ""));
                    if (HasFinalizedReceipt(journal)) { pending = true; FinalizeTransfer(journal, workEpoch); return; }
                    if (!WorldAccess.IsPersistentKey(journal.Npc) || !WorldAccess.IsPersistentKey(journal.Chest)) {
                        SetStatus("Paused: legacy transfer needs recovery; cargo retained"); nextScan = Time.time + 5f + scanPhase; return;
                    }
                    var recoveryChest = WorldAccess.Data(journal.Chest);
                    if (recoveryChest != null && TransferProtocolRules.CommitPair(journal.Id, view.GetZDO().GetString(WorldAccess.CommitKey, ""), recoveryChest.GetString(WorldAccess.CommitKey, "")))
                    { pending = true; FinalizeTransfer(journal, workEpoch); return; }
                    recovering = true; Acquire(journal.Chest, journal.Id); return;
                }
                if (Guarding || !ReadConfig().Enabled) { moving = returningHome = false; farmApproach = null; return; }
                if (returningHome) {
                    var distance = Vector3.Distance(transform.position, WorldAccess.Home(ReadConfig()));
                    if (distance <= 2.2f) { returningHome = moving = false; nextScan = 0; SetStatus("Scanning"); }
                    else {
                        RepathAfterDoor(WorldAccess.Home(ReadConfig()));
                        if (Vector3.Distance(transform.position, lastMovementPosition) > .25f) { lastMovementPosition = transform.position; lastProgress = Time.time; }
                        DiagnosePathStall(WorldAccess.Home(ReadConfig()));
                        if (Time.time - lastProgress > 30f || Time.time - movementStart > 120f) {
                            returningHome = moving = false; nextScan = Time.time + 5f; SetStatus("Can't reach home to resume storage; retrying");
                        }
                        return;
                    }
                }
                if (moving)
                {
                    var chest = WorldAccess.Chest(jobChest);
                    if (!chest) { moving = false; nextScan = Time.time + 5f + scanPhase; SetStatus("Chest unavailable"); return; }
                    var distance = Vector3.Distance(transform.position, chest.transform.position);
                    if (ChestReachRules.InReach(distance))
                    {
                        blockedRoutes.Remove(jobChest);
                        moving = false;
                        SetStatus(stacking ? "Stacking items in " + ChestLabel(jobChest) :
                            returningCargo ? "Returning cargo" : depositing ? "Depositing" : "Picking up");
                        Acquire(jobChest, System.Guid.NewGuid().ToString("N"));
                        return;
                    }
                    RepathAfterDoor(chest.transform.position, chest);
                    if (Vector3.Distance(transform.position, lastMovementPosition) > .25f) { lastMovementPosition = transform.position; lastProgress = Time.time; }
                    DiagnosePathStall(chest.transform.position);
                    if (Time.time - lastProgress > 30f || Time.time - movementStart > 120f)
                    { blockedRoutes.Add(jobChest); moving = false; nextScan = Time.time + 5f + scanPhase; SetProblems(new string[0]); SetStatus("Blocked: route unavailable"); }
                    return;
                }
                if (Time.time >= nextScan) { nextScan = Time.time + 2f; Scan(); }
            }
            catch (Exception exception)
            { pending = moving = returningHome = false; farmApproach = null; nextScan = Time.time + 5f + scanPhase; SetStatus("Blocked: see mod log"); Plugin.Log.LogError("Quartermaster work: " + exception); }
        }
        internal bool WorkRouteStalled
        {
            get {
                if (!moving && !farmApproach.HasValue) return false;
                var progress = farmApproach.HasValue ? farmProgressAt : lastProgress;
                return Time.time - progress >= 3f && Working && !Guarding;
            }
        }

        internal void MoveAI(float dt)
        {
            if (farmApproach.HasValue && !QuartermasterNetwork.IsEditing(Id))
                WorldAccess.Move.Invoke(ai, new object[] { dt, WorldAccess.MovementTarget(this, farmApproach.Value), .2f, false });
            else if (returningHome && moving && !QuartermasterNetwork.IsEditing(Id))
                WorldAccess.Move.Invoke(ai, new object[] { dt, WorldAccess.MovementTarget(this, jobApproach), .2f, false });
            else if (moving && !QuartermasterNetwork.IsEditing(Id))
            {
                var chest = WorldAccess.Chest(jobChest);
                if (chest) WorldAccess.Move.Invoke(ai, new object[] { dt, WorldAccess.MovementTarget(this, jobApproach), 0.2f, false });
            }
            else {
                var rest = GetComponent<IdleRest>();
                if (rest && rest.ControlsMovement) rest.MoveAI(dt);
                else { humanoid.SetMoveDir(Vector3.zero); humanoid.SetRun(false); }
            }
        }
        private void DiagnosePathStall(Vector3 target)
        {
            if (Time.time - lastProgress < 8f || Time.time < nextPathDiagnostic) return;
            nextPathDiagnostic = Time.time + 15f; SettlerPathCorners.LogStall(this, ai, target);
        }
        private void RepathAfterDoor(Vector3 target, Container chest = null)
        {
            if (Time.time < nextDoorRepath || Vector3.Distance(transform.position, jobApproach) > 1.3f) return;
            nextDoorRepath = Time.time + 2f;
            Vector3 approach;
            var found = chest ? WorldAccess.TryApproach(this, chest, out approach) : WorldAccess.TryApproach(this, target, out approach);
            if (found || GetComponent<SettlerDoors>().TryDoorWaypoint(transform.position, target, out approach)) jobApproach = approach;
        }
        internal void PauseForFollow(bool cancelFun = true)
        {
            if (!IsOwner) return;
            if (cancelFun) GetComponent<SettlerFun>().Cancel(false);
            GetComponent<AlarmResponder>().ManualOverride();
            GetComponent<HomeDefender>().StopGuarding();
            GetComponent<IdleRest>().Wake(); idleForRest = false;
            var config = GetConfig(); config.Enabled = false; config.Revision++;
            view.GetZDO().Set(WorldAccess.ConfigKey, WorldAccess.SerializeConfig(config));
            moving = returningHome = false; SetStatus("Paused");
            ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid);
        }
        internal void ClearSavedFollow()
        {
            if (IsOwner) view.GetZDO().Set(ZDOVars.s_follow, "");
        }
        private string ChestLabel(string id)
        { var name = WorldAccess.ChestName(id); if (name != "") return name;
          if (WorldAccess.HasExplicitChestName(id)) return "chest";
          var rule = GetConfig().Chests.FirstOrDefault(c => c.Id == id); return rule == null || string.IsNullOrEmpty(rule.Label) ? "chest" : rule.Label; }
        private void SetStatus(string text) { if (IsOwner && StatusText != text) view.GetZDO().Set(WorldAccess.StatusKey, text); }
        private void SetProblems(IEnumerable<string> problems, bool complete = true)
        {
            var current = new HashSet<string>(problems, StringComparer.Ordinal);
            var assigned = WorldAccess.Sources(GetConfig());
            blockedRoutes.RemoveWhere(id => !assigned.Any(c => c.Id == id));
            foreach (var route in blockedRoutes) current.Add("Can't reach " + ChestLabel(route));
            var fresh = current.Where(p => !announced.Contains(p)).Take(3).ToArray();
            // A partial scan cannot reset notifications for problems it did not inspect.
            if (complete) announced.IntersectWith(current);
            foreach (var issue in current) announced.Add(issue);
            view.GetZDO().Set(WorldAccess.ProblemKey, string.Join("\n", current.Take(8).ToArray()));
            if (fresh.Length > 0) QuartermasterNetwork.Notice(this, DisplayName + ": " + string.Join("; ", fresh));
        }
        private bool ScanRoute(Container chest, ScanMemo<Container, Vector3?> routes, out Vector3 approach)
        {
            Func<Vector3?> calculate = () => {
                Vector3 point;
                var key = WorldAccess.Key(chest);
                if (WorldAccess.TryApproach(this, chest, out point) || GetComponent<SettlerDoors>().TryDoorWaypoint(transform.position, chest.transform.position, out point)) {
                    routeRetries.Resolved(key); blockedRoutes.Remove(key); return (Vector3?)point;
                }
                routeRetries.Failed(key, Time.time); return null;
            };
            var route = routes == null ? calculate() : routes.Get(chest, calculate);
            approach = route.GetValueOrDefault(); return route.HasValue;
        }
        private enum DestinationWait { None, Route, Busy }

        private List<Container> Destinations(ItemDrop.ItemData item, QuartermasterConfig config, List<string> problems,
            ScanMemo<Container, Vector3?> routes = null, ItemCategory? deliveryCategory = null)
        {
            DestinationWait wait;
            var destinations = FindDestinations(item, config, problems, routes, 1, out wait, deliveryCategory);
            scanCheckingRoutes |= wait == DestinationWait.Route;
            if (wait == DestinationWait.Busy) { scanWaitingForChest = true; SetStatus("Waiting for chest in use"); }
            return destinations;
        }

        private List<Container> FindDestinations(ItemDrop.ItemData item, QuartermasterConfig config, List<string> problems,
            ScanMemo<Container, Vector3?> routes, int minimumCapacity, out DestinationWait wait, ItemCategory? deliveryCategory = null)
        {
            wait = DestinationWait.None;
            var rules = RuleResolver.MatchingDestinations(config.Chests, WorldAccess.ItemPrefab(item), deliveryCategory ?? WorldAccess.Category(item));
            if (rules.Count == 0) return new List<Container>();
            var result = new List<Container>(); var busy = false; var checking = false;
            var failures = new List<string>();
            foreach (var rule in rules.OrderBy(r => { var chest = WorldAccess.Chest(r.Id); return chest ? Vector3.Distance(transform.position, chest.transform.position) : float.MaxValue; }).ThenBy(r => r.Id, StringComparer.Ordinal))
            {
                var chest = WorldAccess.Chest(rule.Id); string reason;
                if (!chest) { failures.Add(ChestLabel(rule.Id) + ": not loaded or destroyed"); continue; }
                if (Vector3.Distance(chest.transform.position, WorldAccess.Home(config)) > config.WorkRadius)
                { failures.Add(ChestLabel(rule.Id) + ": outside " + config.WorkRadius.ToString("0") + " m of home"); continue; }
                if (!WorldAccess.Eligible(chest, config.AccessPlayerId, out reason))
                { failures.Add(ChestLabel(rule.Id) + ": " + reason); continue; }
                if (chest.IsInUse() || QuartermasterNetwork.IsReserved(rule.Id)) { busy = true; continue; }
                WorldAccess.LoadContainer.Invoke(chest, null);
                var capacity = WorldAccess.Capacity(chest.GetInventory(), item);
                if (capacity < minimumCapacity) {
                    failures.Add(ChestLabel(rule.Id) + (minimumCapacity == 1 ? ": full for this item" :
                        " has room for " + capacity + " of " + minimumCapacity + " required"));
                    continue;
                }
                Vector3 approach;
                if (!ScanRoute(chest, routes, out approach)) {
                    if (routeRetries.Confirmed(rule.Id, Time.time)) failures.Add(ChestLabel(rule.Id) + ": no walkable route within reach");
                    else checking = true;
                    continue;
                }
                result.Add(chest);
                break; // Sorted at the winning rule tier: no need to pathfind farther destinations.
            }
            if (result.Count == 0)
            {
                if (checking) wait = DestinationWait.Route;
                else if (busy) wait = DestinationWait.Busy;
                else if (failures.Count > 0) problems.Add(WorldAccess.Name(item) + " — " + string.Join("; ", failures.Take(3).ToArray()));
            }
            return result;
        }
        private void Scan()
        {
            farmApproach = null; idleForRest = false; cargoReturnWait = null; scanWaitingForChest = scanCheckingRoutes = false; routeRetries.Prune(Time.time);
            scanCargoRetry = CargoReturns.Read<CargoRetry>(view.GetZDO(), CargoReturns.RetryKey); returnedIssueAdded = false;
            var config = GetConfig();
            if (!config.HasHome) { SetStatus("Set a home position"); return; }
            var homeDistance = Vector3.Distance(transform.position, WorldAccess.Home(config));
            if (homeDistance > config.WorkRadius || (homeDistance > 5f && config.Chests.Count > 0 &&
                !WorldAccess.Chest(config.SeedChest) && !config.Chests.Any(c => WorldAccess.Chest(c.Id)))) {
                BeginReturnHome(config); return;
            }
            ai.SetFollowTarget(null);
            var problems = new List<string>();
            var routes = new ScanMemo<Container, Vector3?>();
            var cargo = Cargo().GetAllItems().FirstOrDefault();
            if (ScanFarm(config, cargo, routes)) return;
            if (cargo != null)
            {
                var harvestStorage = (HarvestStorage)view.GetZDO().GetInt(HarvestCargoKey, 0);
                var category = FarmHarvestRules.DeliveryCategory(harvestStorage, WorldAccess.Category(cargo));
                // Cargo already picked up must stay visible if its rule is later removed.
                if (RuleResolver.MatchingDestinations(config.Chests, WorldAccess.ItemPrefab(cargo), category).Count == 0)
                {
                    problems.Add("Carrying " + WorldAccess.Name(cargo) + ": assign a destination rule to finish delivery");
                    if (TryReturnCargo(cargo, config, problems, routes)) { SetProblems(problems, false); return; }
                    SetProblems(problems); SetStatus(cargoReturnWait ?? "Blocked: cargo needs a rule"); nextScan = Time.time + 5f + scanPhase; idleForRest = true; return;
                }
                var destinations = Destinations(cargo, config, problems, routes, category);
                if (destinations.Count == 0 && problems.Count > 0 && TryReturnCargo(cargo, config, problems, routes)) { SetProblems(problems, false); return; }
                SetProblems(problems, false);
                if (destinations.Count > 0) Plan(destinations[0], WorldAccess.ItemPrefab(cargo), cargo.m_stack, true, routes);
                else { SetStatus(cargoReturnWait ?? (problems.Count > 0 ? "Blocked: carrying resources" : scanCheckingRoutes ? "Checking destination routes; retrying" : "Waiting for chest in use")); nextScan = Time.time + (scanCheckingRoutes ? 2f : 5f) + scanPhase; idleForRest = true; }
                return;
            }
            Container selected = null, chestToStack = null; ItemDrop.ItemData selectedItem = null; var count = 0;
            foreach (var rule in WorldAccess.Sources(config).OrderBy(r => { var d = WorldAccess.Data(r.Id); return d == null ? float.MaxValue : Vector3.Distance(transform.position, d.GetPosition()); }))
            {
                var chest = WorldAccess.Chest(rule.Id); string reason;
                if (!chest || Vector3.Distance(chest.transform.position, WorldAccess.Home(config)) > config.WorkRadius ||
                    !WorldAccess.Eligible(chest, config.AccessPlayerId, out reason)) { problems.Add("Assigned chest unavailable: " + ChestLabel(rule.Id)); continue; }
                if (chest.IsInUse() || QuartermasterNetwork.IsReserved(rule.Id)) { scanWaitingForChest = true; continue; }
                WorldAccess.LoadContainer.Invoke(chest, null);
                foreach (var item in chest.GetInventory().GetAllItems())
                {
                    if (!RuleResolver.ShouldRelocate(rule, config.Chests, WorldAccess.ItemPrefab(item), WorldAccess.Category(item))) continue;
                    if (SkipReturnedItem(item, problems)) continue;
                    var destinations = Destinations(item, config, problems, routes);
                    if (destinations.Count == 0) continue;
                    Vector3 approach;
                    if (!ScanRoute(chest, routes, out approach)) {
                        if (routeRetries.Confirmed(rule.Id, Time.time)) problems.Add("Can't reach " + ChestLabel(rule.Id));
                        else scanCheckingRoutes = true;
                        break;
                    }
                    selected = chest; selectedItem = item; count = Math.Min(item.m_stack, WorldAccess.Capacity(destinations[0].GetInventory(), item));
                    break;
                }
                if (selected) break;
                if (!chestToStack && WorldAccess.CompactStacks(chest.GetInventory(), preview: true)) {
                    if (ScanRoute(chest, routes, out _)) chestToStack = chest;
                    else if (routeRetries.Confirmed(rule.Id, Time.time)) problems.Add("Can't reach " + ChestLabel(rule.Id));
                    else scanCheckingRoutes = true;
                }
            }
            SetProblems(problems, selected == null && !chestToStack);
            if (selected) Plan(selected, WorldAccess.ItemPrefab(selectedItem), count, false, routes);
            else if (chestToStack) Plan(chestToStack, null, 0, false, routes, stackInChest: true);
            else { idleForRest = true; SetStatus(problems.Count > 0 ? "Blocked: inspect problems" : scanCheckingRoutes ? "Checking walking routes; retrying" : scanWaitingForChest ? "Waiting for chest access" : "Idle: storage organized"); nextScan = Time.time + (problems.Count > 0 && !scanCheckingRoutes ? 5f : 2f) + scanPhase; }
        }
        private void Plan(Container chest, string prefab, int count, bool deposit,
            ScanMemo<Container, Vector3?> routes = null, bool returnToSource = false, bool stackInChest = false)
        {
            GetComponent<IdleRest>().Wake(); idleForRest = false;
            if (!ScanRoute(chest, routes, out jobApproach))
            {
                var confirmed = routeRetries.Confirmed(WorldAccess.Key(chest), Time.time);
                if (confirmed) SetProblems(new[] { ChestLabel(WorldAccess.Key(chest)) + ": no walkable route within reach" });
                SetStatus(confirmed ? "Blocked: route unavailable" : "Checking walking route; retrying"); nextScan = Time.time + (confirmed ? 5f : 2f) + scanPhase; return;
            }
            returningHome = false; returningCargo = returnToSource; jobChest = WorldAccess.Key(chest); jobPrefab = prefab; jobCount = count;
            depositing = deposit; stacking = stackInChest;
            moving = true; lastMovementPosition = transform.position; lastProgress = movementStart = Time.time;
            SetStatus((stacking ? "Walking to stack items in " : returnToSource ? "Returning undeliverable cargo to: " :
                deposit ? "Walking to destination: " : "Walking to source: ") + ChestLabel(jobChest));
        }
        private void Acquire(string chest, string token)
        {
            pending = true;
            var epoch = workEpoch;
            var config = ReadConfig();
            var purpose = recovering ? null : stacking ? "stack" : returningCargo ? "return" : null;
            if (!recovering && purpose == null && config.SeedChest == chest) {
                if (depositing) purpose = "farmharvest";
                else if (config.Role == SettlerRole.Farmer) purpose = "farmseed";
            }
            QuartermasterNetwork.Request(new QuartermasterMessage { Kind = "lease", Npc = Id, Chest = chest, Token = token, Data = purpose }, reply =>
            {
                if (!this || epoch != workEpoch) return;
                if (reply.Error != null || !IsOwner)
                { pending = false; nextScan = Time.time + 5f + scanPhase; SetStatus(reply.Error ?? "Ownership changed"); return; }
                QuartermasterNetwork.AcceptLease(reply);
                grant = reply; grantExpires = Time.realtimeSinceStartup + 5f;
            });
        }
        private void Abort(QuartermasterMessage granted, string status)
        {
            pending = false; recovering = false; nextScan = Time.time + 5f + scanPhase; SetStatus(status);
            QuartermasterNetwork.Send(WorldAccess.Server, new QuartermasterMessage { Kind = "abort", Npc = Id, Chest = granted.Chest, Token = granted.Token });
        }
        private void ExecuteTransfer(QuartermasterMessage granted, Container chest)
        {
            if (!IsOwner || chest.IsInUse()) { Abort(granted, "Chest in use; waiting"); return; }
            if (!recovering && !WorldAccess.InChestReach(this, chest)) { Abort(granted, "Chest out of reach; rescanning"); return; }
            var beforeCargo = WorldAccess.Serialize(Cargo());
            if (recovering)
            {
                var persisted = view.GetZDO().GetString(WorldAccess.JournalKey, "");
                if (string.IsNullOrEmpty(persisted)) { Abort(granted, "Transfer already recovered"); return; }
                journal = JsonConvert.DeserializeObject<TransferJournal>(persisted);
                if (journal.Id != granted.Token) { Abort(granted, "Recovery transaction changed"); return; }
                var committedChest = WorldAccess.Data(journal.Chest);
                if (committedChest != null && TransferProtocolRules.CommitPair(journal.Id, view.GetZDO().GetString(WorldAccess.CommitKey, ""), committedChest.GetString(WorldAccess.CommitKey, "")) &&
                    InventorySnapshots.Equivalent(beforeCargo, journal.AfterCargo)) {
                    FinalizeTransfer(journal, workEpoch); return;
                }
                var decision = InventorySnapshots.Decide(granted.Data, beforeCargo, journal);
                if (decision == RecoveryDecision.Conflict)
                { Abort(granted, "Recovery conflict: resources preserved; inspect mod log"); return; }
            }
            else
            {
                var config = GetConfig();
                var seedPickup = !depositing && config.Role == SettlerRole.Farmer && QuartermasterNetwork.CanSimulateFarm && FarmSupply(config, granted.Chest);
                var seedReturn = returningCargo && FarmSupply(config, granted.Chest);
                var seedDeposit = depositing && !returningCargo && FarmHarvestDeposit(view.GetZDO(), config, granted.Chest);
                if (!config.Enabled || !(seedPickup || seedReturn || seedDeposit || config.Chests.Any(c => c.Id == granted.Chest) || (!depositing || returningCargo) && WorldAccess.CanCollectShared(granted.Chest, config))) { Abort(granted, "Settings changed; rescanning"); return; }
                var inventory = WorldAccess.Inventory(granted.Data, granted.Width, granted.Height);
                var cargo = Cargo();
                if (stacking)
                {
                    if (cargo.NrOfItems() != 0 || !CanStackChest(config, granted.Chest)) {
                        Abort(granted, "Storage settings changed; checking stacks again");
                        return;
                    }
                    if (!WorldAccess.CompactStacks(inventory, preview: false)) {
                        Abort(granted, "Items are already stacked");
                        return;
                    }
                }
                else if (!depositing)
                {
                    if (cargo.NrOfItems() != 0) { Abort(granted, "Cargo already occupied"); return; }
                    var item = inventory.GetAllItems().FirstOrDefault(i => WorldAccess.ItemPrefab(i) == jobPrefab);
                    if (item == null) { Abort(granted, "Source changed; rescanning"); return; }
                    if (seedPickup) {
                        var farm = ReadFarmJob();
                        if (farm == null || farm.Seed != jobPrefab || farm.Chest != granted.Chest ||
                            !FarmCrop.Nearby(WorldAccess.Home(config), config.WorkRadius).Any(c => c.Token == farm.Crop && CanHarvest(c, config))) {
                            Abort(granted, "Crop changed before collecting seed"); return;
                        }
                        if (WorldAccess.Put(cargo, item, 1) != 1) { Abort(granted, "No room for seed"); return; }
                        inventory.RemoveItem(item, 1);
                    } else {
                        var rule = config.Chests.FirstOrDefault(c => c.Id == granted.Chest) ?? new ChestRule { Id = granted.Chest };
                        if (RuleResolver.IsCorrectlyStored(rule, config.Chests, jobPrefab, WorldAccess.Category(item))) { Abort(granted, "Item already correctly stored"); return; }
                        var problems = new List<string>();
                        var destinations = Destinations(item, config, problems);
                        if (destinations.Count == 0) { SetProblems(problems); Abort(granted, "Destination changed; rescanning"); return; }
                        var amount = Math.Min(jobCount, Math.Min(item.m_stack, WorldAccess.Capacity(destinations[0].GetInventory(), item)));
                        amount = WorldAccess.Put(cargo, item, amount);
                        if (amount <= 0) { Abort(granted, "No room in cargo"); return; }
                        inventory.RemoveItem(item, amount);
                    }
                }
                else
                {
                    var item = cargo.GetAllItems().FirstOrDefault();
                    var storage = (HarvestStorage)view.GetZDO().GetInt(HarvestCargoKey, 0);
                    if (returningCargo && !CargoReturns.CanReturnTo(view.GetZDO(), config, granted.Chest)) { Abort(granted, "Original source changed; cargo retained"); return; }
                    if (returningCargo && !seedReturn && item != null && Destinations(item, config, new List<string>()).Count > 0) { Abort(granted, "Storage space available; resuming delivery"); return; }
                    if (item == null || !returningCargo && !seedDeposit && (storage == HarvestStorage.Seed ||
                        !RuleResolver.MatchingDestinations(config.Chests, WorldAccess.ItemPrefab(item),
                            FarmHarvestRules.DeliveryCategory(storage, WorldAccess.Category(item))).Any(r => r.Id == granted.Chest)))
                    { Abort(granted, "Destination rules changed; rescanning"); return; }
                    if (seedReturn && !IsFarmSeed(item, ReadFarmJob())) { Abort(granted, "Planting cargo changed"); return; }
                    // A player or another farmer may have replenished the reserve before this lease.
                    var requested = seedDeposit ? SeedChestAmount(storage, item, inventory, config) : item.m_stack;
                    if (requested == 0) { Abort(granted, "Seed reserve replenished; checking harvest storage"); return; }
                    if (!seedDeposit && !returningCargo && storage == HarvestStorage.Reserve) {
                        var supply = AvailableSeedChest(config);
                        if (!supply || SeedChestAmount(storage, item, supply.GetInventory(), config) > 0) {
                            Abort(granted, "Checking the planting reserve before delivering surplus");
                            return;
                        }
                    }
                    var amount = WorldAccess.Put(inventory, item, Math.Min(requested, WorldAccess.Capacity(inventory, item)));
                    if (amount <= 0) {
                        if (seedDeposit || seedReturn) ReportSeedChestFull(true);
                        Abort(granted, "Destination filled; rescanning"); return;
                    }
                    cargo.RemoveItem(item, amount);
                }
                journal = new TransferJournal { Id = granted.Token, Npc = Id, Chest = granted.Chest, BeforeChest = granted.Data,
                    AfterChest = WorldAccess.Serialize(inventory), BeforeCargo = beforeCargo, AfterCargo = WorldAccess.Serialize(cargo),
                    ReturnToSource = returningCargo, ReturnPrefab = returningCargo ? jobPrefab : null, ReturnIssue = returningCargo ? returnIssue : null };
                if (!depositing && !stacking) {
                    view.GetZDO().Set(HarvestCargoKey, 0);
                    view.GetZDO().Set(CargoReturns.OriginKey, JsonConvert.SerializeObject(new CargoOrigin { Source = granted.Chest, Snapshot = journal.AfterCargo }));
                }
                view.GetZDO().Set(WorldAccess.JournalKey, JsonConvert.SerializeObject(journal));
            }
            var preparing = journal;
            var epoch = workEpoch;
            ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid);
            QuartermasterNetwork.Request(new QuartermasterMessage { Kind = "journalprepare", Npc = Id, Chest = preparing.Chest, Token = preparing.Id, Journal = preparing, DataRevision = view.GetZDO().DataRevision }, reply =>
            {
                if (!this || epoch != workEpoch || !IsOwner || !MatchesCurrentJournal(preparing)) return;
                if (reply.Error != null)
                { pending = recovering = false; nextScan = Time.time + 5f + scanPhase; SetStatus(reply.Error); return; }
                if (reply.Data != null && reply.Data.StartsWith("committed:", StringComparison.Ordinal))
                {
                    view.GetZDO().Set(WorldAccess.CommitKey, preparing.Id);
                    FinalizeTransfer(preparing, epoch); return;
                }
                if (!chest || !WorldAccess.View(chest).IsOwner() || chest.IsInUse())
                { pending = recovering = false; nextScan = Time.time + 5f + scanPhase; SetStatus("Ownership changed; recovering transfer"); return; }
                ApplyAndCommit(chest, preparing, epoch);
            });
        }

        internal static bool CanStackChest(QuartermasterConfig config, string chest)
        {
            var data = WorldAccess.Data(chest);
            return config.Enabled && config.Role == SettlerRole.Sorter && config.HasHome && data != null &&
                Vector3.Distance(data.GetPosition(), WorldAccess.Home(config)) <= config.WorkRadius &&
                (config.Chests.Any(rule => rule.Id == chest) || WorldAccess.CanCollectShared(chest, config));
        }

        private void ApplyAndCommit(Container chest, TransferJournal transaction, int epoch)
        {
            if (!IsOwner || !WorldAccess.View(chest).IsOwner() || chest.IsInUse()) {
                pending = recovering = false; nextScan = Time.time + 5f + scanPhase; SetStatus("Chest access changed; recovering safely"); return;
            }
            WorldAccess.LoadContainer.Invoke(chest, null);
            string accessReason;
            if (!WorldAccess.WardAccess(WorldAccess.View(chest).GetZDO(), GetConfig().AccessPlayerId, out accessReason)) {
                pending = recovering = false; nextScan = Time.time + 5f + scanPhase; SetStatus(accessReason); return;
            }
            if (InventorySnapshots.Decide(WorldAccess.Serialize(chest.GetInventory()), view.GetZDO().GetString(WorldAccess.CargoKey, ""), transaction) == RecoveryDecision.Conflict) {
                pending = recovering = false; nextScan = Time.time + 5f + scanPhase; SetStatus("Inventory changed before transfer; resources preserved"); return;
            }
            // Verify both after-snapshots can be loaded losslessly before changing either side.
            WorldAccess.Inventory(transaction.AfterChest, chest.GetInventory().GetWidth(), chest.GetInventory().GetHeight());
            WorldAccess.Inventory(transaction.AfterCargo, 4, 1);
            WorldAccess.LoadSnapshot(chest, transaction.AfterChest);
            SetCargo(transaction.AfterCargo);
            view.GetZDO().Set(WorldAccess.CommitKey, transaction.Id);
            var chestData = WorldAccess.View(chest).GetZDO();
            chestData.Set(WorldAccess.CommitKey, transaction.Id);
            ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid);
            ZDOMan.instance.ForceSendZDO(WorldAccess.Server, WorldAccess.View(chest).GetZDO().m_uid);
            QuartermasterNetwork.Request(new QuartermasterMessage { Kind = "commit", Npc = Id, Chest = transaction.Chest, Token = transaction.Id, Journal = transaction,
                DataRevision = view.GetZDO().DataRevision, ChestRevision = chestData.DataRevision }, reply =>
            {
                if (!this || epoch != workEpoch || !IsOwner || !MatchesCurrentJournal(transaction)) return;
                if (reply.Error != null)
                { pending = recovering = false; nextScan = Time.time + 5f + scanPhase; SetStatus(reply.Error); return; }
                view.GetZDO().Set(WorldAccess.CommitKey, transaction.Id);
                FinalizeTransfer(transaction, epoch);
            });
        }
        private void FinalizeTransfer(TransferJournal transaction, int epoch)
        {
            if (!HasFinalizedReceipt(transaction)) {
                var chestData = WorldAccess.Data(transaction.Chest);
                var pair = chestData != null && TransferProtocolRules.CommitPair(transaction.Id,
                    view.GetZDO().GetString(WorldAccess.CommitKey, ""), chestData.GetString(WorldAccess.CommitKey, ""));
                if (!TransferProtocolRules.MayIssueReceipt(pair, InventorySnapshots.Equivalent(view.GetZDO().GetString(WorldAccess.CargoKey, ""), transaction.AfterCargo))) {
                    pending = recovering = false; nextScan = Time.time + 5f + scanPhase; SetStatus("Committed transfer changed; recovery paused safely"); return;
                }
                // Only the native NPC owner publishes this durable completion proof.
                view.GetZDO().Set(TransferProtocolRules.FinalizedKey, transaction.Id);
            }
            // Even with a receipt after reload, wait for the host's release acknowledgement
            // before starting another transaction that could replace this receipt.
            ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid);
            QuartermasterNetwork.Request(new QuartermasterMessage { Kind = "finalize", Npc = Id, Chest = transaction.Chest, Token = transaction.Id, DataRevision = view.GetZDO().DataRevision }, reply =>
            {
                if (!this || epoch != workEpoch || !IsOwner || !MatchesCurrentJournal(transaction)) return;
                pending = recovering = false; nextScan = Time.time + (reply.Error == null ? 0.1f : 5f);
                if (reply.Error != null)
                {
                    // The original journal stays in place until acknowledgement. A delayed error must
                    // never recreate it after another recovery or transfer has cleared or replaced it.
                    SetStatus(reply.Error);
                }
                else {
                    ClearFinalizedJournal(transaction);
                    SetStatus(transaction.ReturnToSource ? "Cargo returned; checking other resources" : "Scanning");
                }
            });
        }
        private bool ClearFinalizedJournal(TransferJournal transaction)
        {
            if (!HasFinalizedReceipt(transaction)) return false;
            var json = view.GetZDO().GetString(WorldAccess.JournalKey, "");
            var current = string.IsNullOrEmpty(json) ? null : JsonConvert.DeserializeObject<TransferJournal>(json);
            if (current != null && current.Id == transaction.Id && current.Npc == transaction.Npc && current.Chest == transaction.Chest) {
                RecordReturnCooldown(transaction);
                if (TransferRecovery.IsEmptySnapshot(transaction.AfterCargo)) view.GetZDO().Set(HarvestCargoKey, 0);
                view.GetZDO().Set(WorldAccess.JournalKey, "");
                ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid);
            }
            return true;
        }
        private bool MatchesCurrentJournal(TransferJournal transaction)
        {
            var current = QuartermasterNetwork.ReadRepairJournal(view.GetZDO().GetString(WorldAccess.JournalKey, ""));
            return current != null && TransferRecovery.Matches(current.Id, current.Npc, current.Chest,
                transaction.Id, transaction.Npc, transaction.Chest);
        }
        private bool HasFinalizedReceipt(TransferJournal transaction)
        { return transaction != null && TransferProtocolRules.HasReceipt(transaction.Id,
            view.GetZDO().GetString(TransferProtocolRules.FinalizedKey, ""), transaction.Npc, Id); }
        internal void DropCargo()
        {
            if (!IsOwner) return;
            var equipment = GetComponent<NpcEquipment>(); if (equipment) equipment.DropEquipment();
            var cargo = Cargo();
            foreach (var item in cargo.GetAllItems().ToArray())
            {
                var drop = ItemDrop.DropItem(item.Clone(), item.m_stack, transform.position + Vector3.up, transform.rotation);
                if (drop) cargo.RemoveItem(item);
            }
            SetCargo(WorldAccess.Serialize(cargo));
            ZDOMan.instance.ForceSendZDO(WorldAccess.Server, view.GetZDO().m_uid);
        }
    }
}



