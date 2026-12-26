# Older bugs found during the warnings clean-up (2026-12-24)

Found by reading the code, not by playing. They were there before the clean-up (from official, Goob or another fork).
Fixes that players would notice need the owner's answer first. "Fixed" says where the clean-up already solved one;
with a date, it was repaired after the owner's answer. Line numbers are from the time of the clean-up.

## Official client code

- Content.Client/Nutrition/EntitySystems/ClientFoodSequenceSystem.cs:~52 and ~87: the two 'continue' statements (rsiPath == null, state.Sprite is null) skip counter++, so the for loop never advances and the client would freeze. Probably intended: skip that food layer and go on. Left as is.
- Content.Client/Humanoid/HumanoidAppearanceSystem.cs:~38-55: OnCvarChanged loops over every humanoid and calls UpdateSprite(component, sprite), which ignores its arguments and loops over every humanoid again (n squared work when a nudity-censor setting changes). Probably intended: update only the humanoid passed in.
- Content.Client/UserInterface/Systems/Chat/Widgets/ChatBox.xaml.cs, Controls/ChannelFilterButton.cs and Controls/ChannelSelectorPopup.cs: their clean-up sat in Dispose(bool), which nothing ever called. Every chat window opened by command therefore stays registered with ChatUIController after closing, and the chat boxes of inactive screens keep processing messages. Probably intended: unregister when closed. A proper fix must also catch up on missed messages, because screens are cached and shown again.
- Content.Client/UserInterface/Systems/Ghost/Widgets/GhostGui.xaml.cs:~78: the removed override was meant to close the ghost warp window together with the ghost bar, but it never ran.
- Content.Client/Administration/UI/Notes/AdminNotesControl.xaml.cs:~225: the removed override never ran. It would have removed the note popup from PopupRoot although the popup lives in ModalRoot, which would have failed. Probably intended: close the popup with the notes window.
- Content.Client/Administration/UI/Tabs/PlayerTab/PlayerTab.xaml.cs:~54: the three setting subscriptions (role, colour, symbol) are never removed, so an old tab keeps refreshing after the admin system unloads. Left as is.
- Content.Client/Administration/UI/Tabs/ServerTab.xaml.cs: DeadChatEnabled was subscribed but missing from the clean-up. Fixed as part of moving the subscriptions.
- Content.Client/Lobby/UI/CharacterSetupGui.xaml.cs:62-63: the SeeOwnNotes and GameMaxCharacterSlots subscriptions are never removed, so each discarded character setup screen keeps rebuilding its character list.
- Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs:~1140-1148 (OpenLoadout): the LoadoutWindow constructor builds all loadout entries and RefreshLoadouts immediately rebuilds them. The first set of preview entities is never shown and never deleted. Probably intended: build them once.
- Content.Client/VoiceMask/VoiceMaskNameChangeWindow.Goob.cs:43 (AddJobIcons): _jobIconButtons is not cleared together with the icon grid, so a second call would fail on a duplicate key.
- Content.Client/UserInterface/Systems/Bwoink/AHelpUIController.cs (AdminAHelpUIHandler): Dispose() does not close a popped-out ahelp window. ClydeWindow also stays set after it is closed, so a later Close() runs the popped-out branch again and raises OnClose twice.
- Content.Client/Administration/UI/Bwoink/BwoinkControl.xaml.cs:39 and 49: the NewPlayerThreshold and AdminStatusUpdated subscriptions are never removed, so replaced ahelp controls stay alive.
- Content.Client/Credits/CreditsWindow.xaml.cs:~357: Resources/Credits/Patrons.yml is never read, because the method returns the linked-account patron list first. Probably a deliberate Goob choice. The clean-up removed only the unreachable code and kept the file.
- Content.Client/Gameplay/GameplayState.cs: anonymous setting handlers are never unsubscribed, so they pile up each time the state is entered.
- Content.Client/LateJoin/LateJoinGui.cs: closed late-join windows used to stay subscribed and rebuild themselves on every job update. Fixed by the move to EnteredTree/ExitedTree.

## Goob and fork client code

