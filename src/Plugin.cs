using System;
using System.Reflection;
using BepInEx;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using Jotunn.Utils;
using UnityEngine;
using HarmonyLib;
using BepInEx.Logging;

[assembly: AssemblyVersion("0.4.51.0")]
[assembly: AssemblyFileVersion("0.4.51.0")]

namespace ValheimNpcCompanions
{
    [BepInPlugin(Guid, ModName, Version)]
    [BepInDependency("com.jotunn.jotunn", "2.30.2")]
    [NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.Patch)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Guid = "crist.valheim.npccompanions";
        public const string ModName = "NPC Quartermaster";
        public const string Version = "0.4.51";
        public const string PrefabName = "Crist_NpcCompanion";
        private const float SearchRadius = 30f;
        private bool registered;
        private bool boardRegistered;
        private Harmony harmony;
        internal static ManualLogSource Log;

        private void Awake()
        {
            Log = Logger;
            SettlerMap.Configure(Config); SettlementUI.Configure(Config);
            harmony = new Harmony(Guid);
            harmony.PatchAll(typeof(Plugin).Assembly);
            CreatureManager.OnVanillaCreaturesAvailable += RegisterCompanion;
            PrefabManager.OnVanillaPrefabsAvailable += RegisterRecruitmentBoard;
            new Terminal.ConsoleCommand("npc", "Settler commands: npc help", (Terminal.ConsoleEvent)RunCommand);
            Logger.LogInfo(ModName + " " + Version + " loaded. Type npc help in the F5 console.");
        }

        private void OnDestroy()
        {
            QuartermasterUI.Shutdown();
            SettlerMap.Reset(); SettlementUI.Shutdown();
            SettlerFunUI.Close();
            RecruitmentUI.Shutdown(); RecruitmentService.Reset();
            NpcEquipment.Shutdown();
            ChestStorageUI.Shutdown();
            QuartermasterNetwork.Reset();
            if (harmony != null) harmony.UnpatchSelf();
            CreatureManager.OnVanillaCreaturesAvailable -= RegisterCompanion;
            PrefabManager.OnVanillaPrefabsAvailable -= RegisterRecruitmentBoard;
        }

        private void Update()
        {
            QuartermasterNetwork.Tick();
            SettlerMap.Tick(); SettlementUI.Tick(); SettlementUI.TickLocator();
            QuartermasterUI.Tick();
            SettlerFunUI.Tick();
            ChestStorageUI.Tick();
            NpcEquipment.Tick();
            RecruitmentService.Tick(); RecruitmentUI.Tick(); AlarmService.Tick();
            NpcSpeech.Tick();
        }

        private void RegisterRecruitmentBoard()
        {
            if (boardRegistered) return;
            try { RecruitmentBoard.RegisterPrefab(); AlarmBell.RegisterPrefab(); boardRegistered = true; PrefabManager.OnVanillaPrefabsAvailable -= RegisterRecruitmentBoard; }
            catch (Exception ex) { Logger.LogError("Recruitment board registration failed: " + ex); }
        }

