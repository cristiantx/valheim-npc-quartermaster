# Valheim NPC Companions

An original Valheim mod with a saved companion and a configurable quartermaster. Release 0.4.40 returns harvested seeds and a small planting reserve to the linked seed chest. The mod adds named gold settler markers on the minimap and world map for all players, using host snapshots plus nearby live positions. Markers are not saved as player pins and are cleared across worlds. Release 0.4.32 returns undeliverable cargo to its recorded assigned/shared source using protected transfers, retries blocked items after five seconds while other resources continue, and provides explicit cargo-help status. Cargo provenance and return journals survive reload; older cargo without provenance is retained for manual removal. It includes the pending 0.4.31 fix, which addresses furniture corner collisions by reducing settler-only path-corner skipping from the native 0.5/1 metre tolerance to 0.12 metres and disabling inherited curved movement. It removes the regressing 0.4.29 local steering. Native route planning, arrival distances, collisions, chest-name confirmation and doors are retained. Live testing of the reported bed route is still needed. Release 0.4.28 adds automatic settler opening and closing of accessible player-built doors/gates, with native-owner validation, player override and doorway occupancy checks. It includes the pending 0.4.27 changes: probes standing positions around mounted recruitment boards, distributes arrival probes around the settlement, and distinguishes unsafe arrival ground from blocked routes. Storage, home and recruitment route warnings now wait for at least three failed checks over ten seconds; temporary failures retry quietly while asynchronous navigation builds. Release 0.4.26 restores temporary-act work mode before granting an editor, preventing settings saves from persisting the temporary pause, and clarifies busy/blocked/paused rest status. Release 0.4.25 makes chests own their rule definitions; settlers persist only chest references, so death/unassignment retains rules for a replacement. Existing live legacy definitions migrate before removal from the settler. Release 0.4.24 makes Stop & resume explicitly resume storage even after antics expire, resets temporary movement state and returns distant settlers home. Release 0.4.23 fixes stale saved-follow commands pausing sorting after reload, abandoned network requests, and completed-transfer acknowledgement recovery. It replaces undead damage/swimming traits and filters creature-only animation calls against the actual human controller. Release 0.4.22 fixes native dance-trigger detection and removes inherited skeleton idle/alert and impact effects. Release 0.4.21 adds occasional idle dances and a private host antics menu. Release 0.4.20 accepts reachable chest interaction positions within a 3.5-metre reach instead of requiring routes immediately beside the chest. Release 0.4.19 enlarges chest dropdown options and uses settler terminology throughout player-facing interfaces. Release 0.4.18 reduces repeated chest discovery, route checks and configuration decoding, and staggers busy retries for shared sources. Release 0.4.17 reduces the embedded bell construction icon to 128×128 pixels (about 29 KB). Release 0.4.16 adds shared source/dump chests that every in-range sorter can collect from without an individual assignment. Release 0.4.15 groups the native NPC slots into Equipment, Food and Cargo and aligns labels to the actual slot rectangles. Release 0.4.14 adds a dedicated healing-food slot and directly extractable sorting cargo in the native Settler inventory. Release 0.4.13 replaces the sign build-menu icon with an embedded generated bronze bell icon. Release 0.4.12 hardens inventory handoffs, native replication confirmation, immutable recovery journals and durable reservations. Release 0.4.11 fixes a false transfer recovery conflict after the native inventory format109→110 update. Release 0.4.10 adds a saved 10–200 metre radius per NPC. Release 0.4.9 adds a buildable settlement alarm bell and combat-help speech. Release 0.4.8 recovers stable chest links when native world version 41 remaps ZDO IDs. Release 0.4.7 addresses multiplayer editor leases, stale configuration and marker acknowledgements, and visitor welcome persistence. Release 0.4.6 fixes guest player identification for shared commands and recruitment; 0.4.5 improved setup guidance, rule selection and pending-change feedback; 0.4.4 added NPC setup speech and clear missing-home feedback; 0.4.3 opened equipment directly for drag-and-drop; 0.4.2 fixed recruitment at distant guest bases; 0.4.1 made commands shared by all nearby players. Version 0.4.0 added the food-offering noticeboard. Version 0.3.0 added a read-only inventory preview and native player-to-NPC equipment transfers; 0.2.9 added saved appearance presets; 0.2.8 adapted chest management to fit the actual vanilla chest grid. Existing companions retain their configuration and cargo; newly welcomed settlers start paused. Native-world migration requires live reload validation; see [TESTING.md](TESTING.md).

## Try it safely

Use Thunderstore Mod Manager → Valheim → **NPC Mod Test** → **Modded**. Make a new local character and test world. The normal Thunderstore profile uses Valheim's regular save location unless you set `-savedir` in its launch parameters, so select local storage and keep the test world separate from saves you care about. `Start-Test.cmd` is a separate standalone option that redirects local saves to `test-saves` (cloud saves may still appear).