- Content.Client/_Shitmed/Antags/Abductor/AbductorCameraConsoleBui.cs:19, AbductorConsoleBui.cs (Open, listed as L34) and Content.Client/_White/ListViewSelector/ListViewSelectorBUI.cs:21: Open() never calls base.Open(), so IsOpened stays false. From the engine code, (1) BoundUserInterface.Close() then returns at once, so closing the window or picking an entry never tells the server, which still thinks the UI is open and may need an extra click or walking out of range to reopen; (2) later state updates are not applied while the window is open. base.Open() was almost certainly intended.
- Content.Client/_Shitmed/Antags/Abductor/AbductorConsoleBui.cs, RefreshUI: TeleportButton.OnPressed and CompleteExperimentButton.OnPressed get another handler on every refresh. This is mostly hidden by the bug above. If base.Open() is added, these must move to TryInitWindow first, or one press sends several messages.
- Content.Client/_EinsteinEngines/Language/Systems/LanguageSystem.cs:22: base.Initialize() was missing, so SharedLanguageSystem.Universal and Psychomantic were null on the client and GetLanguage() returned null there for anything that is not a language speaker. That is a possible null reference in shared code such as MutedStatusEffectSystem.OnSpeakAttempt. Fixed by the RA0028 change. The system also never unsubscribes LocalPlayerAttached (not changed).
- Content.Goobstation.Client/Polls/UI/PollVotingWindow.xaml.cs:33: the clean-up was in Dispose, but PollUIController only calls Close(), so every closed poll window stayed subscribed. Fixed by moving it to ExitedTree.
- Content.Goobstation.Client/ServerCurrency/UI/CurrencyWindow.xaml.cs:47: subscribes to ClientBalanceChange in the constructor and there seems to be no unsubscribe, so it probably leaks the window. Not changed.
- Content.Client/_Shitcode/UserActions/Tabs/StatusTabControl.cs, UpdateState: subscribes to InGameInfoBlobUpdated and never unsubscribes. Not changed.
- Content.Client/_Imp/DroneVision/DroneVisionOverlay.cs, Draw: alpha is 255 but is passed to Color.WithAlpha as a float, where 1 means opaque. Probably 1f was intended.
- Content.Client/_EinsteinEngines/Flight/FlyingVisualizerSystem.cs, AddShader: the PostShader assignment is commented out, so the flight shader only applies when AnimateLayer and TargetLayer are both set. Whole-sprite flight animation probably does nothing.
- Content.Client/_Starlight/VentCrawling/VentCrawlingVisionSystem.cs, Update: returns early when the player has no VentCrawlerComponent, so ShowVentPipe is not reset if control changes to another body while inside a pipe.
- Content.Goobstation.Client/Bingle/BingleFallingVisualsSystem.cs, GetFallingAnimation: uses length.Seconds (whole seconds component) for the key frame; TotalSeconds was probably intended if AnimationTime is not a whole number.

## Goobstation server and shared code

