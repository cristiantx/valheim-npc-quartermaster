# Valheim NPC Companions test checklist

Current release: 0.4.26. All multiplayer participants need the same patch version. Release 0.4.6 fixed guest player identification; 0.4.7 addresses canonical assignment authority, editor lease handling, stale acknowledgements, and welcome persistence; 0.4.8 adds stable chest identity recovery for native world version 41 ZDO ID remapping. Runtime migration and reload validation have not been performed. Run in a new local test world with this mod and its dependencies. Thunderstore's regular profile uses regular saves unless `-savedir` is configured; use a separate local world. Do not infer multiplayer verification from compilation or automated tests.

## Automated checks

From PowerShell 7 in the project directory, build the mod with `./Build.ps1`, then run `./tests/Run-Tests.ps1`. The runner compiles `SortingDomain.cs`, `TransferRecovery.cs`, and the two framework-free test sources in PowerShell, then reflects into the rebuilt mod and installed Valheim managed assemblies to call the actual `Inventory`, `ItemData`, and `WorldAccess` methods. The inventory check performs a partial move and checks item count conservation, quality, durability, variant, crafter ID/name, world level, picked-up and cheated flags, and custom data; it also confirms distinct custom data never merge. These tests run without the game or Unity UI, but need the installed game's managed DLLs and local mod dependencies. The other tests cover category classification, strict item-rule precedence, source-only behavior when no rule matches, no churn for correctly assigned items, and transaction recovery for before, mixed, after, equal, and unknown snapshots. Automated coverage cannot verify NPC navigation, chest access, network ownership, or actual save recovery.

## Single-player setup and controls

- [ ] Launch the **NPC Mod Test** Thunderstore profile with **Modded** and create a new local character and local world.
- [ ] Confirm the log reports the plugin and prefab registration without errors.
- [ ] `npc help` lists commands; `npc spawn Bjorn` works in-world; `npc status` lists nearby mod companions; `npc remove` removes only the nearest one.
- [ ] `npc manage` opens management for the nearest companion; Shift+E opens the same panel in range; E toggles follow/stay.
- [ ] Rename in the panel and verify the displayed name updates after save/reload.
- [ ] Set home and verify the displayed radius is 30 metres. Confirm an out-of-range chest cannot be added.
- [ ] Add a placed vanilla chest, assign multiple categories, and save. Reopen the panel and confirm the rules persist.
- [ ] Add item-specific and category rules for the same item. Confirm the item-specific destination wins regardless of category chest ordering.
- [ ] Mix Wood, Stone, and Iron in an assigned input chest; configure only a Wood destination. Confirm Wood is delivered, Stone and Iron remain untouched, and neither produces a blockage or notification. With only unruled items remaining, confirm the NPC reports idle.
- [ ] Add an individual Iron rule without a Metals category rule. Confirm Iron sorts while Copper stays untouched. Remove all destination rules and confirm no fresh pickup or missing-rule alert occurs.
- [ ] Remove a carried item's last destination rule mid-trip. Confirm cargo is retained and the panel requests a new rule; restore a rule and confirm delivery resumes.
- [ ] Put a stack in its winning destination. Confirm it does not churn between chests after repeated scans or reloads.
- [ ] Check that graves, carts, ships, and personal chests are excluded; protected chests require ward access.
- [ ] Confirm a nearer ineligible, unreachable, or full chest is skipped for the nearest reachable eligible chest with capacity.
- [ ] Test partial stack movement when the destination has room for only part of a stack. Confirm stack counts and item totals remain correct.
- [ ] Repeat the partial transfer with a modded item carrying custom data. Confirm quality, durability, variant, crafter, world level, picked-up/cheated flags, and every custom-data key/value remain intact; items with differing custom data must not merge.
- [ ] Stage rule edits and choose Cancel; confirm committed rules remain unchanged. Stage edits and choose Save; confirm they persist.
- [ ] Start and Pause after draft edits; confirm the draft is saved before activity changes.
- [ ] With no matching destination rules, confirm resources stay in the source chest and a missing-destination problem appears.
- [ ] E-toggle follow/stay while the NPC carries cargo; confirm sorting pauses and cargo remains intact.
- [ ] Trigger a nearby blocked transfer. Confirm retries occur on the expected cadence, the timeout ends the attempt, and a nearby alert does not repeat until the blockage clears. Confirm distant blockage does not alert.
- [ ] Save, quit, and reload. Verify NPC, home, rules, pause state, and cargo remain consistent without duplicates.
- [ ] Change chest rules while cargo is held; confirm previously collected cargo follows newly saved rules and correctly stored items do not churn.
- [ ] Kill the NPC and separately remove it while carrying cargo. Confirm cargo drops in a recoverable form with correct item counts.
- [ ] Leave and re-enter the loaded area and verify the companion resumes without duplicate drops or transfers.

## Two-player host and guest

- [ ] Both players run matching game, BepInEx, Jötunn, and mod versions.
- [ ] Guest joins a host-created test world and sees the same NPC, home, shared rules, pause state, and cargo.
- [ ] Host and guest each issue follow/stay orders. Both clients observe the same behavior and sorting pause.
- [ ] Host and guest each rename in the panel and confirm the shared name.
- [ ] Host edits rules; guest attempts simultaneous edits. Confirm only one editor can commit at a time and the lock releases after timeout/disconnect.
- [ ] Guest changes chest rules on chests they own/placed while the host is away. Confirm the shared configuration still applies when the host returns.
- [ ] Disconnect during a chest pickup/transfer, then reconnect. Confirm no item duplication or loss and that recovery preserves unknown external state.
- [ ] During transfer, verify the chest owner acknowledges preparation before chest inventory changes. Confirm the chest lock/journal stays active until the worker receives and acknowledges finalization, then releases.
- [ ] Repeat transfer and reconnect tests with a ward owned by another player, a permitted player, and the ward owner. Confirm eligibility matches canonical ward access records after ownership changes.
- [ ] Guest leaves/rejoins while NPC cargo and chest contents exist; verify both remain consistent without duplicate NPCs or transfers.
- [ ] NPC death and host removal while guest is nearby drop cargo exactly once and recoverably.
- [ ] Host removes the NPC; it disappears for both clients and remains removed after world reload.
- [ ] Missing or mismatched mod versions are rejected by compatibility checks.

## Failure notes

Record exact action, expected and observed result, host or guest, game/mod versions, and relevant `BepInEx/LogOutput.log` lines. For item movement, note source and destination prefab names and stack counts before and after. Keep the test world separate from valuable saves.

## Chest menu acceptance (0.2.2)

- [ ] Open each eligible chest type and confirm Manage storage is visible and clickable without covering native controls. Confirm it is absent for carts, ships, graves, personal chests, and inaccessible wards.
- [ ] Manage storage closes the inventory and opens the selector; Shift+E on the chest reaches the same selector.
- [ ] Set a name, reopen the selector/helper panel, and verify the name persists through reload and appears for another player. Cancel native name input; clear name with blank text.
- [ ] Choose a helper, edit multiple category and individual rules, and Save. Confirm ownership is assigned only after Save; Cancel leaves an unassigned chest unassigned.
- [ ] Edit an assigned chest while standing near the chest and farther than eight metres from the NPC. Confirm save and keepalive work inside its 30-metre home radius.
- [ ] Confirm chest-only saves preserve NPC name, home, running state, access identity, cargo, and every other chest's rules.
- [ ] Confirm a chest cannot belong to two helpers; Unassign NPC releases it before another helper can claim it.
- [ ] Two players edit the same NPC through different chest/full panels: one editor wins and the other gets a useful message.
- [ ] Close with Cancel/Escape, walk out of range, reload, disconnect, and destroy the chest during naming/editing. Confirm controls return and no new assignment is committed.


## 0.2.3 navigation regression

- [ ] Assign Wood category to a destination and put Wood/Finewood into mixed input. Verify both reach it.
- [ ] Test chests against walls, on floors, and beside furniture with an open approach; verify NPC reaches interaction range without needing to enter the chest collider.
- [ ] Test a stair-connected chest directly above the NPC; verify it follows stairs instead of stopping at matching horizontal coordinates.
- [ ] Test disconnected floors, blocked routes, out-of-home-radius chests, and denied wards. Verify the exact named chest and failure reason are displayed; resources remain unchanged.


## 0.2.4 female appearance acceptance

- [ ] Restart profile and verify existing helper becomes a female Viking with hair, no beard and rag clothing. Verify name, home, rules, cargo and state remain intact.
- [ ] Spawn a new helper and verify the same appearance, successful initialization log, and no Player gameplay component errors.
- [ ] Verify idle/walk/run, follow/stay, chest trips, hover targeting, equipment joints and death cargo drops; verify no skeleton bone-shatter effect.
- [ ] Verify both players see the same model/hair/clothing across ownership transfer and reload; watch for invisible body, T-pose, broken animation events or stale eye/feet references.
- [ ] If appearance falls back, capture the Human NPC visual unavailable log for diagnosis.


## 0.2.5 removed-link acceptance

- [ ] Destroy assigned source and destination chests outside a transfer; close management, wait at least five seconds, reopen and confirm links disappear.
- [ ] Walk away enough to unload assigned chests and return; confirm links and rules remain.
- [ ] Reload a world containing already destroyed chest references; verify stale links clear while loaded and unloaded valid links remain.
- [ ] Destroy a destination while NPC carries resources; verify cargo remains and remaining matching rules are reconsidered.
- [ ] Keep another player editing while a chest is destroyed; confirm cleanup defers until editor release without overwriting staged settings.
- [ ] Exercise ownership handoff and pending journal recovery; confirm cleanup defers until safe and doesn't duplicate or drop cargo.