In game, open the console with F5 and run `npc help`. `npc spawn Bjorn` creates the companion; `npc status` lists nearby companions; and host-only `npc remove` removes the nearest one. `npc manage` opens the quartermaster controls for the nearest companion, with the same Shift+E interaction available nearby. The NPC can be ordered to follow or stay with E. Those orders pause cargo sorting while preserving all cargo. Shift+E opens the management panel; rename the NPC there. Choose **Inventory & equipment** to open Valheim's native two-slot Settler inventory directly. Drag or Shift-click a melee weapon and optional shield from your inventory; transfers apply immediately. Closing equipment returns to management with its unsaved draft intact. Cargo remains visible in management status and is handled automatically by the sorter.

To recruit a settler, build the sign-based **Recruitment noticeboard** from Hammer → Furniture at a workbench (10 Wood). Place it near a lit fire. Press E on the board, open **Food offerings**, add three Raspberry, close that native two-slot inventory, then select **Start recruiting**. Any player within 60 metres satisfies the player-presence condition. Any nearby player with normal ward access can start, pause, resume, welcome or decline. Recruitment attribution is population bookkeeping and grants no command privileges.

Set a home from the panel. Set Radius (m) to 10–200 metres and Save changes; existing NPCs default to 30. Configure rules by interacting with eligible placed vanilla chests in range. Each settler can have up to 64 directly assigned chests. Each configured chest can hold several categories and individual item rules. The supported categories are Wood, Stone, Ores, Metals, Food, Farming, Trophies, Equipment, and Other. Individual item rules take precedence globally over category rules for that item. Items without a matching rule stay in their source chest. A correctly assigned stack stays in the same chest. After deliveries, Sorters combine compatible partial stacks in assigned chests and shared sources to free slots. For a matching destination, the sorter chooses the nearest eligible reachable chest with capacity; it moves physical stacks, one stack at a time, and may move a partial stack when capacity is limited.

Only shared placed vanilla chests participate. Personal chests, graves, carts, and ships are excluded. Ward-protected chests require the configuring player's permission. The native chest footer button is positioned from the actual inventory grid bounds and extends only the decorative frame, so chest slots keep their positions. If there is no safe screen-height layout or the window is too narrow, open the editor with Shift+E. The chest editor combines chest naming, NPC assignment, category rules, and searchable item icons; **Save** commits staged edits and **Cancel** discards them. The full NPC panel has searchable, scrollable chest and item lists, staged behavior controls, and a separate Save/Cancel footer. Choose Sorting or Paused, then Save changes to apply the draft and behavior together. Either player can edit; the single-editor lock expires after 20 seconds without its automatic keepalive. An assigned chest with no rules is a source only. Items stay put if no destination matches.

The companion takes one item stack from an assigned source chest, walks to a destination, and deposits it. E follow/stay pauses sorting while preserving cargo. Death or removal drops cargo as ordinary recoverable world items; removal waits for any pending transaction. The sorter scans every 2 seconds, retries blocked work after 5 seconds, and reports a route blocked after 30 seconds without progress. Alerts reach players within the configured home radius and do not repeat until the blockage clears. No sorting runs outside normal Valheim loaded-area simulation. Ground-resource gathering is not included.

Each multiplayer transfer uses a journal with before/after chest and cargo snapshots. The chest owner must acknowledge preparation before inventory state changes; the transfer remains locked until the worker acknowledges finalization. If recovery sees an unknown snapshot, it preserves that state and reports a conflict rather than overwriting it. Chest access checks use both the loaded ward state and cached canonical ward ZDO records. These safeguards still need the disconnect, ownership-change, and ward tests in [TESTING.md](TESTING.md); runtime behavior is pending.

## Multiplayer and upgrade

Every participant needs the same Valheim version, BepInEx, Jötunn, and NPC Quartermaster **0.4.48**. Host a normal session and invite the other players. Configuration, placed chest rules, recruitment boards, NPC equipment, and carried resources are shared world state. Friends can install the release from `NPC-Quartermaster-0.4.48-friend.zip`. The native world version 41 update can remap ZDO IDs, so verify existing chest assignments with the 0.4.8 steps in [TESTING.md](TESTING.md) before relying on them. Version 0.4.0 preserves existing companion data and cargo format.

## 0.4.8 native-world chest-link recovery

Native world version 41 can remap network ZDO IDs. The host creates stable `qm:` GUIDs and stores them on linked chest ZDOs, validating them against captured pooled-runtime identity data. When a client sees a chest without its stable GUID, it requests allocation and briefly shows **Syncing** while retrying; it never derives or resolves a GUID from an old native-ID suffix. Suffix data is diagnostic only, even within the same session. Bootstrap hints are valid only in the session that created them. Legacy numeric `session:rawID` references are never resolved or pruned as if they were stable identities.

Configuration reports success only after the host receives the actual chest owner's native configuration packet, including the chest name and stable GUIDs. It does not optimistically rewrite foreign configuration. A pending claim retains its lock and retries after timeout. Marker acknowledgements also wait for the native packet; they do not use a host-data revision floor or rewrite stale inventory state.

If an Settler management panel reports an unlinked chest, use **Relink chest**, select **Nearby Link**, then Save. This preserves the existing rules on that NPC. A previous physical chest mapping may be unknowable after an ID remap; the mod does not guess a replacement. Legacy recruitment links remain retained rather than auto-departing, and legacy transfer journals pause cargo until recovery can proceed.