        private void RegisterCompanion()
        {
            if (registered) return;
            try
            {
                // Clone vanilla assets; no other NPC mod or asset bundle is required.
                var creature = new CustomCreature(PrefabName, "Skeleton_NoArcher", new CreatureConfig());
                var prefab = creature.Prefab;
                var humanoid = prefab.GetComponent<Humanoid>();
                var ai = prefab.GetComponent<MonsterAI>();
                var view = prefab.GetComponent<ZNetView>();
                if (!humanoid || !ai || !view)
                    throw new InvalidOperationException("Skeleton prefab is missing required companion components.");

                humanoid.m_name = "Companion";
                humanoid.m_faction = Character.Faction.Players;
                humanoid.m_health = 200f;
                humanoid.m_speed = 3.2f;
                humanoid.m_walkSpeed = 2.4f;
                humanoid.m_runSpeed = Mathf.Max(humanoid.m_runSpeed, 6f);
                ai.m_attackPlayerObjects = false;
                ai.m_randomMoveRange = 0f;
                view.m_persistent = true;
                VikingVisual.Apply(prefab);

                var drops = prefab.GetComponent<CharacterDrop>();
                if (drops) drops.m_drops.Clear();

                // Vanilla Tameable supplies networked follow/stay, naming, and saved follow targets.
                var tameable = prefab.GetComponent<Tameable>() ?? prefab.AddComponent<Tameable>();
                tameable.m_startsTamed = true;
                tameable.m_commandable = true;
                tameable.m_unsummonDistance = 0f;
                tameable.m_unsummonOnOwnerLogoutSeconds = 0f;
                prefab.AddComponent<Quartermaster>();
                prefab.AddComponent<SettlerDoors>();
                prefab.AddComponent<ChestRuleMigration>();
                prefab.AddComponent<HomeDefender>();
                prefab.AddComponent<AlarmResponder>();
                prefab.AddComponent<IdleRest>();
                prefab.AddComponent<SettlerFun>();
                prefab.AddComponent<RecruitmentVisitor>();
                NpcEquipment.ConfigurePrefab(prefab);
                prefab.AddComponent<NpcCare>();

                if (!CreatureManager.Instance.AddCreature(creature))
                    throw new InvalidOperationException("Jotunn rejected companion registration.");
                registered = true;
                CreatureManager.OnVanillaCreaturesAvailable -= RegisterCompanion;
                Logger.LogInfo("Registered " + PrefabName + ".");
            }
            catch (Exception exception)
            {
                Logger.LogError("Companion registration failed: " + exception);
            }
        }

        private void RunCommand(Terminal.ConsoleEventArgs args)
        {
            try
            {
                var action = args.Args.Length > 1 ? args.Args[1].ToLowerInvariant() : "help";
                if (action == "help")
                {
                    args.Context.AddString("npc spawn [name] - host creates a companion near them");

                    args.Context.AddString("npc status - list loaded companions within 30 metres");
                    args.Context.AddString("npc remove - host removes the nearest companion within 30 metres");
                    args.Context.AddString("npc manage - open the nearest companion's storage panel");
                    args.Context.AddString("npc defend - any nearby player orders a companion to guard home and pause storage");
                    args.Context.AddString("npc continue - any nearby player ends guarding and resumes storage");
                    args.Context.AddString("E toggles follow/stay and pauses work. Shift+E manages storage and naming.");
                    return;
                }
                if (action != "spawn" && action != "status" && action != "remove" && action != "manage" && action != "defend" && action != "continue")
                {
                    args.Context.AddString("Unknown action. Type npc help.");
                    return;
                }
                if (!ZNet.instance || !ZNetScene.instance || !Player.m_localPlayer)
                {
                    args.Context.AddString("Enter a world first.");
                    return;
                }
                
                if (action == "status")
                {
                    PrintStatus(args.Context);
                    return;
                }
                if (action == "defend" || action == "continue") {
                    Quartermaster nearest = null; var distance = 30f;
                    foreach (var candidate in UnityEngine.Object.FindObjectsByType<Quartermaster>(FindObjectsSortMode.None)) {
                        var d = Vector3.Distance(candidate.transform.position, Player.m_localPlayer.transform.position);
                        if (d < distance) { nearest = candidate; distance = d; }
                    }
                    if (nearest) nearest.OrderGuard(action == "defend", (ok, message) => args.Context.AddString(message));
                    else args.Context.AddString("Move within 30 metres of a companion.");
                    return;
                }
                if (action == "manage")
                {
                    Quartermaster nearest = null;
                    var nearestDistance = 8f;
                    foreach (var candidate in UnityEngine.Object.FindObjectsByType<Quartermaster>(FindObjectsSortMode.None))
                    {
                        var distance = Vector3.Distance(candidate.transform.position, Player.m_localPlayer.transform.position);
                        if (distance >= nearestDistance) continue;
                        nearest = candidate; nearestDistance = distance;
                    }
                    if (nearest) QuartermasterUI.Open(nearest);
                    else args.Context.AddString("Move within 8 metres of a companion.");
                    return;
                }
                if (!ZNet.instance.IsServer())
                {
                    args.Context.AddString("Only the world host can spawn or remove companions. Guests can use follow/stay.");
                    return;
                }
                if (action == "spawn") Spawn(args);
                else RemoveNearest(args.Context);
            }
            catch (Exception exception)
            {
                Logger.LogError(exception);
                args.Context.AddString("Settler command failed. See BepInEx/LogOutput.log.");
            }
        }