## 0.2.6 home defense acceptance

- [ ] Set NPC home, equip Club/Bronze/Iron/Silver/BlackMetal/Mistlands/Ashlands weapons, and issue npc defend. Verify matching canonical melee tier and capped quality without consuming the owner's item.
- [ ] Repeat with bows/staves and with a shield-only loadout. Shield alone must use unarmed/wood fallback, identically for host and guest.
- [ ] Verify home-area hostile creatures are attacked; players, tamed allies, passive animals and structures are not targeted. Enemy leaving home radius is dropped, and NPC returns inside radius.
- [ ] Order defense while carrying storage cargo; verify cargo and chest contents stay unchanged until npc continue resumes delivery. No autonomous resumption after combat.
- [ ] Confirm E and Start sorting cannot end defense; any nearby player can Continue. Both players must be able to give guard/continue commands.
- [ ] Full panel saves staged changes before guard/continue order; console busy transfer/editor/recovery requests return useful retry message.
- [ ] Reload and transfer simulation ownership repeatedly, including guard-continue-upgrade-guard on different peers. Verify canonical gear, persistent mode, cargo and rules remain consistent.
- [ ] Confirm death/removal releases ordinary cargo once, with no lootable copied guard gear or owner inventory changes.


## 0.2.7 idle rest and speed acceptance

- [ ] Leave an idle sorter/staying helper near free placed chairs or stools. Verify it walks to a reachable seat after three seconds and visibly sits facing the correct direction.
- [ ] Occupy or block all seats; verify ground sitting. Free a seat or place one later and verify subsequent search uses it. Exclude seats on ships and outside home radius.
- [ ] Add sortable resources while seated/on ground; verify scanning continues and helper stands, walks faster, and completes the trip without losing cargo.
- [ ] Trigger Follow, Defend Home, management and damage while resting. Verify immediate wake, restored collisions/gravity and no seated animation while walking.
- [ ] Two NPCs compete for one seat and player attempts to use it; verify no double occupancy. Test multiple free seats and refusals, then destruction and timeout cleanup.
- [ ] Reload/transfer ownership while seated or walking to a seat. Verify safe standing restoration, no stale chair pose, no permanent reservation, and no falling through floors.
- [ ] Compare speed feel on open ground, indoors and stairs; verify walking/run animations remain coherent and hostile attacks still damage resting NPCs.


## 0.2.8 UI release acceptance

Required version: both multiplayer participants use NPC Quartermaster 0.2.8. Status: code/build verification may pass, but native Valheim visual and control validation is pending. Use a new local test world first. Repeat the chest layout cases with vanilla large wood, reinforced, and blackmetal chests, then with a mod that expands the chest grid. Test several UI scale settings, including the smallest supported scale and narrow window sizes.

- [ ] Open each chest type and verify the Manage storage button is positioned from the visible inventory grid bounds. It must not cover slots or change the grid dimensions/slot positions.
- [ ] When the footer layout fits, verify only the decorative chest frame extends and the native chest controls and items retain their geometry.
- [ ] Add/remove grid rows with the expanded-grid mod while the chest is open. Confirm layout follows the final grid size and does not overlap slots, Take All, or Stack All.
- [ ] Reduce available screen height until the footer no longer fits. Confirm the header fallback stays clear of the item grid; when no safe height is available, confirm Shift+E on the chest still opens management.
- [ ] Use an extremely narrow window where no native button fits. Confirm the chest remains usable and Shift+E opens the editor.
- [ ] Change UI scale while a chest is open. Confirm the button, title, grid, footer, and hit targets remain aligned after the layout updates.
- [ ] From the native chest button and from Shift+E, open the same chest editor. Verify chest name, NPC assignment, category toggles, searchable item names/icons, and current selections appear together.
- [ ] Stage a chest name, NPC assignment, category, and item change. Cancel and reopen; confirm none of the staged changes were committed. Repeat with Save and verify all four persist.
- [ ] Search by localized item name, prefab name, and category. Select and deselect results, scroll long result sets, and verify icons stay with the correct item rows.
- [ ] Open the full NPC panel with many assigned and nearby chests and many item entries. Search and scroll both lists; confirm behavior controls remain staged and the separate Save/Cancel footer remains accessible.
- [ ] Stage Sorting, Paused, and Defend Home changes in the NPC panel. Cancel and verify the current behavior remains; Save each permitted transition and verify it applies once.
- [ ] Close each editor using its close control, Escape, Save, and Cancel. After every close, verify mouse/keyboard input returns to the game, player movement and chest controls work, no invisible panel blocks clicks, and the NPC/chest editor lock is released.
- [ ] While saving, verify controls cannot be changed twice; after completion or a recoverable save error, confirm the UI is usable and staged values follow the displayed success/failure message.
- [ ] Repeat Save/Cancel and open/close checks as guest and host. Verify shared name, assignment, rules, and behavior update on both clients without leaving either client's input blocked.


## 0.2.9 appearance acceptance

- [ ] Open NPC management and chest storage management; verify the gold silhouette is readable and does not cover fields or buttons at different UI scales.
- [ ] Spawn several NPCs in a test world. Verify male and female models, varied hair/colours and beards for male presets. Random selection can repeat; six spawns do not guarantee all six presets.
- [ ] Rename the NPC and configure storage. Verify the look is unchanged and clothing, guard weapons and tasks still work.
- [ ] Save/reload, reconnect and transfer simulation ownership with another player. Verify each NPC keeps the same model, hair, beard and colours on both clients.
- [ ] Verify companions created before 0.2.9 keep their appearance, names, cargo and rules.
- [ ] Check idle, seated, walking and fighting animations with both models. Watch the BepInEx log for cosmetic-fallback warnings.


## 0.3.0 inventory and equipment acceptance

Both host and guest must use NPC Quartermaster 0.3.0. Automated `EquipmentRules`, native inventory metadata/move, guard weapon predicate, and Harmony parameter-contract checks pass; native Valheim UI transfers and multiplayer ownership paths still require live manual play.

- [ ] Open **Inventory & equipment** from NPC management. The native two equipment slots open immediately, without a preview or save step. Cargo remains unchanged and visible in management status.
- [ ] Hover empty and populated resource/weapon/shield slots. Verify item icon, localized name, stack, quality, tooltip/description, and empty-slot message. Confirm resource slots cannot be manually changed.
- [ ] Stage a name/home/rule change, open equipment, then close it. Confirm the management draft remains unchanged and can still be saved or cancelled.
- [ ] Transfer actual gear without saving management. Cancel the management draft afterward: gear stays transferred, while name/home/rule edits are discarded.
- [ ] Drag and shift-click a real one-handed melee weapon and shield between player inventory and the NPC's native two-slot inventory. Verify transfers happen immediately, each item exists exactly once, and quality, durability, variant, crafter fields, world level, custom data, and other metadata remain attached.
- [ ] Verify there is at most one melee weapon and one shield. Confirm unsupported bows, magic weapons, food, resources, armor, and a second item for an occupied slot are rejected. Remove the current item before giving a replacement.
- [ ] Give a two-handed melee weapon with an empty shield slot and verify it is accepted. Try to equip a shield beside it; confirm the combination is rejected. Remove the two-handed weapon before testing a one-handed weapon plus shield.
- [ ] Close the native equipment inventory normally, then repeat with Escape, leaving interaction range, NPC death, and ownership handoff. Confirm the UI closes when appropriate, the equipment lock releases, controls return to the player, and gear stays canonical without duplicates or drops.
- [ ] Try to open/change equipment during Defend Home. Confirm the native equipment inventory remains locked until any nearby player chooses Continue; the guard cannot mutate canonical gear while it is being edited.
- [ ] Defend with a donated one-handed melee weapon and shield. Confirm the NPC uses the donated weapon, raises the shield and blocks reactively against melee attacks, and persists shield/weapon durability. Verify the player's matching gear is unaffected.
- [ ] Defend with a two-handed weapon and no shield. Confirm its native attack works. With no donated weapon, confirm the NPC guards unarmed and old temporary magical/guard proxy gear is cleared. Test an unarmed shield as the only item.
- [ ] Save/reload while equipped and while guarding. Confirm canonical weapon/shield, quality, durability, metadata, guard state and resource cargo persist; temporary combat copies do not become extra loot or inventory items.
- [ ] Repeat gear giving, replacement, defense, Continue, save/reload and owner handoff with a second player. Confirm both clients see one canonical set of equipment and consistent durability/guarding.
- [ ] Kill the NPC and separately use `npc remove` while it holds equipment and resource cargo. Confirm canonical weapon, shield and cargo drop exactly once and no temporary combat proxy is duplicated.
- [ ] Open the equipment editor, then close the panel, leave range, disconnect, transfer ownership, or kill the NPC during each session. Confirm editor locks and guarded gear are cleaned up safely, without lost, duplicated, or prematurely dropped canonical items.

## 0.3.1 review regression acceptance

- [ ] Sort a stack beside a nearly full stack of the same item with different custom metadata, durability or variant. Verify total count is unchanged and those items remain separate.
- [ ] Interrupt a prepared transfer, revoke ward access, then reconnect. Verify only that recorded operation reconciles; subsequent transfers respect revoked access.
- [ ] Try opening management during recovery. Verify the retry message appears and the NPC can finish recovery without a panel blocking it.
- [ ] Stage rule edits, select Unassigned, and force a failed Save. Reselect the current NPC and verify staged categories/items are retained.
- [ ] Trigger an inventory Save error and move the pointer away from a slot. Verify the error remains visible.