Pure-rule, current native API-contract, and inventory tests pass, but the offline native ZDO Save/Load check is blocked because `Utils` static initialization requires a Unity ECall. Live world reload testing is therefore required. Follow [TESTING.md](TESTING.md) and keep a separate backup before testing an existing world.

## Build and automated tests

Build locally against the game's installed assemblies using PowerShell 7:

```powershell
.\Build.ps1
.\tests\Run-Tests.ps1
```

The framework-free domain and recovery checks compile in PowerShell. The runner also invokes `Run-InventoryTests.ps1`, which reflects into the rebuilt mod DLL and installed Valheim managed assemblies to exercise actual `Inventory`, `ItemData`, and `WorldAccess` methods without starting Unity. It needs the local game and test profile dependencies; override paths using the inventory test script parameters if needed. `Setup-TestProfile.ps1` refreshes the standalone profile and accepts `-ValheimPath` and `-ProfilePath`. `Deploy-Thunderstore.ps1` refreshes the registered NPC Mod Test profile. Close that Valheim session before deploying.

## Verification status

Automated pure-rule, current native API-contract, and inventory checks pass. Native world version 41 chest-link recovery and the 0.4.7 multiplayer changes still require live validation. See [TESTING.md](TESTING.md) for focused acceptance steps; earlier noticeboard runtime checks remain pending as well.

## 0.2.1 rule filtering fix

Items without a matching category or individual-item destination are ignored. They stay in their current chest and do not create a blockage or alert. Configured items still sort, with strict individual-item priority. If a rule is removed after pickup, the NPC retains cargo and requests a destination rule.


## Chest management in 0.2.2

Open a shared, placed vanilla chest and choose Manage storage, or use Shift+E on the chest. Choose Name chest to set a persistent shared name. Choose Assign & edit for a helper whose configured home radius covers the chest, then edit this chest's categories and searchable item rules. Save assigns the chest and commits rules; Cancel discards changes. Unassign NPC releases the chest on Save before assigning another helper. Set NPC home and start sorting from its full management panel first.

The chest editor uses the same NPC editing lock and preserves home, running state, other chest rules, NPC name, and the NPC's ward access identity. Both the editing player and the NPC's configured access identity must be allowed to use the selected chest. One NPC per chest remains enforced. The name appears on hover, in helper chest selection, and in activity messages. Blank names clear the shared name; existing helper labels remain a fallback.

0.2.2 includes the 0.2.1 unruled-item fix. New chest UI layout and multiplayer interactions still require live gameplay verification. Both players must use 0.2.2.


## 0.2.3 chest approach update

Path checks use nearby interaction positions instead of requiring the chest centre to be walkable. Messages now identify each rejected chest and its access, radius, capacity, or route reason. Wood and Finewood both remain Wood category items. Both multiplayer participants need 0.2.3. Live navigation validation remains pending.


## 0.2.4 female Viking appearance

The NPC uses the vanilla player's visual rig, female model, Hair2, no beard, and starter rag clothing. Its gameplay root remains Humanoid/MonsterAI with the same Crist_NpcCompanion prefab identity; this does not instantiate a gameplay Player. Configuration/cargo ZDO keys and inventory transactions are unchanged. Both players need 0.2.4. Restart the game to refresh existing NPC instances.

The swap remaps equipment joints, body, eye, feet, animation sync settings, and donor-root visual references before instance Awake. Native appearance data is initialized by the simulation owner and persists. If the donor layout cannot be safely rebound, the original appearance is retained and the log records the reason. Visuals and animations still require live verification.


## 0.2.5 removed chest links

The host checks assigned NPC chest references every five seconds. A chest absent from the host's persistent ZDO database is removed from that NPC's rules. A missing loaded Unity object is insufficient: temporarily unloaded chests retain their assignment. Cleanup waits while the NPC has an active editor, configuration commit, inventory lease or transaction journal. The simulation owner checks configuration revision before applying cleanup; cargo, home, follow state and sorting enabled state remain intact. Existing dead links are also cleaned after upgrade. Close the management panel and allow a scan before reopening to refresh the list. Both players need 0.2.5.


## 0.2.6 Defend Home

Set home in the NPC panel. Any nearby player can issue npc defend within 30 metres, or choose Defend Home in the full Settler management panel. The NPC pauses storage, keeps cargo, uses donated melee equipment, and fights hostile MonsterAI creatures inside the 30-metre home radius. The NPC returns toward home if pushed outside the radius. Players, tamed creatures, passive AnimalAI creatures, and structures are excluded. Idle guarding uses the home patrol point.

Any nearby player can use npc continue or choose Sorting and Save to end defense and resume storage. E follow/stay is blocked during defense, and Start sorting cannot bypass guard mode. The NPC does not resume sorting automatically after enemies die. Modes and canonical gear persist across reload; simulation ownership changes reinitialize gear. The full panel saves staged edits before issuing its command. Console orders require editing/transfers/recovery to finish first; busy orders report a retry message.