- Content.Goobstation.Server/Penalties/Systems/OuterSlotPenaltySystem.cs:32 - TryChangeDamage returns a bool, so the old '!= null' was always true: the penalty popup shows even when no damage was applied, and the warning branch could never run. Probably meant to test the bool. The popup still always shows; the unreachable warning was removed. Fixed 2026-12-25: the popup only shows if the clothing did damage.
- Content.Goobstation.Server/StationReport/StationReportDiscordIntergration.cs and StationReportDiscordIntergrationSystem.cs - two near-identical systems both handle StationReportEvent, so each station report is probably sent to Discord twice. One was probably meant to be deleted.
- Content.Goobstation.Server/Supermatter/Consoles/SupermatterConsoleSystem.cs:23-26 (original lines) - an update timer and a 1 second interval were declared but never used. A periodic console refresh was probably intended. The dead fields were removed.
- Content.Goobstation.Client/Vehicles/Clowncar/ClowncarSystem.cs:21-31 - the appearance handler reads the fire mode and the layer state and then does nothing, and PlayAnimation is never called. A fire-mode animation was probably intended. Fixed 2026-12-25: switching fire mode plays the animation and the sounds that the car already had. Since the second round of answers of that day the driver has a button for it.
- Content.Goobstation.Server/Changeling/ChangelingSystem.cs:356 - the screech loops over nearby players but kicks the camera of 'uid' (the changeling) each time. Probably meant gamer.AttachedEntity. Fixed 2026-12-25: every victim's screen shakes, the changeling's own does not.
- Content.Goobstation.Server/Changeling/ChangelingSystem.cs:333 - Next(0, SoundPool.Count - 1) has an exclusive upper bound, so the last sound is never played. Probably meant Next(0, Count). Fixed 2026-12-25: all three sounds can play.
- Content.Goobstation.Shared/Factory/Filters/AutomationFilterSystem.cs:182 - the pattern 'NameFilterMode.End | NameFilterMode.Match' is a bitwise OR giving one combined value. It probably should be 'End or Match'.
- Content.Goobstation.Server/Changeling/ChangelingSystem.Abilities.cs:732 - 'parent != null' on an EntityUid was always true. Probably meant IsValid(); harmless, because TryComp fails on an invalid entity.
- Content.Goobstation.Server/NPC/HTN/PrimitiveTasks/Operators/Specific/PlantBotServiceOperator.cs:33-34 (original lines) - DamageableSystem and TagSystem fields had no [Dependency], so they were always null. They were unused and have been removed.
- Content.Goobstation.Server/Implants/Systems/MindcontrolImplantSystem.cs:26,30 (original lines) - null checks on the non-nullable args.Implanted, probably left over from when it was nullable. Harmless.

## Official server and tests

- Content.Server/Administration/Systems/BwoinkSystem.NameLinks.cs:20: _startWordMinSize is never set, so it is 0 and every word counts as a starting word. The setting CCVars.AhelpQuickInfoStartWordSize (default 4, Content.Shared/CCVar/CCVars.Admin.Ahelp.cs:41) is defined but read nowhere; it was probably meant to fill this field. Fixed 2026-12-25: the setting is read for every message. The links themselves are not shown yet: nothing calls GenerateNameLinks, because Goob's admin help was kept when official added them.
- Content.Server/Administration/Systems/BwoinkSystem.cs:56: _webhookData is never set, so the checks at L423 and L547 that use its guild and channel ids never pass. OnWebhookChanged awaits GetWebhookData(url) twice and throws the result away; OnCallChanged stores its result in _onCallData, so storing it here was probably intended too. Fixed 2026-12-25: the answer is kept, also for custom addresses, and the links to earlier messages are back.
- Content.Goobstation.UIKit/UserInterface/Controls/StaticSpriteView.cs, Draw: used the sprite field _cachedSprite, which was never set, so any view with SpriteOffset = false would have crashed when drawn. It now uses the displayed sprite's own offset, which was probably intended.
- Content.Server/Power/EntitySystems/PowerNetConnectorSystem.cs:32: OnPowerSupplierInit exists but is not subscribed to anything, unlike the matching battery charger handler. It was probably meant to be subscribed to ComponentInit for PowerSupplierComponent.
- Content.IntegrationTests/Tests/DoAfter/DoAfterCancellationTests.cs, CancelRepeatedTilePry: a Goob edit returned early, so the cancel-on-second-use half never ran. The clean-up removed that unreachable half; what the test actually checks is unchanged, but the behaviour named in its title is not covered.

## Fork server code