## 0.4.0 recruitment noticeboard acceptance

Both host and guest must use NPC Quartermaster 0.4.0. Manual noticeboard gameplay has not been run yet; record failures instead of treating the build or older equipment tests as proof of recruitment behavior. Keep a new local world for the initial checks.

- [ ] Install `NPC-Quartermaster-0.4.0-friend.zip` in the guest profile and verify both clients show version 0.4.0 at startup.
- [ ] At a workbench, build the sign-based Recruitment noticeboard with Hammer → Furniture. Verify the recipe costs 10 Wood, place it, and confirm the board starts paused.
- [ ] With no lit fire inside 10 metres, try Start. Confirm recruitment does not begin and the board explains the missing condition. Light a fire within 10 metres and retry.
- [ ] Open the board with E, open **Food offerings**, and confirm it is the native two-slot inventory. Place three Raspberry, close that inventory, and start recruiting. Confirm the three items are consumed once when Start succeeds.
- [ ] Verify offerings cannot be opened, moved, quick-stacked, or taken while recruitment is active or a visitor waits. Confirm no offering is duplicated or consumed again by refresh/reload.
- [ ] Start an invitation, then let its contributor leave while another player stays within 60 metres. Confirm arrivals remain eligible. Move all players away and verify the paid invitation waits.
- [ ] Test a raid, extinguished/missing fire, and full three-settler population while an invitation is pending. Confirm each condition delays arrival without losing the paid invitation; clear it and verify recruitment can proceed.
- [ ] With conditions satisfied, record arrival time. Confirm the initial wait falls 2–4 minutes after Start. Verify the traveller appears on safe land 24–32 metres from the board without colliding with structures, water, steep ground, or inaccessible terrain, then follows a valid path to the board.
- [ ] Confirm the visitor waits no longer than five minutes, the board shows one waiting visitor, and a second visitor cannot spawn from that board during the wait.
- [ ] Use **Pause recruiting** partway through the wait. Confirm the paid invitation remains and the remaining wait is preserved; resume and verify it does not charge another three Raspberry.
- [ ] While active or waiting, try to edit offerings from the board and through native inventory operations. Confirm the lock protects them from changes.
- [ ] Open visitor interaction with E as the sponsoring Viking. Verify **Welcome**, **Not now**, and **Decline** choices. Not now leaves the invitation open during its wait; Decline sends the visitor away.
- [ ] Try the same visitor interaction as a non-sponsoring player. Confirm another nearby player with normal ward access can Welcome or Decline, without changing the original recruitment attribution.
- [ ] Welcome a visitor before the five-minute timeout. Confirm that exact traveller becomes the new settler, home is set at the noticeboard, storage starts paused, and equipment is empty. Open the existing NPC management UI, assign chests, then donate actual gear through Inventory & equipment.
- [ ] Decline a visitor and verify it leaves without becoming an owned settler. Wait through the 10-minute cooldown measured from arrival before starting another invitation at that board.
- [ ] Create three owned settlers including pre-existing NPCs. Confirm the board cannot recruit a fourth. With two existing settlers, start two nearby boards and confirm pending invitations/reservations cannot exceed the per-Viking limit.
- [ ] Place overlapping boards with separate offerings. Verify each board has at most one visitor, visitors are linked to the correct board and sponsor, and one board's pause, welcome, decline, or destruction does not adopt the other board's visitor.
- [ ] Destroy a board while its visitor waits. Confirm that visitor leaves and cannot later be welcomed through a stale board link.
- [ ] Save/reload while recruitment is paused with a paid invitation, while active before arrival, while a visitor waits, and during cooldown. Confirm offering counts, sponsor, remaining wait, visitor/board link, settler cap reservation, and cooldown are restored without charging twice or spawning a duplicate.
- [ ] With two players, disconnect the sponsor during the pending wait, then reconnect and return within 60 metres. Keep another player nearby and confirm arrivals remain eligible without the contributor. Repeat disconnect/reconnect while a visitor is waiting; another nearby player can resolve it.
- [ ] Verify neither new settler nor visitor changes the existing cargo format or duplicates existing NPCs, equipment, names, appearance, home, or chest rules during save/reload and ownership changes.

## Recruitment failure notes

Record both player roles, mod versions, board location, fire/raid/population state, Raspberry count, start/pause and arrival times, visitor identity, and relevant log lines. Note whether any player and the host were nearby and whether other boards had pending invitations.

## 0.4.1 shared-command acceptance

Both clients need 0.4.1. Live tests pending.

- [ ] Player A recruits; player B gives Defend Home, Continue, follow/stay, rename and storage orders. Repeat after A disconnects.
- [ ] Player B edits donated equipment and assigned chests after Continue. Normal ward access and one-editor locking still apply.
- [ ] Player B pauses/resumes A's paid invitation and welcomes or declines its visitor. No extra food charge or changed recruitment budget.
- [ ] Simultaneous orders report busy or apply serially; no duplicated equipment, cargo or settlers.
- [ ] Delay welcome replication: management opens after conversion, Escape cancels the pending panel, and timeout restores controls.
- [ ] Verify remote-base recruitment separately using the 0.4.2 checklist below.

## 0.4.2 remote recruitment regression acceptance

Both clients must use 0.4.2. Build and automated checks pass; live checks below remain pending.

- [ ] Host stays at a distant base; guest builds and funds a noticeboard outside the host loaded area. Start succeeds and exactly three raspberries are charged once.
- [ ] Guest stays nearby with a lit fire. A single traveller arrives on safe reachable land without the host visiting. Welcome opens management after conversion replicates.
- [ ] Start while host is nearby, then host leaves the area. Guest remains; arrival still proceeds.
- [ ] Immediately Start → Pause → reopen Food offerings, repeating under lag. Consumed food never reappears; resuming the paid invitation charges no additional food.
- [ ] Open offerings from another player during Start. Busy/non-owner rejection leaves inventory and current ownership intact; retry after closing.
- [ ] Delay route replies beyond ten seconds, pause/resume while one is pending, and disconnect the checking peer. Stale replies do not spawn; another nearby peer can retry the route.
- [ ] Delay ownership acknowledgements beyond ten seconds. Payment cancels safely, the temporary lock resolves after acknowledgement, and no food is consumed by a late reply.
- [ ] Transfer board ownership during a cancellation. After another player edits offerings, previous sources can reopen without a permanent local lock.
- [ ] Destroy a board during a pending route check. No orphan traveller spawns from that reply.
- [ ] Save/reload at a remote base before arrival, while paused with a paid invitation, and with a visitor present. No repeated payment, duplicate traveller or lost donated equipment/cargo.
- [ ] With lag, Welcome and immediately Escape, walk away or disconnect. No traveller panel reopens, controls restore, and the accepted NPC remains available through Shift+E.
## 0.4.3 direct equipment acceptance

Both clients need 0.4.3. Live UI tests pending.

- [ ] Shift+E → Inventory & equipment immediately opens player inventory beside two NPC slots. Drag/Shift-click melee weapon and shield in both directions.
- [ ] Close equipment with Escape and the inventory key. Management returns without overlapping windows or stuck controls; a second Escape closes management.
- [ ] Unsaved name, home, category/item rules and behavior survive entering/leaving equipment. Opening gear never auto-saves those settings.
- [ ] While one player changes equipment, the other gets an editor-busy response. After management closes, the other player can edit.
- [ ] Test busy/guarding rejection, native open failure, ownership handoff, range exit, death, disconnect and world reload. No stuck input, leaked lease or lost/duplicated equipment.

## 0.4.4 setup speech acceptance

Both clients need 0.4.4. Logic/cooldown tests pass; live checks pending.

- [ ] Approach Testonio without a home: a named overhead bubble explains Shift+E → Set home here → Save changes. Standing nearby does not repeat it constantly.
- [ ] Open chest management: Testonio appears as Set home first. Selecting him shows the same actionable explanation and cannot assign him until home is saved.
- [ ] Select Set home here without saving: the panel clearly says Home staged / Save changes. Cancel leaves home unset and the chest eligibility unchanged.
- [ ] Save home inside 30 metres, reopen the chest editor and assign him normally. Missing-home reminders stop.
- [ ] Start sorting with no assigned chests, or with source-only chests and no rules. The NPC explains the missing setup step once; valid category or individual rules clear it.
- [ ] Rapidly interact/open menus: repeated hints respect a 30-second cooldown. A resolved issue can prompt again if it recurs.
- [ ] Multiple NPCs space their automatic bubbles; combat, guarding, inventory, pause menus, console and chat input suppress automatic setup chatter.
- [ ] With both players, each sees local hints without duplicated network broadcasts or altered configuration. Reload/death/unload removes old bubbles; no dialogue changes resources or equipment.
## 0.4.5 UI clarity acceptance