The original 0.2.6 generated weapon tiers were replaced in 0.3.0 by actual donated equipment. Give the NPC usable melee gear in Inventory & equipment; without donated gear it guards unarmed. Quality, durability and item metadata come from the donated items.

Since 0.4.1, NPCs have no personal command owner. Historical player IDs remain for population attribution and ward-access configuration. Simulation ownership still identifies the peer running movement, combat and transfers. Every nearby real player can give gameplay orders, including defense and Continue. Editor and transaction locks still serialize conflicting operations. Live combat and two-player acceptance remain pending.


## 0.2.7 idle resting and faster movement

After three idle seconds, an NPC seeks a free reachable player-placed Chair seat within 30 metres of home, walks to its approach point, then sits using the seat's native attachment animation. Seats aboard ships and unavailable or occupied seats are excluded. With no home or no suitable seat, she uses the native looping ground-sit emote. Seat searches retry every 15 seconds; refused seats are skipped temporarily so alternatives can be tried. A seat route times out after 30 seconds.

Host reservations provide one NPC per seat and one seat per NPC, with five-second refresh and fifteen-second expiration. Players are blocked from using a claimed seat, and player proximity is rechecked before sitting. Storage scans continue while resting, including blocked jobs, and existing problems remain displayed. New work, follow orders, defense, editing and damage wake her. Guard mode and following take priority; paused/staying helpers can rest.

Only seated motion is anchored; character status/damage updates continue. Collision ignores are limited to the seat and restored on wake. Safe standing position is saved for reload/ownership transitions, and planning while seated uses that standing position. Resting does not alter cargo, rules or guard state. Speed is now 3.2 m/s normal movement and 2.4 m/s walking, subject to normal game modifiers. Both players need 0.2.7. Live visual/physics validation remains pending.


## 0.2.8 chest management UI

Both players must install NPC Quartermaster 0.2.8. The native chest button uses the inventory grid's current bounds, including layout changes made by other mods. When space permits, it sits in a footer on an extended decorative frame; chest inventory dimensions and item slots are left in place. If screen height is unavailable or the window is too narrow for a safe button position, use Shift+E on the chest.

The unified chest editor stages its shared name, NPC assignment, category rules, and searchable individual-item rules with icons. Save commits; Cancel or Escape discards the draft and closes the editor. The Settler management panel has scrollable, searchable assigned/nearby chest and item lists. Behavior changes are staged and the Save/Cancel footer stays separate from the scrollable lists. UI layout and input cleanup across screen sizes and inventory mods still need the manual validation in [TESTING.md](TESTING.md).


## 0.2.9 silhouette and saved appearance presets

The NPC and chest management panels use a neutral gold Viking silhouette, drawn as native vector UI so it scales without an external image file. New NPCs randomly receive one of six looks: three female and three male, with distinct hairstyles, hair colours and natural skin tones; the male presets include beards. These are cosmetic presets and do not change NPC names, starting rag clothing, weapon tier, inventories or work behaviour. Random selection allows repeated looks across NPCs.

Only the simulation owner chooses a new look. Its preset index and native model/hair/beard/colour data persist in the NPC's ZDO and replicate to other players. Reloads and owner changes retain the chosen look. Existing initialized NPCs keep their exact current appearance. A missing cosmetic prefab falls back safely and logs a warning. Both players need 0.2.9. Automated preset-selection checks pass; native visual and multiplayer verification remain pending.


## 0.3.0 inventory and equipment

Equipment was introduced in 0.3.0; the interface was simplified in 0.4.3. **Inventory & equipment** directly opens the actual native two-slot inventory, with no preview or Save step. The sorter still moves one resource stack per trip; batching is a later feature. The existing journaled cargo format is unchanged.

Drag or Shift-click actual player gear into the Settler inventory. Transfers take effect immediately and do not use Save/Cancel. Management hides while equipment is open and retains its existing editor lease and unsaved settings. Closing the native inventory returns to the unchanged draft; its Save/Cancel only applies to management settings, never equipment already transferred. Equipment edits are limited to one melee weapon and one shield. Two-handed weapons cannot be paired with a shield; remove the existing item before giving a replacement. Bows, magic, food, and resources are unsupported. Continue from Defend Home before changing equipment.

The NPC's native equipment container in its saved data is canonical. Combat uses temporary copies that do not create loot or duplicate stored gear. Defend Home uses donated equipment and its native quality, durability, and metadata; an NPC without suitable donated equipment guards unarmed. A compatible shield blocks using native reactive melee behavior. Death or removal drops canonical equipment once. Closing, leaving range, or death during editing releases the lock and cleans up the native inventory session. These paths still need live single-player and multiplayer acceptance.

## 0.3.1 correctness review

Fixed a reproduced insertion defect where the native position-only AddItem overload merged items with different custom metadata and changed the caller's stack count. The sorter now adds a complete clone to a verified empty planning-inventory cell, preserving metadata and exact totals, then notifies the native inventory of the change. The regression test failed on 0.3.0 (20 total items where 19 were expected) and passes with this fix.