- Content.Server/_Lavaland/Procedural/Systems/LavalandSystem.Ruins.cs (PatchToPlanet, original lines 384-455): ruin decals never reach the planet. The block needed DecalGridComponent, which DecalSystem now removes at startup. Even when it ran, it placed decals and fallback tiles on the temporary `grid`, which is deleted right after. The source grid was also searched with a box already shifted by the offset. Probably intended: copy the decals to `lavaland`. Fixed 2026-12-25: that is what it does now.
- Content.Server/_DV/CosmicCult/CosmicGlyphSystem.cs:35, Initialize does not call base.Initialize(), so the shared examine text (required cultist count) is never subscribed on the server. Probably intended: call the base. Fixed 2026-12-25: the base is called; only cult members see the count.
- Content.Server/Power/EntitySystems/PowerNetConnectorSystem.cs:52-57, BaseNetConnectorInit only looks for a net when NeedsNet is true, and NeedsNet means `_net != null`. That looks inverted; probably intended: search when there is no net yet. The node groups connect everything anyway.
- Content.Server/Power/EntitySystems/PowerNetConnectorSystem.cs, OnPowerSupplierInit appears never to be subscribed. Probably intended: subscribe it like the other init handlers.
- Content.Server/_Shitmed/Antags/Abductor/AbductorSystem.Vest.cs:27 and :35, `args.EquipTarget != null` on a non-nullable EntityUid was always true. Probably intended: a validity check, or nothing.
- Content.Server/Radio/EntitySystems/RadioSystem.cs:94-97, `listener != null` on an EntityUid was always true. Probably left over from an earlier nullable type.
- Content.Server/_Shitcode/Heretic/Abilities/HereticAbilitySystem.Ash.cs:94 and CombustArea, fire-and-forget async code using Task.Delay. It runs on real time rather than game time, continues through pause or round end, and any exception is lost. Probably intended: game-time timers.
- Content.Server/Shuttles/Systems/EmergencyShuttleSystem.Console.cs:39, the server property hid SharedEmergencyShuttleSystem.EmergencyShuttleArrived, so the shared property was never set. Fixed by deleting the duplicate; nothing read the shared one.

## Shared code

- Content.Shared/EE/Physics/FrictionRemoverSystem.cs:RemoveDampening: it works out damping values on physics sleep but does nothing with them, because the two calls that apply them are commented out ("TODO: fix it"). Probably meant to set the body's linear and angular damping.
- Content.Shared/_DV/Abilities/ItemCougherSystem.cs:~75: the cough delay uses the length of a sound that is rolled separately from the one played. If the sound is a collection, the delay can belong to a different clip. Probably meant to resolve the sound once and use it for both.
- Content.Shared/_EinsteinEngines/Items/RestrictedMeleeSystem.cs:48: the "you cannot use this" popup is sent to the weapon (uid), not a player, so this popup reaches nobody. Probably meant args.User.
- Content.Shared/_DV/VendingMachines/ShopVendorComponent.cs:~16: the component asked for pause handling but marked no field for it. NextDeny and NextEject were probably meant to be [AutoPausedField]; today those timers do not shift when the map is paused.
- Content.Shared/_DV/CosmicCult/Components/CosmicPurifiableComponent.cs:7: pause handling requested with no field to pause. It holds only durations, so this is probably a harmless leftover.
- Content.Shared/_DV/CosmicCult/SharedMonumentSystem.cs:134: args.Actor == null can never be true because it is a non-nullable EntityUid. Probably meant to check for an invalid actor; the earlier TryComp on the actor already covers that.
- Content.Shared/_Shitcode/Weapons/DodgeWideswing/DodgeWideswingSystem.cs: the whole feature is commented out, so items or mobs with DodgeWideswingComponent get no dodge. Probably waiting for a port to the current damage event.

## Status effects

Found while moving everything to the new status effect system (2026-12-25). All of them were there before and still play
the same.

- Reagents that name Adrenaline, SeeingRainbows, Drowsiness, KnockedDown, RadiationProtection, StaminaModifier or Stunned: that
  part of the reagent does nothing. The old keys never existed; they now point at effects that do nothing.
- Humans and most mobs never stutter from the roughly 17 reagents that should cause it, because the species base does not
  allow Stutter.
- Realignment, Rustbringer, Rust Charge and the Spellblade shield were meant to block stuns, and Hulk's anti-stun only
  listens for the old ones. None blocked today's stuns. Fixed 2026-12-25 for all five.
- FeastOfOwls was meant to end the stun after the last step, the Flesh mimic to copy the original's knockdown, Ninjutsu's Dirty
  Kill to paralyse, and LeechingWalkComponent.StunReduction to shorten stuns. None ever worked.
  Dirty Kill fixed 2026-12-25; the other three are open.
- SharedSuperAdrenalineSystem: the changeling's Super Adrenaline stops knockdowns but not stuns, because BeforeStunEvent is only
  raised after the stun has been added.