        private void Spawn(Terminal.ConsoleEventArgs args)
        {
            var prefab = ZNetScene.instance.GetPrefab(PrefabName);
            if (!prefab)
            {
                args.Context.AddString("Companion prefab is unavailable. Check the mod startup log.");
                return;
            }
            var player = Player.m_localPlayer;
            var name = args.Args.Length > 2 ? string.Join(" ", args.Args, 2, args.Args.Length - 2) : "Bjorn";
            if (name.Length > 32 || name.IndexOfAny(new[] { '<', '>', '\r', '\n' }) >= 0)
            {
                args.Context.AddString("Use a plain-text name of 1 to 32 characters.");
                return;
            }
            // Spawn beside the host, not inside them. Use open, level ground for the prototype.
            var position = player.transform.position + player.transform.right * 2f + Vector3.up * 0.5f;
            var companion = Instantiate(prefab, position, player.transform.rotation);
            var view = companion.GetComponent<ZNetView>();
            if (!view || !view.IsValid() || !view.IsOwner())
            {
                if (view && view.IsValid()) ZNetScene.instance.Destroy(companion);
                else Destroy(companion);
                throw new InvalidOperationException("Companion spawned without a locally owned network view.");
            }
            var ai = companion.GetComponent<MonsterAI>();
            ai.SetHuntPlayer(false);
            ai.SetDespawnInDay(false);
            ai.SetEventCreature(false);
            ai.MakeTame();
            view.GetZDO().Set(WorldAccess.OwnerKey, player.GetPlayerID());
            var appearance = companion.GetComponent<VikingAppearance>();
            if (appearance) appearance.InitializeOnce();
            companion.GetComponent<Tameable>().SetText(name);
            args.Context.AddString("Spawned " + name + ". Use E to toggle follow/stay.");
        }

        private static bool IsNearbyCompanion(Character character)
        {
            if (!character || character.IsDead()) return false;
            var view = character.GetComponent<ZNetView>();
            return view && view.IsValid() &&
                ZNetScene.instance.GetPrefab(view.GetZDO().GetPrefab()) == ZNetScene.instance.GetPrefab(PrefabName) &&
                Vector3.Distance(character.transform.position, Player.m_localPlayer.transform.position) <= SearchRadius;
        }

        private static void PrintStatus(Terminal terminal)
        {
            var count = 0;
            foreach (var character in Character.GetAllCharacters())
            {
                if (!IsNearbyCompanion(character)) continue;
                var target = character.GetComponent<MonsterAI>().GetFollowTarget();
                var quartermaster = character.GetComponent<Quartermaster>();
                var distance = Vector3.Distance(character.transform.position, Player.m_localPlayer.transform.position);
                terminal.AddString(character.GetHoverName() + " | " + (quartermaster ? quartermaster.StatusText + " | Cargo: " + quartermaster.CargoSummary : (target ? "following" : "staying")) +
                    " | " + distance.ToString("0.0") + " m");
                count++;
            }
            terminal.AddString(count + " loaded companion(s) within 30 m. Follow status is most reliable on the simulation owner.");
        }

        private static void RemoveNearest(Terminal terminal)
        {
            Character nearest = null;
            var distance = float.MaxValue;
            foreach (var character in Character.GetAllCharacters())
            {
                if (!IsNearbyCompanion(character)) continue;
                var candidateDistance = Vector3.Distance(character.transform.position, Player.m_localPlayer.transform.position);
                if (candidateDistance >= distance) continue;
                distance = candidateDistance;
                nearest = character;
            }
            if (!nearest)
            {
                terminal.AddString("No loaded companion within 30 metres.");
                return;
            }
            var name = nearest.GetHoverName();
            var worker = nearest.GetComponent<Quartermaster>();
            if (worker && worker.TransferPending)
            {
                terminal.AddString("Wait for the inventory transaction to finish before removing this settler.");
                return;
            }
            if (worker)
            {
                QuartermasterNetwork.Remove(worker, reply => terminal.AddString(reply.Error ?? ("Removed " + name + ".")));
                return;
            }
            nearest.GetComponent<ZNetView>().ClaimOwnership();
            ZNetScene.instance.Destroy(nearest.gameObject);
            terminal.AddString("Removed " + name + ".");
        }
    }
}