Recovery now requires the exact persisted transaction ID, NPC and chest. That operation may finish despite a subsequent ward-permission change; new transfers still require current access. Editing is rejected while a persistent transfer journal remains, so an editor cannot pause recovery and then fail every Save. Failed chest-unassignment saves retain staged rules. Inventory errors have a separate persistent message area; resource-slot help now states clearly that one stack is used per trip and the other slots are reserved for future batching.

Both multiplayer participants need 0.3.1. Native metadata/count regression, recovery identity, domain and installed game API-contract checks pass; live multiplayer/UI validation remains pending.


## 0.4.0 recruitment noticeboard

Both multiplayer participants need NPC Quartermaster 0.4.6. Build the sign-based **Recruitment noticeboard** with Hammer → Furniture at a workbench; it costs 10 Wood. It starts paused. Light a fire within 10 metres, open the board with E, choose **Food offerings**, and use its native two-slot inventory to place three Raspberry. Close the offerings, then choose **Start recruiting**. Offerings lock while recruitment is active or a traveller is waiting.

The board pays for one invitation. A traveller may arrive after a random 2–4 minutes when any player is within 60 metres and conditions allow a safe reachable arrival on land 24–32 metres from the board. A raid, missing nearby lit fire, no nearby players, or the three-settler recruitment budget holds arrival until conditions clear. The budget remains three settlers attributed to each contributor, including existing NPCs and pending recruits; it grants no command privileges. Each board has at most one waiting visitor and a 10-minute cooldown beginning at arrival. A traveller waits up to five minutes for a response.

Use the visitor's E interaction: **Welcome**, **Not now**, or **Decline**. Any nearby player with normal ward access can Welcome or Decline. Welcome turns that same traveller into a settler with home at the board, sorting paused, and empty equipment. Open the existing NPC panel to assign chests and choose **Inventory & equipment** to give actual gear directly. **Not now** leaves the invitation open while the traveller waits; **Decline** sends the traveller away. Any nearby player can pause or resume recruitment; the paid invitation, attribution and remaining wait are preserved. Destroying the board sends its visitor away. Recruitment actions do not modify the existing resource cargo format.

The friend release archive is named `NPC-Quartermaster-0.4.48-friend.zip`. Manual noticeboard runtime tests have not been run; placement, land arrival, wait and cooldown behavior, overlapping boards, save/reload, sponsor disconnects, ownership, and multiplayer interactions remain acceptance work in [TESTING.md](TESTING.md).

## 0.4.1 shared base NPCs

Any nearby real player can give commands. Contributor IDs remain only for recruitment accounting. Paid invitations retain their original budget when a different player resumes or welcomes. Pending welcomes retain stable player IDs across disconnects. Management opens only after the local welcome conversion has replicated.

The former host-loading limitation is addressed in 0.4.2 below. Live multiplayer acceptance remains pending.

## 0.4.2 distant-base recruitment and synchronization fixes

The host now scans persistent board records instead of only its loaded board objects. A nearby peer checks the lit fire, safe land, collisions and native path; the host revalidates the current invitation, player presence, raid state and population before creating one traveller. Its simulation is handed to that nearby peer immediately. Superseded, late or mismatched route replies cannot spawn a traveller.

Payment uses the acknowledged closed owner's native inventory snapshot. The host writes native inventory bytes even when it has no local Container object. Rejected open/non-owner claims leave that owner's inventory and ownership intact. Timed-out requests cancel payment while retaining the offering lock until cancellation is acknowledged. The source revision accompanies the snapshot, so a native state packet arriving after its RPC cannot override the payment with an older inventory.

Offerings remain locally locked until the committed inventory revision (or a later canonical revision) has replicated. Native inventory refreshes before entering use, preventing rapid Start → Pause → reopen from exposing consumed food. Welcome management waits for local conversion replication, with Escape/range/death cleanup and a bounded timeout. Existing companions, shared commands, cargo and donated equipment retain their formats.

Automated probe tests cover sender/board/request/arrival correlation, timeout, pause, existing visitors, invalid sites and inventory revisions. Existing native inventory metadata/count and Harmony API-contract checks pass. Live remote-base multiplayer, disconnect and save/reload tests still need play validation; see TESTING.md.

## 0.4.3 direct equipment inventory

Shift+E → Inventory & equipment opens the two native equipment slots directly. The extra preview and save-to-open action were removed. The management draft and multiplayer editor lease stay intact while native inventory is open. Close or Escape returns to management; item transfers are immediate and management settings remain staged. Movement out of range, death, shutdown and failed opens clean up input and inventory state. Equipment remains locked during defense or an unfinished transfer. Live UI and multiplayer validation remain pending.

## 0.4.4 NPC setup speech

NPCs explain missing setup through native overhead speech bubbles. Approaching within 6 metres prompts an NPC without a saved home once per unresolved issue for that client/session. A sorter enabled without assigned chests or destination rules explains that missing step too. Automatic speech is spaced between NPCs and suppressed during combat, guarding, menus, chat input and inventory. Interacting or opening Settler management can request a setup hint; repeated hints have a 30-second cooldown. Requested hints also appear as a top-left message so they remain readable beside a management panel. These are text bubbles, with no voice audio.