- SlipperySystem.cs:113 and DelayedKnockdownOnHitSystem.cs:139 ask whether someone can be stunned before they knock them down. Since
  the stun protections work (2026-12-25), they say so in the question, so that the Spellblade shield does not stop slipping and
  falling and a Hulk does not roar at soap. Hulk, the Rust heretic on rust and Realignment stop falls themselves and are skipped.
- Content.Client/Revenant/RevenantSystem.cs: the revenant's stunned sprite is never switched on.
- Harpies: being muted does not close their music window.
- The status part of the "help up" and "shake" interactions never runs.
- Content.Goobstation.Shared/Xenobiology/Systems/EatCorpseSystem.cs:119 removes an effect "Jitter" that does not exist, so
  the target keeps shaking after eating is cancelled. TimedStatusEffects.Jitter would fix it.
- ShadowlingCollectiveMindSystem, around line 104: `return` instead of `continue`, so one thrall that cannot get status effects
  makes the ability skip the remaining thralls.
- CosmicCultSystem: a non-cultist with two cosmic items loses the debuff when one of them is put down.
- HauntSystem: flashes only people who have had some status effect before. Fixed 2026-12-25: it flashes everyone nearby.
- StatusEffectsSystem (official): a refresh in the same tick in which an effect ends is lost. Fixed for the converted effects
  only.

## Found while building the answers of 2026-12-25

By reading the code. Not changed, except where it says so.

- Content.Server/Administration/Systems/BwoinkSystem.cs, ProcessQueue: when posting or editing a Discord message failed, that
  player's later admin help messages were not relayed to Discord until the server restarted. A message that never got an answer
  also kept every player's messages of the next rounds in the old embeds. Official has both. Fixed 2026-12-25.
- The derelict cyborg event can never be chosen in the Dynamic mode: it is a list inside the list, whose price is not read.
  Official has the same. Fixed 2026-12-25, together with the "once per round" check of that entry, which had the same fault.
- Some containers on maps hold their liquid under a name that the item no longer uses, so players probably cannot reach it: the
  spray bottle of bees on both Exo maps, vials on Chloris and in the displaced telescience ruin, and jugs on the Consul shuttle.
- Content.IntegrationTests/Tests/Chemistry/SprayVaporTests.cs, TestSprayingSpaceCleaner (official): has ended without a result
  since at least 2026-12-20, because one of its assumptions does not hold here. It checks nothing until that is looked into.

## Found while building the second round of answers of 2026-12-25

By reading the code and in a running game. Not changed, except where it says so.

- Clown car: a clown who dragged themselves onto the car landed in the back instead of the seat. Fixed 2026-12-25.
- Clown car: it asks for one hand but blocks both, because the check whether somebody can sit down already takes a hand, and it runs twice.
  Fixed 2026-12-26 with official's vehicle system.
- Clown car: the driver is drawn on top of the car, although its settings ask for the car to be drawn over the driver.
- Content.Server/_DV/CosmicCult/CosmicGlyphSystem.cs, ActivateGlyph: when a glyph finishes, the number of cultists is compared
  with the normal number, not with the lower one of a leader who is alone. Such a leader with one helper at the Glyph of Truth gets
  its effect, but also the failure sound, no damage to the cultists and no success effect. Fixed 2026-12-25.
- A cult leader gets the mark for being alone when they are made leader while the cult counts one member, or when the other cultists
  are deconverted (with a mind) until one is left. When the others die or are deleted, the count does not go down, so there is no mark.
- The mark for being alone is never taken away. CosmicCultRuleSystem.OnAddedCultist would do it, but nothing in the code raises its
  event, CosmicCultAddedCultistEvent. A leader who was alone once and then converts others still needs, and reads, 2 instead of 3 at
  the Glyph of Truth. The number on the glyph and the number needed to start it agree in all these cases. Fixed 2026-12-25.
- Clown car: when the key is taken, the clown who still sits in the car keeps the "Quiet back there" and "JukeBox" buttons without being
  the driver. No longer so since 2026-12-26: whoever sits in the seat stays the driver without a key, only the cannon button goes.