- [ ] Missing-home chest setup names the NPC and opens management only within 8 m. Pending chest edits are visibly discarded when taking this link; Save can preserve its name first.
- [ ] With no eligible NPC, show a useful explanation. Unassigned chest view is compact; assigned rules expand without footer overlap at 900p/1080p and UI scaling.
- [ ] Missing home banner is prominent. Select home, then Save; cancel discards it. Sorting/defense enable after a home is selected.
- [ ] Toggle Wood: chest row count updates immediately, shows Pending. Revert edits: footer returns to No pending changes. Save and reopen: counts and rules match.
- [ ] Search unrelated text: selected specific items remain at the top and can be removed. Icons/category labels remain readable; entire row is clickable.
- [ ] Scroll a long list, then narrow search/remove rows: no blank viewport or jumping on ordinary category edits.
- [ ] Native chest footer shows worker and rules, or Mixed source. Test large/modded grids and header/shortcut fallbacks without covering slots.
- [ ] Rename/save/cancel, editor contention, NPC movement/death, equipment return and Escape restore controls. Check both multiplayer clients.

Automated regression checks pass. Live Unity rendering/input and multiplayer checks remain pending.

## 0.4.6 guest identity regression

- [ ] Guest joins fresh; host does not touch the recruitment board. Guest starts, pauses and resumes recruitment with both adjacent boards. Reserved food is charged only once.
- [ ] Repeat with host far away, board created by guest and host, reconnect and owner changes. Record exact specific error if either adjacent board still differs.
- [ ] Guest assigns a host-recruited NPC from chest UI, edits categories and saves; inspect NPC and chest views and reload.
- [ ] Guest can command, equip and welcome NPCs. Ward denial and distance checks remain enforced.
- [ ] Host holds editor: guest sees original busy reason and Retry editing; Save must not replace that reason. Release host editor and retry successfully.
- [ ] Unsynced identity/board produces specific retry guidance; these cases do not consume food or alter assignments.

Live multiplayer acceptance pending; native identity and automated regression suite required.

## 0.4.7 multiplayer state and acknowledgement acceptance

All participants must use 0.4.7. The friend archive is `NPC-Quartermaster-0.4.7-friend.zip`. Automated rule tests do not verify network delivery, ZDO persistence, inventory locks, or in-game recovery. Live validation has not been performed; the game installation is currently held by a locked backup.

- [ ] With three players, guest A opens and edits an NPC while guest B opens that NPC's equipment. Confirm A's editor lock remains active despite no direct peer connection between guests; B sees the busy response and cannot overwrite A's draft.
- [ ] Disconnect the editing guest. Confirm server-side disconnect handling clears the lock. Separately leave a client connected but idle beyond the editor timeout and confirm the lease expires. Reopen management from another player after each case.
- [ ] Have one guest open a chest editor while another saves an NPC assignment. Then open the chest again after assignment replication. The assignment shown by the NPC and chest views must match canonical NPC configuration.
- [ ] Save chest assignment changes while another request is pending. Verify marker updates are acknowledged only by the current chest owner, retries recover delayed acknowledgement, and the five-second repair pass converges both views. Hand the chest to a different owner and ensure an acknowledgement from the old owner cannot restore the stale marker.
- [ ] Save NPC configuration as guest A and attempt another change before the first acknowledgement arrives. Confirm per-NPC commits serialize and a delayed acknowledgement for the previous payload/revision cannot report success or overwrite the newer draft. Try a wrong NPC and mismatched payload response; both must be rejected.
- [ ] Welcome a visitor as a guest, then disconnect before the host has had time to flush the ZDO. After reload/reconnect, confirm the accepted welcome payload is persisted and the board invitation is cleared exactly once; no duplicate visitor or settler appears.
- [ ] Load an existing world containing assignments. Compare chest editor and NPC management views before and after reload on host and guest; all existing assignments must agree and remain intact.
- [ ] Repeat handoff, disconnect, delayed-ack and welcome tests with modest network delay. Record peer role, request/revision, owner, NPC/board identity, and log messages for any mismatch.

Live multiplayer validation is pending. Do not treat compilation, automated rule tests, or the archive name as proof these scenarios pass in game.

## 0.4.8 native-world version 41 chest-link recovery

All participants need 0.4.26; the friend archive is `NPC-Quartermaster-0.4.26-friend.zip`. Native world version 41 may remap ZDO IDs. The host creates and stores stable `qm:` GUIDs on linked chest ZDOs, validating against captured pooled-runtime identity data. If a client sees a chest without a stable GUID, it requests allocation and briefly shows **Syncing** while retrying. It must never derive or resolve a GUID from an old native-ID suffix; suffix data is diagnostic only, even when the session matches. Bootstrap hints are valid only in their creating session. Legacy numeric `session:rawID` links must never be resolved or pruned as stable identities. Existing-world tests below have not been run. Installation is still pending until the game is closed.

Configuration reports success only after the host receives the actual owner's native configuration packet, including chest name and stable GUIDs; foreign configuration must not be optimistically rewritten. A pending claim keeps its lock and retries after timeout. Marker acknowledgement also waits for the native packet, with no host-data revision floor or stale inventory rewrite.

Offline native ZDO Save/Load testing is blocked: `Utils` static initialization calls a Unity ECall, which cannot run in the offline harness. Pure-rule, current native API-contract, and inventory checks pass, but those checks do not substitute for a live save/reload cycle. Legacy recruitment links must be retained without auto-departing; legacy transfer journals must pause cargo intact until recovery.

- [ ] In a disposable backed-up test world, configure two chests with distinct categories and item rules. Stop the world normally, fully quit Valheim, then reopen and load it twice. Confirm native ZDO IDs change as expected while both assignments and every rule remain associated with the correct chest.
- [ ] Repeat as a guest owner with the host online. Confirm the host receives the actual chest owner's native config packet with the chest name and stable GUIDs before reporting success. No optimistic foreign config rewrite may occur; host and guest views converge after save/reload.
- [ ] With a client missing a chest GUID, confirm it requests allocation, briefly shows **Syncing**, then retries successfully. Change/reuse an old native ID in the same session and verify no GUID is inferred from the suffix; inspect diagnostics only if needed.
- [ ] Hold a pending claim through its timeout. Confirm its lock remains held and it retries rather than exposing a second conflicting claim. Confirm marker acknowledgement similarly waits for the native packet and never applies a host-data revision floor or stale inventory rewrite.
- [ ] Destroy a linked chest, then place a new chest that reuses a pooled runtime identity. Confirm the old link is not mistaken for the new chest and no unrelated rules attach.
- [ ] Test a legacy numeric `session:rawID` assignment. Confirm it is neither resolved to a guessed chest nor pruned merely because the chest is not currently visible.
- [ ] For an NPC management view showing **Unlinked**, choose **Relink chest** → **Nearby Link** → Save. Confirm the existing rules remain on the NPC and the new link is saved only after owner confirmation.
- [ ] Cancel the relink before Save. Confirm the prior assignment/rules remain unchanged and no candidate link becomes authoritative.
- [ ] Confirm that unlinked chest rules stay available until you choose a replacement.
- [ ] Load worlds with legacy recruitment links and pending/legacy transfer journals. Confirm recruitment links remain retained without automatic departure and cargo remains paused and intact until journal recovery.

Live save/reload, multiplayer ownership, pooled-identity reuse, and relink acceptance remain pending.

## 0.4.9 settlement alarm acceptance

- Place a bell using Hammer > Furniture (10 Wood, 2 Bronze, workbench). Check bronze model, placement, frame collision, E hover and spatial sound on both clients.
- With two NPC homes inside 30 m and a third outside, guest rings a host-built bell. Eligible NPCs pause sorting, retain cargo and defend their own home; the outside NPC continues. Repeat with owner roles reversed and host far away.
- Ring again during a fight: affected NPCs restore sorting/paused/following states. Manual guards remain guards. Repeat twice rapidly; retries and ownership changes must not toggle twice.
- Kill the final enemy near every affected home. Stand-down happens after ten observed clear seconds. Include enemies 45 m from bell but within 30 m of a linked home, and a home whose NPC is currently following a remote player.
- Change bell ownership while enemies come/go. Require a fresh ten-second clear interval. With no player observing the base, retain the alarm until it can be assessed again.
- Ring two overlapping bells, cancel/remove one: the other keeps NPCs defending. Remove the last bell: prior tasks resume.
- Ring with an inventory transaction or editor open. Cargo and gear counts remain exact; NPC calls for attention and joins once safe. Cancel before the session ends: no delayed defense starts.
- Try missing home, broken gear, incompatible gear, unarmed defense and an unreachable target. Check one useful bubble/HUD message per unresolved cause, resolution reset, no repeated spam.
- Save/quit/reload during an alarm and with cargo. Rules, equipment metadata and alarm state survive. Deferred follow IDs survive disconnect/reconnect and a second alarm before that player returns.
- Explicit npc continue overrides the current alarm for that NPC; a new bell activation can recruit it again. Existing manual Defend Home orders survive automatic bell stand-down.

These live checks are pending; automated alarm tests cover overlap/suppression, clear timer rules, stale command rejection and snapshot freshness.

## 0.4.10 configurable radius acceptance

- NPC management > Radius (m) > 100 > Save. A loaded chest 60 m from home is now listed/assignable from both NPC and chest panels; host and guest agree. Sorting, source/destination rechecks and defense use the same saved radius.
- Edit radius then Cancel: previous value survives. Save/quit/reload: 100 remains. An older NPC with no radius field defaults to30. Native JSON tests cover both cases.
- Chest-only edits cannot change radius. Test invalid inputs, 9, 201, empty text, and reducing radius below assigned-chest distance: clear validation, existing configuration retained. Cancel/edit controls remain functional.
- NPC defense and bell rally at50/100m: responds only inside its own configured range, target boundary and resting seats agree. Manual command interaction distances remain unchanged.
- Bell cannot auto-clear while any zone intersecting an affected work area is unloaded/not ready. Once observed/loaded and enemies gone, allow ten clear seconds. E again always cancels.
- Increasing radius while typing refreshes nearby chests without an extra Save/reopen. Changing radius during defense is disabled/rejected. Set radius, equipment, rules and cargo; verify reload with both players.