Nearby NPCs without homes appear in the chest picker as **Set home first**. Selecting one explains how to set and save home; it does not bypass the 30-metre work radius or assign an invalid NPC. The home button now says that the choice remains staged until Save changes. Dialogue is local presentation only, does not modify saves or issue work orders, and resets its reminder after the underlying issue resolves. All participants need 0.4.4; live bubble placement and multiplayer UI acceptance remain pending.
## 0.4.5 storage UI clarity

The home banner leads setup; sorting and defense choices enable once a home is selected. Home stays staged until Save. Chest management shows an actionable missing-home explanation with Open Settler management, or a clear no-eligible-NPC message. Unassigned chest panels are compact and expand when rules can be edited. Opening Settler management discards pending chest edits, as labelled; chest naming can be saved separately first.

Rule counts update as categories/items change, and edited rows show Pending. The footer distinguishes pending edits from unchanged settings. Category and item rows have larger clickable areas and selection backgrounds. Selected individual items remain visible above other search matches, including unavailable prefab rules so they can be removed. Distances use the selected home and are hidden when home is unset.

The native chest footer shows its quartermaster and a compact rules summary (Mixed source for no destination rules). It still measures the actual native grid, keeps slots untouched and falls back to header/shortcut placement when vertical space is limited. All peers need 0.4.5. Build and automated regression checks pass; native visual, larger-storage and multiplayer acceptance remain pending.
## 0.4.6 multiplayer guest identity

Guest identity now comes from the connected peer's replicated character ZDO using the same playerID field as native Player.GetPlayerID. The obsolete ZNetPeer.m_playerID field remains zero in current sessions and previously caused valid guests to fail recruitment, chest ward/access checks and shared orders. Recruitment peer selection uses the same corrected identity. Requests still require a connected real player, proximity and normal ward access; no ownership or player-supplied identity bypass is added.

Recruitment errors distinguish missing board replication, unsynchronized identity, distance and ward access. Rejected board actions log the board reference and reason on the host. Failed chest editing keeps the original error and offers Retry editing instead of leaving a misleading empty rules panel or replacing the error when Save is clicked.

All participants need the same release. The 0.4.6 guest identity fix remains included. Release 0.4.7 makes canonical NPC configuration authoritative for assignments; marker changes require the current chest owner acknowledgement and retry, with a five-second repair pass. Client editor state no longer depends on a direct client-to-client peer link; the server disconnect and lease-expiry checks control lock release. Configuration commits are serialized per NPC and stale acknowledgements are validated against the requested NPC, payload and revision. For welcome, the host persists the accepted payload before clearing the board invitation or reporting success. Live multiplayer acceptance remains pending; follow the focused 0.4.7 checklist in [TESTING.md](TESTING.md).

## Settlement alarm bell — 0.4.9

Build **Hammer > Furniture > Settlement alarm bell** at a workbench for **10 Wood + 2 Bronze**. Press **E** to ring it; any nearby player with ward access can do so. Settled NPCs whose configured home radius covers the bell respond, even if another player recruited them. Unwelcomed travellers do not join. The bell uses a procedural bronze model, matching frame/bell colliders, and a spatial bell sound.

Ring again to cancel. The bell automatically cancels after ten consecutive clear seconds, checking enemies near the bell and throughout the affected home radii. The simulation owner needs fresh host data and players observing those home areas; unloaded or unobserved areas cannot be declared clear. Ownership changes restart the clear timer. Overlapping bells remain active until the last relevant alarm ends. Removing a bell also releases its alarm.

Alarms pause sorting through a separate saved control flag: they preserve rules, enabled/paused state, cargo and the original follow player. Transfers and open management/inventory sessions finish first. Following resumes when the original player is available, including after reconnect. NPCs already under a manual Defend Home order keep that order after the bell stops. Explicit `npc defend`/`npc continue` orders override current alarm control for that NPC; a later new alarm can rally it again.

NPCs show nearby speech bubbles and an attention message when home is missing, equipment is broken/incompatible, a session is preventing defense, they are unarmed while engaging, or they make no attack/approach progress for 30 seconds. Messages repeat only after that problem resolves. Unarmed NPCs use fists; no weapon is conjured. Cancel defense before opening the NPC equipment inventory to donate or repair gear. The menu's manual Defend Home command still waits for Continue; automatic stand-down applies to bell alarms.

Build and automated checks pass. Bell placement, rendered materials, sound, combat navigation and two-player ownership/reload behavior still require live acceptance testing.

## Configurable home radius — 0.4.10

Shift+E the NPC, enter **Radius (m)** beside Home, then **Save changes**. Each NPC can use 10–200 metres independently; old configurations retain 30 m. Cancel discards staged edits. Nearby chests refresh immediately using the draft radius. Assignment eligibility, sorting, defense boundaries, resting seats and home alerts use the saved radius. A bell rallies an NPC when the bell lies inside that NPC's radius, so no second radius needs to be kept in sync.

To shrink the radius, first unassign chests that would fall outside it; Save explains this if needed. End defense before changing the home radius. Larger radii do not force Valheim to stream distant objects: unloaded chests wait until the area loads. The bell only automatically declares a base clear once every relevant native zone has loaded its objects; with a very large unobserved area, ring again to cancel manually.