## 0.4.11 empty-inventory migration recovery

A saved transfer was blocked because empty cargo used native inventory109 (`bQAAAAAA`) while its journal expected110 (`bgAAAAAA`). Both contain zero items. The source chest still matched BeforeChest exactly. Empty known-format109/110 snapshots now compare equal; nonempty, malformed, unknown-version or payload-bearing snapshots retain strict comparison. No save files or journals were edited; normal journal recovery applies the after-state and finalizes the chest lease.

Automated: reproduced the actual saved transfer as ApplyAfter; empty version differences after deposit are idempotent; real chest changes, nonempty cargo, malformed/future/payload snapshots remain protected. Full suite and build pass.

Live check. Load a world with a transfer waiting for recovery. Confirm the source chest opens after recovery, and verify the source, destination and cargo totals. Resume sorting if the settler was paused.

## 0.4.12 inventory transfer hardening

Transfer handoff now waits for the previous owner's actual native chest ownership, inventory, reservation marker and acknowledged revision. Journal preparation waits for the worker's native immutable journal. The worker revalidates current inventories, ownership, open state and ward access before applying, then persists both inventory/commit markers. The host acknowledges commit only after both actual native packets arrive. It never writes or republishes a foreign inventory ZDO for these phases. Finalization retains the worker's journal until the host acknowledgement is received, and requires both commit markers; a single-sided save routes through recovery.

Known native109/110 inventory snapshots compare their full decoded item data, including prefab hash, quantities, positions, durability, quality, variant, crafter identity/name, world level, equipped/picked-up/cheated flags and custom data. Unknown formats, malformed/trailing payload and changed metadata are not accepted as equivalent. Both after-snapshots are checked for lossless loading before mutation, protecting missing-prefab/unsupported item data from silent deletion.

Expired lease replies cannot mutate reservations, and stale unlocks cannot remove a newer token. Durable locks survive an unloaded NPC or a reconnect. Host cleanup only releases orphan locks with no live lease or journal and either no commit markers or a matching committed pair; ambiguous one-sided states remain protected. Existing journals are not deleted to clear conflicts.

Live tests pending: host/guest roles reversed, host far away, rapid player chest access, owner disconnect after journal/each inventory packet/before finalization, packet delays/retries, and save/reload at each phase. Verify exact total item quantities and metadata, then opening chest after recovery. Include109 nonempty cargo, pre-journal orphan lock, old unlock arriving after a new reservation, and post-completion player chest edits with a lost final acknowledgement. Do not infer end-to-end multiplayer validation from pure/native-library checks.

## 0.4.13 bell construction icon

Generated transparent bronze bell icon in assets/bell-icon.png, prompt/provenance in assets/bell-icon.prompt.txt. Embedded in DLL by both Build.ps1 and csproj; no separate asset installation. Native Piece.m_icon uses the generated Sprite. Build, embedded source hash and PNG alpha verified. Live check: Hammer > Furniture > Settlement alarm bell displays the bell instead of a sign, stays legible at small scale and does not acquire an opaque square. No healing behavior was added in this release.

## 0.4.14 food and cargo acceptance (live checks outstanding)

- Migrate an existing NPC with weapon, shield and sorting cargo. Verify all four labeled cells and original quality, durability, crafter and custom metadata.
- Damage an NPC, give Food, and verify one item is consumed after combat clears. Compare resting and standing healing; ensure full health does not consume another meal.
- Sort food through Cargo with Food empty: it must never be eaten. Potions must not enter Food. Food can stack only in its dedicated cell.
- Drag all/part of Cargo out, shift-click it out and use Take all. Check exact player/NPC totals and remaining delivery behavior with a full player inventory. Reject deposits into Cargo and internal moves out of Cargo into Food.
- Save, quit and reopen with an active meal and cargo. Verify remaining duration, food count, cargo metadata, assignments and totals. No extra meal should be consumed on load.
- With two players, alternate inventory opening and simulation ownership. Editing waits for fresh synchronization; competing editors cannot mutate. Opening during a transfer waits; repeated responses and disconnects must not duplicate food/cargo or overwrite gear.
- Interrupt a transfer, reload and recover; verify native Cargo cell matches sorter cargo and unchanged Weapon/Shield/Food. Death/removal drops food, gear and cargo once.
- Close with Escape/X or walk away: player controls return. Check four slot labels fit the inventory at the usual UI scale.

Automated: pure food policy, native metadata-preserving cargo projection and replacement, partial cargo extraction representation, invalid multi-stack rejection, gear/food isolation, saved meal JSON, existing transfer recovery/protocol suites. No live Unity or multiplayer session has been run for this release.

## 0.4.15 grouped inventory layout

Weapon and Shield stay adjacent under Equipment; Food and Cargo each have a separate gap. Labels are positioned from the actual native slot rectangles, rather than the grid origin. Status text spans the grouped row and has room to wrap. Only the NPC grid is repositioned; closing restores original native positions. Native element order, inventory coordinates, serialization and transfer rules remain unchanged.

Live checks: verify all labels align at your UI scale, drag weapon/shield/food into the matching cells, extract partial cargo, use mouse and controller navigation, and open a normal chest afterward to verify its layout is unaffected. Build and existing automated inventory checks do not verify visual rendering.

## 0.4.16 shared source acceptance

- Save Shared source / dump on an unassigned vanilla chest. With NPC A having Wood destinations and NPC B Stone destinations, put Wood, Stone and unruled items in the shared chest. Each worker collects only its configured resources; unruled items stay. No deliveries return to the dump.
- Start two NPCs with the same eligible resource. Verify exact counts, no duplicated pickup, and correct destinations while they contend for one source. Open the source as a player; workers wait safely.
- Confirm home radius and wards exclude NPCs without access. Paused/defending NPCs must not collect. Ordinary unassigned chests remain untouched.
- Save/quit/reload shared mode, labels, assignments and cargo. Interrupt after prepare but before journal persistence: host cleanup must release only the proven orphan reservation on the shared source. Interrupt with a journal: recovery must finish safely.
- Change Shared to Unassigned/private while a transfer is reserved: reject/wait, preserve resources. Change Shared to a specific NPC and verify source mode disables before assignment commits. Private chest with zero rules supplies only its assigned worker.
- With a remote guest, save mode and immediately reopen. Introduce replication delay, owner changes and disconnects. Settings save must not succeed on a custom reply alone; delayed native writes retain the assignment gate until confirmed. Conflicting edits reject stale revisions.
- Existing assigned chests retain their private semantics after upgrade. To share one, Unassigned + Save, reopen, Shared source + Save.

Automated SourceRulesTests cover range, private exclusion, stale revision, busy/config-change gates and separate NPC destination rules. Existing transfer recovery/protocol and native metadata suites pass. Live multi-NPC/multiplayer/reload tests not yet run.

## 0.4.17 bell icon optimization

The existing transparent artwork is downsampled from 1254×1254 to 128×128. PNG is 29,795 bytes; RGBA32 texture payload decreases from 6,290,064 bytes to 65,536 bytes (about 99%). The existing loader caches one sprite, uses no mipmaps and discards the CPU-readable texture copy. No world bell geometry or mechanics changed. Dimensions and alpha were checked, and the resized image was visually inspected; confirm the icon looks right in the construction menu in game.

## 0.4.18 shared-source performance

Loaded container discovery is shared across NPCs/UI/coordinator for 0.5 seconds and reset on world/network changes; destroyed references are skipped. Shared flags, assignments, home radius, wards, inventory capacity, ownership and reservations are checked live. No inventory snapshots are cached. Per-frame read-only Enabled/rest/work checks cache parsed configuration by the exact JSON payload; editable GetConfig remains fresh.

A scan stops after selecting its first pickup job. Matching destinations are ordered by distance within the existing strict item/category tier and stop at the first accessible, nonbusy, reachable destination with capacity. A per-NPC, per-scan route memo reuses both positive and negative results, then is discarded; changed obstructions are retried on the next scan. Rest wake uses the same standing navigation origin. Partial scans do not reset notifications for uninspected problems. Initial owner scans and blocked retries are offset by 0–0.4 seconds across NPC instances; normal idle scan interval stays two seconds.

Automated ScanMemoTests verify 100 requests for one route invoke its calculation once, cache negative routes only within that scan, retry on a new scan, isolate different NPC scans and retain no failed computation. Existing classification/priority, capacity/metadata, transfer recovery and protocol checks must pass. These are call-count/policy checks, not measured Unity FPS or network throughput.

Live stress test: use 4–8 NPCs sorting one large shared dump, with repeated stacks, full destinations, an inaccessible destination and a second valid destination. Verify nearest usable destination, item priority, exact item totals, no alert repetition, and resumed routes after removing an obstruction. Have two players access the chest and alternate ownership. Save/reload while working and change source mode while busy. Compare frame time and GC allocations with an otherwise equivalent 0.4.17 run; no live profiler run has been performed.

Remaining bottleneck: the shared source intentionally permits one inventory transfer at a time. More NPCs cannot make simultaneous mutations safe; parallelism comes from walking and working at other chests. Host periodic durable-reservation/world scans and actual native inventory validation remain in place for correctness.