## NPC food and sorting cargo (0.4.14)

Open the Settler management panel with Shift+E, then **Inventory & care**. The four fixed slots are Weapon, Shield, Food, Cargo. Drag an edible food stack into Food; potions and non-food consumables are excluded. Only the chosen Food stack is consumed, never food being sorted in Cargo or stored in chests.

An injured NPC eats one item when it has no active meal and is out of combat. Healing follows that food's native regeneration rate (per ten seconds), doubled while resting. Healing resumes ten seconds after damage once no enemy is targeted. An active meal expires during combat; inventory editing and transfers pause care processing. Food, cargo, and remaining meal duration are saved; reloads do not grant offline healing or consume another meal while one is active.

Drag sorting cargo back into your player inventory, including partial stacks. Cargo is extraction-only; arbitrary player deposits are rejected. Removing it cancels the previous delivery and rescans the remaining work. Full player inventory leaves the remainder on the NPC. Equipment and Food stay separate from the sorter cargo. Existing two-slot NPC inventories migrate on the current simulation owner with their saved cargo preserved.

All players need **0.4.48**. The shared inventory editor lock excludes active transfers and combat; after multiplayer ownership changes it waits for a fresh native inventory packet before accepting edits. Sorting transfers retain their recovery journal, and cargo changes update the native inventory and sorter cargo projection together. Player inventory moves use the native game persistence lifecycle; automated checks do not establish crash-atomic saves across separate player and world files.

## Shared source / dump chests (0.4.16)

Open a chest's **Manage storage** menu (or Shift+E), choose **Shared source / dump • Any settler** in **Used by**, then Save. No NPC assignment or rule setup is needed on the dump chest. Any settler with Sorting enabled and a home radius covering it automatically collects items for which that NPC has an assigned destination rule. Other items stay in the dump chest. Shared sources never receive sorter deliveries. They appear in Nearby with a Shared source label.

Choose an individual NPC instead to make a private source/destination chest. No category/item rules means only that NPC uses it as a mixed source, preserving existing behavior. Selecting rules makes it a destination. To convert an already-assigned chest to shared, choose Unassigned and Save first; reopen and select Shared source. Unassigned ordinary chests remain untouched. Existing assignments are never automatically made shared.

Chest source mode is saved on its native ZDO. The host validates proximity, ward access, revision and absence of assignments/transfers; the chest owner writes it. Save waits for the host to observe the actual native packet. Late write confirmation retains a gate until a native packet proves the result. Shared pickup uses the existing short chest reservations and immutable transaction journals, so workers take turns; it does not coordinate destination storage between NPCs. A stale pre-journal lock on a shared source is included in host recovery after reload.

All participants need 0.4.48. Live multi-worker pickup and save/reload validation remain acceptance checks in TESTING.md.

## Idle dancing and host antics (0.4.22)

Idle settlers occasionally release their seat, stand up and dance for 6–10 seconds, then return to normal resting. The first opportunity is randomly scheduled after 45–100 seconds; later breaks are 70–150 seconds apart, and only happen while resting without work, a follow target, combat or pending seat claim. New work, orders and defense interrupt the dance. Dancing does not grant the resting healing bonus. Scheduling runs only on the simulation owner; replicated animation state is shared with nearby players.

Private host control: look at a welcomed settler within 8m and press **Ctrl+Shift+E**. This shortcut is deliberately absent from normal hover text. The host can pick a connected, loaded player by name, type a plain-text phrase up to 120 characters and choose **Follow & say**, **Say phrase**, **Dance**, **Cheer**, or **Stop & resume**. A follow act lasts 60 seconds and speaks once on reaching the player (within 4m). Speech is a nearby text bubble, not synthesized audio. Dance lasts 8 seconds; cheer lasts 4. Dance/cheer can interrupt walking during an active follow act without extending that follow lifetime.

The host restriction is checked by the server, not just hidden by the UI; other players retain all ordinary settler commands. Temporary acts pause sorting and preserve cargo. Stop & resume explicitly starts storage, even if the act already expired. Expiry restores the previous sorting or following mode unless a newer normal order replaced it. Resuming storage clears temporary rest/follow/movement state, rescans immediately and walks home when away. Unloaded previous follow targets are retained as deferred persistent IDs. A target disconnect, combat, ordinary orders or defense cancels/intercepts the act. Editing/inventory transfers and defense block starting new acts. Existing transfer journals are never bypassed. Missing-chest cleanup defers until the brief act finishes, so its revision guard can restore work safely. Matching 0.4.48 is required for everyone.

State and speech use the owner's native ZDO, with operation IDs, revision checks, finite request deadlines and host native-packet confirmation. Delayed command writes retain their gate until read-only owner probes prove the result. These code-level and automated checks do not establish live multiplayer animation correctness.