## 0.4.19 dropdown spacing and settler wording

Chest Used by choices now use 44px clickable rows, centered text with 28px left padding, 4px visual gaps between highlights, and a scrollable list showing up to six rows. The native inactive option template is resized before its clones are created. Player menus, interaction prompts, recruitment messages and shared-source descriptions say settler/settlers. Technical class names, persistent keys, prefab IDs, mod GUID/name and the npc console command remain compatible.

Build and existing automated checks pass; live dropdown rendering/selection remains to check. Open a chest menu and select Unassigned, Shared source / dump - Any settler, and an individual settler. Click above/below each text baseline to verify full row targets. Test a list longer than six options, scrolling, Escape and UI scaling. Verify the inventory title, alarm tooltip, recruitment flow, and save/error messages use settler wording.

## 0.4.20 chest interaction reach

Chests use a shared 3.5m full-3D interaction range for arrival and pickup/delivery. Route endpoints up to 3m from the chest center are accepted, leaving 0.5m movement stopping margin. Probe candidates include the near-side interaction boundary, an outer 3m ring, the existing inner 1.5m ring and the center. An already-in-range settler needs no path to the chest center. Generic position/seat routes keep the previous 2.2m/1.65m policy. Fresh transfers recheck range after the ownership handshake; journal recovery remains possible without physical range to avoid locking saved resources.

Automated ChestReachRulesTests cover the increased range, endpoint acceptance, movement margin, full-3D distance and invalid/out-of-range rejection. Existing tests still cover source contention and transfer recovery. Live checks: retry a previously failing chest behind a railing, on shelves or beside a narrow aisle; approach from different angles; verify source and destination reach and no stopped-at-endpoint loop. Confirm distant chests and large vertical offsets are not accepted as in range, and seat behavior is unchanged. No live pathfinding/world reload validation has been performed for this release.

## 0.4.22 idle dance and private antics acceptance

- Watch an idle welcomed settler for a few minutes. A brief random dance should release any seat and resume resting afterward. Work becoming available and defense should stop it immediately. Walking to a chair or waiting for its reservation must not dance.
- Host looks at a settler: Ctrl+Shift+E opens private Settler antics. Guest shortcut must not open it and guest-crafted fun requests must be denied. Ordinary shared commands remain available.
- Pick a friend and phrase, Follow & say: check sorting pauses, cargo remains, target is followed, phrase appears once on reaching them and nearby players see it. Stop or wait 60 seconds: prior sorting/follow returns. Phrase is a speech bubble, not audio.
- During follow, Dance/Cheer should briefly stop walking then resume the same bounded follow. Standalone Dance/Cheer should restore previous work after 8/4 seconds. Unsupported appearance animations return a useful error.
- Force dance while an idle dance starts/ends, on both clients. Native sync must not clear the desired dance or cancel the new rest animation. Check all six appearance presets.
- Target disconnect, simulation ownership handoff, save/reload, newer ordinary follow/stay, configuration save, defense and a failed broken-equipment defend order. Verify saved work/follow/cargo remains safe; a failed defense command must not erase the act's saved work state.
- Begin and end while a player has an editor or inventory open: reject starting, defer expiry restoration during editor/transfer, and never bypass journals. Remove a linked chest during an act: cleanup resumes afterward and storage mode returns correctly.
- Delayed native packet/owner reply: act save cannot succeed from a custom reply alone, timeout retains its command gate until proof of final state; old expired requests cannot apply later.
- Close menu with Escape/Close, walk away, die or switch UI: controls restore. Long player list uses roomy scrolling. Formatting/control characters in phrases reject; limit 120.

Automated: host/proximity/busy/defense policy, permitted acts/durations, phrase validation, dance scheduling eligibility, revision restoration priority and native JSON persistence of target/previous follow/work mode/expiry/Said. Existing source/cargo/metadata/recovery/protocol checks pass. Independent focused UI/state/animation reviews completed and findings fixed. No live animation, two-player behavior or world reload verification performed.

## 0.4.22 animation and sound regression checks
Actual installed Player_animator asset inspection confirms emote_dance and emote_cheer are Trigger parameters (9); emote_sit is Bool (4). Dance loops until emote_stop. Helpers now inspect native parameter type instead of assuming dance is a boolean.
- Host: trigger Dance; it should last eight seconds, stop, and restore previous work. Cheer should still play.
- Guest: observe the same dance and its stop. Interrupt with ordinary orders or combat.
- Leave an idle settler resting for up to two minutes; an occasional short dance should stop and return to rest.
- Listen near existing and new settlers while idle, alerted and damaged: no skeleton rattles; normal footsteps/equipment effects remain.
- Reload and repeat. These live game and multiplayer checks have not been run.

## 0.4.23 human behavior and reload acceptance
- Follow a player, then choose Sorting and Save. Save/quit/reload near that player; sorting stays enabled instead of reverting to following or paused. Repeat with the player arriving later and a multiplayer owner handoff.
- An intentionally paused follower still resumes following after reload without a new command or configuration revision. Paused/stay and manual defense remain intentional modes.
- Bell and temporary acts interrupt/resume correctly; old saved follow names must not override them or inventory/recovery work.
- Reload during a completed transfer, lose the finalize reply, let another settler/player change the shared source, then resume: the persisted owner receipt permits finalization without replaying an obsolete inventory snapshot. A stale receipt must not unlock a newer token.
- Recreate network session while the simulation owner survives: volatile pending work resets and durable journals still reconcile. Genuine unresolved inventory conflicts remain protected.
- Existing settlers use human blunt/pierce/fire/poison responses rather than undead modifiers; enemies still damage them normally. Test chosen-food healing and human smoke damage in a test area.
- Test shallow water/shore recovery and ordinary paths. Human swimming enabled; navigation still avoids water. Hearing is 30 m, while the custom home defense scan uses the configured radius.
- Confirm all human weapon/blocking/locomotion/emote animations remain intact. Missing creature-only parameters are ignored on settlers only, including remote triggers; ordinary players and monsters are unaffected.
- Start sorting once if an older release already saved an unintended paused state. This patch preserves explicit modes instead of guessing whether a persisted pause was intentional.
Automated rules, native method contracts, metadata tests and cached animation-filter harness pass. Live Unity audio/visual/navigation and multiplayer fault-injection checks remain pending.

## 0.4.24 Stop & resume acceptance
- Start a hidden follow/dance act from sorting; Stop & resume must clear follow/rest and rescan immediately without resetting Home.
- Repeat from Paused, and after the act already expired: explicit Stop & resume starts storage whenever Home is set.
- Automatic expiry still restores the original paused/following/sorting mode and respects newer settings.
- Follow a player away from base, Stop & resume: settler walks back toward its unchanged saved Home and resumes sorting; test unloaded destination chests and world reload away from base.
- Block the route home: status explains the obstruction and retries. No home: stop request reports setup requirement.
- Repeat with cargo, ownership handoffs and simultaneous shared-source workers. No gear/cargo/chest snapshots are changed by resuming.
Build and automated tests pass; live Unity/multiplayer tests remain pending.

## 0.4.25 chest-owned rule acceptance
- Configure multiple category and individual-item rules; confirm chest records contain definitions while migrated settler config contains Chests [{Id}] only.
- Kill an assigned settler. After assignment cleanup, reopen each chest: definitions remain. Assign a replacement through both the chest dropdown and settler Nearby list; same rules apply.
- Repeat after save/reload, guest-owned chests/settlers, owner handoffs, unassignment and shared-source/private transitions. Delayed old rule RPCs cannot replace a newer sequence.
- Open editor as guest while withholding chest native packets; change only name/behavior/Home and Save. Host-authored starting rules and untouched definitions must remain intact. Concurrent changed definitions reject stale explicit edits.
- Existing live schema1 rules migrate before stripping payload; kill during migration and confirm native death waits for chest persistence. Unresolved nonempty legacy links stay protected; relink to a real chest and Save, then edit contents.
- Verify food, cargo extraction, sorting priority, transfer recovery and ordinary death item drops.
- Interrupt a multi-chest save/restart: inspect individually applied chest definitions, then retry references. No claim of atomic commits across multiple world records.
Automated rule/sequence/guest-projection/relink checks, native schema2 no-payload serialization and canonical hydration tests pass; live multiplayer/death/reload validation remains pending.

## 0.4.26 act/editor pause regression
- Start sorting, start a temporary follow/dance act, open normal management while it is active, change only name/rules and Save. Sorting must resume after closure.
- Repeat through the compact chest editor and native inventory; test both Save and Cancel. A settler intentionally paused before the act must remain paused.
- With a guest simulation owner, delay native restoration packets: editor must wait for the owner's restored config/state proof, never show the act's temporary pause as the durable mode.
- Cancel/close during editor preparation; disconnect/change owner/timeout. Exact-token cleanup must release only that preparation, and late replies cannot reopen or restore a newer command.
- All source/destination chests busy: show Waiting for chest access, then resume when free. Resting must keep paused/blocked/busy context visible.
- Transfer recovery remains protected. Waiting for its acknowledgement must not be reported as ordinary organized idle or silently reset.
Build/full automated tests pass; live Unity and multiplayer validation remain pending.

## 0.4.27 recruitment approaches
- Recruit using a board mounted against a wall/post or railing with a clear standing spot nearby and an open entrance from outside. The traveller should approach without moving the board.
- Block every entrance: recruitment must retry, without spawning inside obstacles or consuming another offering.
- Check boards surrounded by water/obstacles: distinguish unavailable dry arrival ground from no route.
- Repeat with a guest near the board and the host far away. Check matching 0.4.27 on both players.
- Arrival path/physics behavior requires live validation; automated checks do not simulate the base geometry.