## Chest-owned rules (0.4.25)
Category/item definitions live on each chest ZDO under a versioned key. Settler schema2 configuration contains only chest IDs, alongside home, work mode and access settings. Runtime sorting reads the chest definitions; there is no second persisted rule copy on migrated settlers.
Unassignment/death clears only the reverse assignment marker. Select a replacement settler to reuse the same chest rules. Shared source mode keeps dormant definitions but still accepts no automated deliveries.
Existing live schema1 settlers migrate by confirming actual chest-owner packets before replacing their config with references. Unresolved legacy definitions remain protected until relinked; relink and Save before editing their contents. Rules already erased by an older release require recovery from a previous save.
Editor grants include a host-authored canonical snapshot. Only explicit rule edits can overwrite definitions, and their base snapshot must match current chest data. Untouched rules are taken from the host even if a guest lacks the chest packet. Chest writes use monotonic sequence/operation checks so older RPCs cannot undo newer edits.
Multi-chest saves apply chest definitions first and then settler references. They are not a cross-object atomic transaction: an interrupted save may have applied some chest edits; reopen and inspect them. No chest inventory ownership is claimed and no item contents are rewritten for rule edits.


Settlers open ordinary placed doors and gates during walking/following/defense. Only doors they opened automatically close, once the opener has passed and the doorway is clear. Player use cancels automatic closing. Key doors and one-way doors are excluded; ward access uses the settler's current work access identity. Sorting/home routes may approach an accessible closed door as an intermediate waypoint, then replan after opening; reaching that waypoint does not authorize inventory transfers. A noticeboard still requires a valid arrival route before spawning a traveller; automatic door use does not bypass the recruitment route validation. Real door traversal/animation and simultaneous host/guest operation need live validation.

Chest-name saving captures chest-name text when Save is clicked and waits for the new native chest name and operation marker on both host and requesting client before reporting success. Concurrent and delayed renames use an owner-validated revision; failed confirmation retains the UI draft.

Map markers show recruited, living settlers; travellers awaiting recruitment are excluded. The host snapshot refreshes every three seconds and nearby positions every second. Unloaded settlers use the host's saved position. The marker is gold and labelled Settler plus the settler name. Rename/death/removal update automatically; no fog exploration is changed. Local BepInEx setting Map.ShowSettlers (default true) hides these markers without changing other players' preferences. Map layout, live host/guest marker timing and world switches need in-game verification.


## Settlement overview (0.4.39)
Press F7 outside other menus to open the settlement overview. Both players can view it; it does not acquire an editor or pause settlers. Search by name, filter settlers needing attention, and select a settler to see reported activity, health, chosen food/healing meal, sorting cargo and scrollable storage problems. Missing Home is shown as an actionable problem.

Locate settler and assigned-chest buttons open the map with a temporary 20-second marker. Nearby selected settlers also highlight the chosen chest in the world. Unavailable chest locations are disabled. A ! beside a chest means its name appears in the report; identical names can match multiple chests. Reports update every three seconds while open, with a shared two-second host cache. Distant positions and activity are the last state reported by their simulation owner. Expired reports clear after 15 seconds. Viewing never changes inventories, chest assignments, or working modes. F7/Escape closes and restores input. Configure Interface.SettlementOverviewKey in BepInEx if F7 conflicts with another mod. All players need 0.4.48.





## Farming

Open settler management, switch the role to Farmer, and set Home and its radius. Choose an unassigned chest as the seed supply. Stock it with the planting items you want the settler to use. Assign a separate destination chest to that Farmer with rules for surplus produce. Select Farming and Save changes. Linking the seed supply reserves it for farming. Unlink it to use it for sorting.

Farmers tend supported player plantings within the normal home radius. They use each plant's original planting recipe, position, and rotation, so mixed plantings need no plot marker or crop selection. A plant with missing seeds, an unsafe replacement spot, or insufficient delivery space stays standing. Farm cargo uses the normal transfer and equipment screens. Farmers tell nearby players which planting items are missing or when the seed chest is full. F7 shows the same messages in the settler report.

All harvested seed items go to the linked seed chest. Harvested produce used by a supported planting recipe fills a reserve in that chest. The target is one item per loaded crop that uses it, with a minimum of three per item. Growing and mature crops count. Farmers using the same seed chest count each plant in their combined work areas once. This includes carrots, turnips and onions for their seed crops. Surplus follows the Farmer's regular chest rules. Start the loop with some planting supplies and plant both crop forms when they are available. Farmers try mature seed-producing crops first. A Seed-onion uses a whole onion and returns its seed yield to the linked seed chest. If a destination fills during a trip, the Farmer keeps undelivered items in cargo until it can retry or a player takes them out.

Install before crops mature to record their planting provenance. Manually harvest and plant one batch of crops that were already mature before installation. The first version handles Cultivator recipes that use one planting item and mature into a one-time harvest with one item type. The host owns both the settler and the crop during replacement. When a guest owns either, farming asks for a handoff once the host can simulate the farm. Active inventory transfers and editors delay the settler handoff. The seed chest can use normal network ownership and journaled transfers. Existing settlers start as Sorters.

When the farmer has no ready crop job, they can collect honey from accessible player-built beehives inside their work radius. The harvest chest can receive honey with the Farming category. A specific Honey rule takes priority. If the destination cannot fit the harvest, the honey stays in the hive.