### 0.4.27 transient route failures
- After loading, first-time storage/home routes show Checking route and retry every ~2 seconds, without a can't-reach notice. Recruitment keeps its 5-second retry.
- A warning requires at least three failed route observations spanning 10 seconds. Two samples, multiple items in one frame, and failures before a successful route must not trigger it.
- An actually blocked route should warn after the grace period and keep retrying. Open the gate/clear the obstacle: work resumes without an extra command.
- Multiple settlers and shared sources keep separate route histories. Equipment access, wards, inventory capacity, reservations and transfer validation still apply on every operation.
- Existing movement-stall warnings retain their 30-second timeout. Live navmesh timing needs in-game confirmation.

## 0.4.28 automatic doors (includes pending 0.4.27 routes)
- Put a wooden door/gate and an iron gate on a storage route. Send a settler through from both sides: open, cross, then close when clear; no manual door interaction required.
- Repeat following a player and defending home. Check two successive doors and a route initially blocked by a closed door, plus return-home travel.
- Several settlers cross the same door, with the door owned by a different peer. Open requests must never toggle it closed; anyone near/in the doorway prevents automatic closing.
- Leave a door open beforehand: it stays open. Operate an automatically opened door yourself: your choice cancels automatic closing, including a queued stale open request.
- Warded doors reject an unauthorized work identity; dungeon/key/one-way doors stay excluded.
- Kill, disconnect or unload the opener, or save/reload while a door is open: the persisted automatic-close marker should finish closing only after its delay and occupancy checks. Never force ownership of a door.
- Recruitment still validates a complete arrival route before spawning. Closed gates may need opening for the initial recruitment check; no distant door opening or bypass of spawn validation.
- Pure door decision tests cover duplicate opens, stale state, ward denial, locks, player overrides, occupancy, crossing, abandoned trips, missing openers and invalid clocks/distances. Actual Unity physics/navigation, animation and multiplayer timing remain live checks.

## 0.4.29 furniture avoidance
- Repeat the reported storage route around beds. Check both directions, a bed corner directly on the route, tables/benches and two settlers passing in a furnished room.
- Check ordinary doors, stairs, thresholds and narrow corridors. The lower 30 cm remains handled by native step-up physics; the sensor uses the actual capsule width plus a small clearance.
- New side detours require nearby supporting ground, no drop beyond 45 cm, no rise beyond 30 cm, and a sufficiently upward ground normal. Check raised floors and edges: stop instead of stepping into an unsupported detour.
- Detours keep a consistent side while possible, can switch if that side becomes blocked, and refresh a stuck/obstructed path at most every two seconds. Sensors run at ~5 Hz per moving settler, except a large direction change triggers an earlier check. No per-probe angle arrays are allocated.
- Repeat follow, return-home and visitor travel. New steering applies only on the settler owner and skips air movement, active attacks, transfer/editor pauses. Other creatures keep their native movement.
- A route around furniture can temporarily increase distance to the chest without triggering a no-progress warning. Genuine no-movement and overall trip timeouts remain.
- Pure tests cover turn-order scenarios and side commitment, no safe option, step/cliff/steep-ground boundaries and refresh throttling; the installed native MoveTowards patch signature is verified. Live Unity collision, animation and multiplayer timing remain unverified until in-game testing.

### 0.4.29 chest rename regression
- Type a name and immediately click Save without Enter or clicking elsewhere. Reopen chest and settler management, then reopen the actual chest: new name should agree everywhere.
- Repeat on an unassigned chest, a shared source, and an assigned chest from both host and guest, including a chest owned by the other peer. Try mixed case and an empty name.
- Concurrent renames and ownership changes must succeed with confirmed native data or retain the draft with an error. An RPC acknowledgement arriving before replication must not close the panel as a success.
- Reload the world and check persistence. The automated rename tests cover acknowledgment/native-packet order, operation identity, revision wrap, concurrent rename-back, and Save-time input capture; live UI/replication still needs testing.

## 0.4.30 movement regression rollback
The 0.4.29 physical steering made real in-game movement worse. It has been removed, including its prefab component and native MoveTowards patch. The 0.4.29 steering acceptance section above is historical and no longer applies. Chest rename confirmation, automatic doors and position-based work progress remain.
Check that open-ground, stairs, doors and follow movement return to the 0.4.28 behavior, then recheck the original bed route to isolate its original collision issue. Do not interpret this rollback as a fix for the original bed collision report. Automated build/signature checks do not establish live pathfinding quality.

## 0.4.31 bed/path corner fix
The 0.4.29 local obstacle steering remains removed. 0.4.31 instead disables inherited MonsterAI smooth/curved movement on the settler prefab and tightens only the native MoveTo corner-dequeue tolerance to 0.12 m for settlers. Native navmesh planning, arrival distances, collision handling, doors and other creatures remain unchanged. Native walking/running tolerance is otherwise 0.5/1 m, versus the settler capsule/navmesh radius of about 0.4 m.
- Repeat the original route around a basic bed and a dragon bed, approaching both sides and making 90-degree turns around their corners. Check sorting while empty and carrying cargo.
- Check follow, return-home, stairs, narrow doors, floor edges and several settlers passing. Tight-corner travel should be straight segments with turns, without the 0.4.29 steering stops or detours.
- Logs should show the corner-threshold patch at startup. After 8 seconds of work-movement stall, a throttled diagnostic records the settler position, target, next corner, path count, collider radius and smooth flag; use those for any remaining bed failure.
- The isolated test feeds the installed game's actual MoveTo instruction stream through the real transpiler and verifies one threshold hook, preservation of all original instructions and arrival logic, the settler-only guard, and safe fallback on incompatible layouts. Pure tolerance tests and the full existing suite pass. These checks do not replace live Unity pathfinding/collision testing of the reported room.

## 0.4.32 full-destination recovery
- Fill every Wood destination before pickup: Wood stays in the source while Stone/other permitted resources still sort. Specific-item destinations stay strict; full item-rule chests never spill into category chests.
- Fill the destination mid-trip. Another permitted destination is tried first. If none can accept cargo, the settler returns it to its original assigned/shared source under the normal ownership/reservation/journal protocol, then continues other resources.
- Returned item waits five seconds before another pickup attempt. It retains the same unresolved problem during cooldown so alerts do not repeatedly reset. Free capacity and verify automatic resumption.
- Partially fill the original source: only available capacity returns; the remainder stays cargo. Full, destroyed, warded, out-of-range or reassigned sources preserve cargo and explain manual removal/access requirements. Open/busy sources retry without claiming them.
- Reopen capacity while the settler walks back: it should recheck normal destinations before returning resources. Pause/follow/defense still pause sorting and preserve cargo.
- Repeat with several settlers using one shared source, host/guest ownership handoffs, reload/disconnection during pickup and during return. Origin includes a native complete-metadata snapshot; partial extraction/delivery preserves provenance; changed metadata cannot use an old source record.
- Old cargo already carried before 0.4.32 may lack provenance. It is retained for manual extraction, not assigned a guessed return source. Old unfinished journals keep their original JSON serialization and remain recoverable.
- Automated tests cover source eligibility/cooldown, native metadata/quantity provenance, resource conservation, both half-commit orders, idempotent completed return, and legacy/return journal JSON reload compatibility. Full suite and focused independent static review passed; real Unity multiplayer/save timing remains live acceptance work.

## 0.4.33 settler map markers
- Check gold named settler markers on minimap and world map. Follow a settler, rename it, recruit another, then kill/remove one: markers update without duplicate saved pins.
- Both players see all recruited settlers; guest must also see a settler at the host's distant/unloaded base, using the host's last stored position. The host caches snapshots for two seconds and clients request every three; nearby positions update each second.
- Travellers awaiting recruitment and dead settlers are excluded. Player markers, manual pins and map fog remain unchanged. Temporary settler pins cannot be edited/deleted with normal saved-pin actions.
- Close/reopen the map, clear/reload its native pins, save/reload, leave/join another world: no old-world or duplicated settler markers. Stale network snapshots disappear after 20 seconds without an update.
- Local BepInEx Map.ShowSettlers=false hides only this player's settler markers. Re-enable to restore; preferences do not affect other players.
- Pure map rules test coordinates/identities and safe readable labels. Harmony map hooks are checked against installed native method signatures. Full existing suite passes; live Unity rendering, multiplayer snapshots and lifecycle timing still require testing.

## 0.4.34 settlement overview
- Open with F7 outside chat, inventory, map and management menus. Check Escape/F7/Close restore walking and mouse controls; try another interface after closing.
- Host and guest can open simultaneously without pausing settlers or taking editor locks. Compare food, cargo, health, problems and names with settler management/inventory.
- Check missing Home and full-destination problems appear, search ignores case, attention filter works, and row/chest pagination handles a large base. Scroll multiple problems; verify text and buttons fit at 1080p and lower UI scales.
- Locate each settler/chest: map centers with a temporary pin; nearby assigned chests highlight. Missing chest is disabled. Identical chest labels may both be marked as mentioned, without claiming an exact culprit.
- Leave panel open during a disconnection; stale rows clear after 15 seconds and recover after connection returns. Change worlds/quit/die with panel open: no retained reports, pins or blocked controls.
- Check renamed/dead settlers disappear/update after the next host snapshot. Distant settlers show last reported simulation data, not fabricated activity.
- Automated: attention/order/search/problem-label matching, display text bounds, remote coordinate/health validation; complete existing transfer/reload regression suite. Live Unity/multiplayer UI checks remain pending.

## 0.4.35 overview input-block regression
Jotunn's TextInput.IsVisible postfix returns true while GUIManager input blocking is active. The overview checks that flag only before opening, so its own input block cannot immediately dismiss it. Automated coverage exercises all four open/visibility combinations. In game, keep F7 overview open for several refreshes; search, scroll, locate, and close with Escape/F7/X. Check controls restore and real text dialogs still prevent opening it.

Chest naming in 0.4.35: Save changes freezes staged rename operations before disabling UI or awaiting rule-save callbacks. A reverted field cannot overwrite an already captured edit. Failed saves retain the entered name and show the error; the panel closes only after native owner confirmation is observed. There is one Save changes action and no extra rename button. Rename submission/confirmation/failure is logged. Test an unnamed chest, replacing a prior name, clearing, guest edits, nearby helper edits and reload. Tests cover stale/empty visible fields, clearing and immutable submissions across rule-save callbacks. Live reproduction remains pending.


## 0.4.36 chest-name / chest-rule separation
- A chest name edit no longer mutates legacy ChestRule.Label or marks category/item rules edited.
- Save changes sends name-only edits directly through the existing owner-acknowledged rename path, without a redundant settler config/rule save. Combined real rules, assignment, mode or home edits still save normally before renaming.
- Explicitly clearing a name no longer revives an old migrated rule label in helper lists/status/overview.
- The original single Save changes button is retained. Names are frozen before disabling fields; failure retains drafts. Rename confirmations remain native-data based.
- Tests cover schema2 legacy-label differences, true rule edits, assignment/mode changes and explicit clearing with an old label. Full suite passes; live host/guest and reload retest pending.
- Live: rename an assigned chest with existing rules, and an unassigned/shared source; check hover and reopened field, rename+rule change, then clear and reload. Check LogOutput.log for captured/confirmed rename entries.

## 0.4.37 native defense boundary
Native MonsterAI.UpdateTarget drops tamed creatures' patrol targets when their distance from the patrol point exceeds m_alertRange. The inherited Skeleton_NoArcher asset sets that field to 20 m, whereas settler homes support 10–200 m. HomeDefender now scopes that native range to the configured work radius while guarding, restoring its original value on stand-down, ownership changes and disable. Native sensing, pathfinding and attack visibility are retained.
Tests: guard radius/default/custom bounds, restoration and invalid radius fallback; complete regression suite passes. Installed native IL and skeleton/axe prefab data inspected. An axe alone is supported. Live verification pending: ring bell with enemies 20–30 m from home, then at a larger configured radius; repeat with nearby enemies, axe only, resting/carrying, ownership handoff, stand-down/resume and reload. Confirm outside-radius enemies remain excluded and no item/cargo mutation.

## 0.4.38 Farmer acceptance

- Set a home and radius, link an unassigned seed chest, assign harvest destinations, and select Farming. Verify role and seed link survive save and reload. Existing settlers remain Sorters.
- Plant mixed crops after installing, let them mature, and stock seed for only one crop. Verify only the stocked crop is harvested and replanted in the original spot. Check wild and out-of-radius plants stay untouched.
- Confirm planting consumes exactly one matching item and deposits the actual harvest. Fill the output chest and confirm the crop stays standing. Open the supply while the farmer works and check it waits or retries.
- Pause, ring the alarm, reload, or have a player harvest the same crop while the farmer carries a seed. Confirm the job resumes or returns the unused seed. Verify that manually replanted spots stay untouched.
- Try linking a shared or assigned chest and assigning a linked seed supply to a Sorter. Verify the host rejects conflicts. Test host and guest access. Crop replacement waits when the host lacks simulation ownership of either record.
- Automated coverage includes native role and seed link persistence and legacy defaults, alongside the existing transfer and save tests. Live Unity farming and multiplayer acceptance are pending.

## 0.4.39 stalled work routes

Normal movement keeps the 0.12 m corner threshold. After three seconds without progress on a work route, a nearby intermediate corner can use a 0.30 m threshold. Final corners, significant height differences, and other creatures keep their existing behavior. Tests exercise the coordinates from the Leif stall log against the hook for the installed game method.

The first configuration dispatch now waits for the owner's save confirmation. The replication timeout message is reserved for actual retries.

Live check: run the settler through a route with an intermediate corner. Confirm chest delivery and a Farmer trip to a crop, then try a genuinely blocked route. Save a Farmer configuration and verify that the menu closes after confirmation.

## 0.4.40 seed chest replenishment

- Start with a carrot and carrot seed in the linked seed chest. Grow both crop forms and configure a normal Carrot destination. The Farmer should return every harvested seed to the seed chest even with a separate Carrot Seeds rule. Check that the seed chest tops up to three carrots and the rest go to the Carrot destination. Repeat with turnips and onions.
- Test a harvest that yields seeds directly, such as oats, and a self-planting crop, such as barley. Oat seeds all go to the seed chest. Barley fills the planting reserve before its excess goes to normal storage.
- Fill or open the seed chest before a seed harvest, then fill it while the Farmer is carrying seeds. A waiting crop should stay planted and any seeds already carried should stay in cargo. Free space and check that deliveries resume without duplicating items.
- Have two Farmers share one linked seed chest. Change the stock while one walks to the chest. Verify that reserved transfers check the current stock and keep at most three automatically stocked produce per item. Reload with a partial harvest in cargo and check that the remaining delivery still uses the correct chest.

## 0.4.41 farmer reports

- Grow crops that need two different planting items and leave both items out of the linked seed chest. Stand near the farmer, verify the speech names both items once, then find the same wording in F7. Supply one item and check that the remaining item is still reported while other work proceeds.
- Fill the seed chest so a seed harvest cannot fit, including after one planting item is collected. Verify the full-chest line in speech and F7. Free space, check that the line clears after the next scan, and fill the chest again to verify the message can repeat.
- Repeat with the chest merely open, with an unreachable route, and with full surplus storage. These should not trigger the full seed chest line. In multiplayer, verify a guest near the settler sees the same line as the host in F7.

## 0.4.43 multiplayer farming handoff

- Have the guest load the farm first, then bring the host into range while the guest stays there. With a stocked seed chest and mature crops, the settler should resume and finish a harvest without either player disconnecting.
- Repeat with the farmer already carrying a planting item and with a crop grown under guest ownership. Verify exactly one planting item is spent, one replacement appears and the harvest is delivered once. Check again after reloading.
- Open a settler inventory or configuration editor during the wait. The handoff should wait until editing ends. Repeat with a transfer in progress and with a paused or defending settler. Verify that the existing action finishes and that a farmer resumes when work is enabled.
- Have the guest remain at the farm while the host leaves the simulation area and comes back. Work should wait while the host is away and resume when the host can simulate the farm.
- Have both players portal out of the base. Have the guest return first, then the host. Repeat with both players returning close together. With mature crops and planting supplies ready, verify the farmer replants and delivers the harvest with both players still connected.

## 0.4.44 seed crop priority

- Plant both Onion and Seed-onion with the Cultivator, with the regular onion closer to the settler. With one of each planting item in the seed chest, verify that a mature Seed-onion is harvested first, consumes a whole onion, replants a Seed-onion, and puts its seed yield in the seed chest. Check that a regular onion uses an onion seed and replants a regular onion. Repeat with carrots and turnips.
- Empty the seed chest of whole onions while a Seed-onion is mature. Verify the farmer names the missing onion and continues eligible work. Refill and check that seed production resumes. With both crop forms mature, repeat with the guest owning the seed crop.

## 0.4.45 planting reserve

- Plant eight Seed-onions, including some at different growth stages, and enough regular onions to supply them. Keep three whole onions in the seed chest. Verify regular onion harvests fill the reserve to eight before surplus goes to the configured destination. Verify harvested Onion Seeds still all go to the seed chest.
- Plant Seed-turnips and Seed-carrots in the same area. Verify that each reserve reflects the number of crops that use its corresponding planting item.
- Link two farmers with overlapping work areas to one seed chest. Verify each plant in range is counted once. Move an onion out of the seed chest while the farmer is taking one to regular storage and verify the farmer checks the reserve again before depositing.

## 0.4.46 in-chest stacking

- Put three matching partial stacks of wood in a chest assigned to the sorter. After deliveries finish, verify the sorter walks to the chest and fills existing stacks to the normal stack limit. Check the total item count and leave the chest open to verify it waits before moving items.
- Repeat with a shared source chest and two players. Have one player split a stack while the sorter approaches, then close the chest and verify the sorter uses its current contents. Confirm items with different quality or custom metadata stay separate, and that the compacted contents survive a world reload.

## 0.4.47 farmer beekeeping

- With an active farmer, linked seed supply, and an assigned harvest chest with a Farming rule, place a beehive within the work radius. Verify the farmer walks to it, delivers the honey to the harvest chest, and leaves the hive producing again. Add a Honey rule to another assigned chest and verify that rule takes priority.
- Fill the honey destination and verify the honey stays in the hive. Free room, then have a player harvest the hive as the farmer approaches. Verify the same honey is collected only once. Repeat with a guest-owned hive and save or reload while the farmer carries honey.
- Verify inaccessible hives and hives outside the active farmer's work radius are skipped. Check the result again with a nondefault resource rate.
