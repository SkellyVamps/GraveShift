# Voice plan: owner's instructions and answers (working notes, 2026-12-22)

# Voice for GraveShift: owner's instruction (2026-12-22), to start once the merit system is done
Process: (1) read existing voice/radio/mask/implant code, extend Goob's, don't rebuild; (2) tell owner briefly what exists / missing / difficult;
(3) ask clarifying questions, most important first, each with suggested answer, nothing the code answers; (4) wait, give short plan, code only after approval.
New important thing later -> stop and ask. Do not change the merit system unless voice truly needs it, and ask first.
"some of this may contradict what i said earlier so ask me which option to go with" (order skills-vs-voice, PDA tab, other-repo ranges+colours, websocket in client vs web page, one-per-ear vs left/right/both).
Wants: talking modes whisper/talk/shout (range), a switch, on-screen sign. Radio: two channels at once, each to left/right/both, choose which to talk on.
Disguiser: radio with antag channel includes one; toggled on = everything disguised nearby and over radio; same as implant; both share one setting+toggle;
must change the actual sound; mods can still tell who spoke.
Build order: talking modes -> radio -> disguiser; after each: build, tests, tell owner how to try in game and what was not tested, wait for OK.
Survey workflow launched read-only: task w9la73nnz, run wf_a048e618-48c (returns brief + corrections). Merit build still running: whkys2cpu.

## Survey done (run wf_a048e618-48c). Area reports + brief + corrections saved in this scratchpad as voice_*.md.
## Owner answers 2026-12-22 (not yet in Docs/; record in Docs/upstream-sync-review.md + owner-decisions.md after merit build ends)
1 Microphone: keep the web page for now (no engine change). All other controls move in game.
2 Order: voice next (modes, radio, disguiser), Job-based skills afterwards.
3 Mode switch: key only; one key cycles whisper/talk/shout; default talk; loudness detection off; megaphone still forces shout.
4 Ranges/colours: other repo branch `quirky` (not feature/integrated-voice): 3/10/16 tiles; blue #3D7BE0, off-white #EDEDED, orange #F2994A.
5 Sign: coloured label on chat bar always + range circle ~2.5 s after switching and always while whispering.
6 Mode has no effect on radio.
7 Two channels: owner will SEND A RECORDING of look and behaviour. Words: "Talk with your colleagues on two channels at once: a primary and a secondary one. Fine-tune the channels, the volume and the ear you hear each broadcast in." -> primary + secondary slot, each with channel, volume, ear.
8 Ears: left/right/both per slot; default slot 1 left, slot 2 right.
(Not asked yet, wait for recording: how to choose which slot to talk on; where settings live (PDA app vs popup); voice on Common on/off.)
9 Antag radio = EVERY antagonist channel (not only Syndicate) -> need list of channels from code, confirm in plan.
10 Implant = existing identity mask implant (20 TC) becomes the disguiser.
11 Radio and implant identical; player picks a voice in game AND can type a fake name.
12 Losing source: disguise stops, setting remembered and resumes; with both, losing one changes nothing.
13 Mods: recordings get disguised mark + shown name (recording format change needed, flags byte full); log every toggle and voice choice; admins see real name beside fake in live speaker list.
14 Disguiser covers typed chat too (fake name in text).
15 Old masks (craftable, chrono, voice mask) keep unlocking effects; picker moves in game, shared.
16 Built-in species voice (borg, xeno) WINS over a disguise (change from today: today selected effect overrides).

A PDA program for headset channels (it is another server's UI: rebuild behaviour and arrangement only, own wording/art/names).
Layout: two mirrored halves. Left = primary channel with its talk key shown as a badge; right = secondary channel with its talk key badge.
Each half: chosen channel's icon + name + an X to clear it; a row of four ear buttons (left ear / both ears / right ear / muted; mirrored order on the right half);
a scrollable channel list (department icon, name, a number at the row's right, "*" on Common rows; chosen row highlighted green);
two vertical volume sliders in the centre, one per half. Clicking a row makes it that half's channel; clicking an ear button switches the ear; dragging a slider sets volume.
The list shows SEVERAL numbered channels per department (security command/coordination/investigation/tactical 1-4, common 1-4, bridge, head of personnel, command 1-2).
Talk keys in the recording: one key for primary, a key combination for secondary.
=> answers earlier open questions: settings live in a PDA program; talk choice = one talk key per slot.

## Owner answers after the recording (2026-12-22)
17 Sub-channels: from the start; I propose the list (departments, how many each) in the plan for approval.
18 Row number = how many people are tuned to that channel. The icon on each row is the department/job icon (as security sees on job icons), showing which group has access. (I misread a "star".)
19 Talk keys: each slot gets a button in the program to quickly bind whatever key the player wants (click, press key).
20 Common: "leave both channels unselected so people are not constantly hearing the chatter" -> both slots start EMPTY; nothing heard by voice until the player picks. (Assume Common voice is enabled; confirm in plan.)

## Owner on sub-channels (2026-12-22, later): "for each department give them 2 general channels to use but also role specific ones, for example atmos has a dedicated channel, medical has one for chemist, sci has one for robtics, one for anomly, etc."
Proposed (awaiting approval): Common 1-4; Command 1-2; Security 1-2 + Brig + Investigation; Engineering 1-2 + Atmospherics; Medical 1-2 + Chemistry + Paramedics;
Science 1-2 + Robotics + Anomalies + Artifacts; Supply 1-2 + Salvage; Service 1-2 + Kitchen and Bar + Botany. Open: who may use role channels (whole department vs role only).
Plan otherwise as presented; owner has NOT yet approved the plan or the antagonist list (Syndicate, Gang, Cosmic Cult, Xenoborg, Mothership; Freelance/Future left out pending owner).
Owner: role channels open to the WHOLE department ("easy way to phone a sub-department"). Channel table not objected to. Still pending: explicit plan approval + antagonist list (Freelance/Future).
Owner (2026-12-22): antagonist list = Syndicate, Gang, Cosmic Cult (CosmicRadio), Xenoborg, Mothership; Freelance and Future NOT now, but make adding a channel an easy data change.
"the plan sounds perfect to me, if you have any other suggestions for it lets hear it before we lock it in." -> plan approved in substance; I offered 5 suggestions (speaker label, hear-myself test, disguise-on sign, eavesdropper count, remember ear/volume/keys not channels); await answer, then lock. Coding still waits for the merit build.

## PLAN LOCKED (owner, 2026-12-22). Suggestions answered:
1 Tuned-in count counts EVERYONE on the channel (eavesdroppers included).
2 Slot/speaker label: do it only if there is a clean way that does not break the current voice display; otherwise skip and report.
3 "Hear myself" disguiser test: yes.
4 NO on-screen disguise sign. Instead a bindable quick action (action-bar toggle, keybindable) to switch the disguise on/off; its toggle state is the only indicator.
5 Remember ear, volume, talk keys per player; channels not remembered, slots start empty each round.
Also: sub-channels are voice only, typed radio unchanged; add automated who-hears-whom tests per step.
Coding starts when merit build (whkys2cpu) ends and its review is done. Step order: talking modes -> radio -> disguiser; stop for owner OK after each.
Record all voice answers in Docs/upstream-sync-review.md + Docs/Designs/owner-decisions.md once the merit build no longer edits docs.
2 (owner, final): show the ear via the existing speaker line's fill animation: voice in LEFT ear -> fill animates toward the right; RIGHT ear -> fill animates toward the left; BOTH ears -> fills from the centre outward to both sides like a wave. (Existing level bars in VoiceSpeakerList / VoiceSpeakingOverlay; no separate label.)
Clarified by owner: the animation goes on the little card shown in the BOTTOM RIGHT that indicates who is talking over radio (not the nearby-speaker display). Find which client control that is (VoiceSpeakerList / radio speaker card) when building step 2.

## Owner's decisions on the other fork (2026-12-23)
The owner's fork `SkellyVamps/space-station-14`, branch `claude/quirky-ritchie-a91d6f`, was read. Decided:
1 Port its pieces onto Goob's voice chat (do not replace Goob's).
2 Where it differs from the locked plan above, the locked plan wins.
3 Also bring its wall and door acoustics.
4 Also bring its handheld radio and intercom features (with step 2, radio).
The build plan for step 1 is `voice-step1-plan.md`; its open choices are for the owner.

## Owner's answers on the step 1 plan (2026-12-24)
1 Walls block voice completely; closed doors and windows let some through, muffled and over a shorter distance (step 1b).
2 In vacuum voice needs a radio (step 1b).
3 Default key J; from Talk the first press goes to Shout, the second to Whisper, the third back to Talk.
4 Someone on the speaker's channel who is also near hears them in person within the mode's distance (10 tiles at most),
  over the radio otherwise, never both.
The smaller choices in section 6 of `voice-step1-plan.md` follow its recommendations; say so if any should differ.

## Rule for step 2: when a headset opens the channels menu (owner, 2026-12-24)
Only the headset you are WEARING opens the menu, by pressing E with the mouse over it in its ear slot. Using a headset
that is in your hand must swap it on, as with any clothing (example: a thief quickly puts on a stolen headset).
Cause of the bug in the fork: `Content.Server/Voice/VoiceChannelsMenuSystem.cs` handles `UseInHandEvent` on every
headset and marks it handled, so `ClothingSystem.OnUseInHand` (quick equip) never swaps it; its `OnActivate` also accepts
a held headset. When porting: no `UseInHandEvent` handler; `OnActivate` only for the headset in the user's ear slot; E on
a held headset swaps it on too. The fork's test `UsingYourHeadsetOpensTheMenu` expects the old behaviour: replace it
with one that swaps a held headset with a worn one and checks that no menu opens. GraveShift itself does not have the
bug, because the menu is not in it yet.

## Step 2 go-ahead (owner, 2026-12-24 evening)
Voice was tested in game on GraveShift and works. The owner wants the voice panel of `claude/quirky-ritchie-a91d6f` in
GraveShift too, beside Goob's own voice controls. Answers, which replace the older ones where they differ:
1 A round starts as on the other build: primary = the headset's default channel, secondary = empty (replaces answer 20).
2 You hear radio voice only on your primary and secondary channel, each in the ear chosen for it. Typed radio unchanged.
3 The who's-talking list stays Goob's, bottom right; the other build's draggable box does not come over. The animation of
  a talking person starts at the RIGHT and runs left for the right ear, starts at the LEFT and runs right for the left
  ear, and for both ears looks like today's but starts at the centre (replaces the directions given under suggestion 2).

## Step 3 go-ahead (owner, 2026-12-25)
The disguiser is next, without waiting for the play-test of the panel. Voice on Common is on by default (answer 20 assumed it), and
the second talk key gets a default key.

# Department exams: owner's answers

# Department exams (owner, 2026-12-22, to do AFTER the standing points build workflow whkys2cpu ends)
Owner: "make the exams specific to the department they are working in to make sure they have full comprehension of their job."
Answers:
- Who: heads only. Warden, Atmos Tech, Chemist, Salvage need points only.
- Captain, HoP, station AI: existing 25-question command exam only. A department head (HoS, CE, CMO, RD, QM) passes ONLY their own department's exam (not the command exam).
- Questions: I write ~25 each for Security, Engineering, Medical, Science, Cargo from the repo guidebook/SOP; list them with answers for the owner to review BEFORE they go live.
- Format unchanged: 10 drawn, 8 to pass, 30-min retry, offered once the player has the points for a job needing it, pass permanent. Not needed in open rounds (answer 17).

## Owner's answers while reviewing the draft (2026-12-24)
- Se6: a search on green alert without suspicion needs a SIGNED AND STAMPED WARRANT from the CAPTAIN or HEAD OF PERSONNEL
  (not the Head of Security, not over the radio). The question and the Searches page follow the Green Alert page.
- M8 (internal bleeding): dropped.
- The outdated places in the guidebook are to be corrected to match the game, with every change listed for the owner.
- "The exams should be all good but make sure the exam is easily editable if I need to change it in the future": the 127
  questions are approved. One file per exam in `Resources/Prototypes/_GraveShift/Merits/Exams/`, each question with its
  right and wrong answers next to it; no second file to keep in step. How-to: `Docs/editing-exams.md`.

### Step 2 as built (2026-12-25): the Headset channels panel

Seen in a real client on a test server (panel, PDA program, options tab). Not yet heard with real microphones.

- Opens as a PDA program on every PDA, with E on the worn headset (a held one swaps on), from the chat bar's radio menu, the Voice
  options tab, or a console command.
- Primary starts on the headset's default channel in the left ear, secondary empty in the right ear. If the default is Common and voice
  on Common is off (it is on by default since 2026-12-25), the first usable channel is taken. Channels start fresh each round; ear, volume and keys are remembered.
- Radio voice is sent only to people tuned to the channel with that ear on. The same channel may be in both slots; the primary
  side counts unless its ear is off. Loudspeakers and ghosts work as before; voice-only channels never play on loudspeakers.
- Whole department channels are listed too, and channels a headset can only hear can be picked to listen.
- The second talk key had no default at first; since the answers of 2026-12-25 it is Alt+M, and also Mouse 4, a button on the side of the mouse. Holding both keys talks on both channels, and the voice log names both.
- The always-on channel of the chat bar is always one of the two slots. If a new headset lacks it, the microphone goes back to
  local talking instead of moving to another channel.
- Privacy: listener counts name only channels the asker's own radio has, and bystanders are no longer told which channel a speaker
  is on (Goob sent that).
- A body that can only receive hears the first channel until the player picks another; before, it heard all of them.
- Left for later: handheld radio and intercom windows (built in step 4a), the disguiser (step 3), character voices.

### Step 3 as built (2026-12-25): the voice disguiser

Built after `Docs/Designs/voice-disguiser-design.md` and tested. Nobody has heard it with a real microphone yet.

- A worn, switched-on headset or a built-in radio with the Syndicate, Gang, Cosmic Cult, Xenoborg or Mothership channel has
  one, and so does the identity mask implant. All share one setting and one switch, kept with the body.
- The switch is a button on the action bar and a key without a default. The player's own client makes the button, so nobody
  else can find it. After a lost source it goes back to its old place on the bar. It is the only sign of being on.
- Voice, name, accent, speech style, radio icon and Test are in a Voice section of the Headset channels panel. The section is
  only there for people with a disguiser or an old voice mask; a mask offers the voice alone.
- Test: only the player hears themselves, for at most 30 seconds. The server confirms each start, so nobody believes a
  refused test to be private. Closing the panel ends it.
- Active admins see "shown name (real name)" in the speaker list. The recordings window names both, says whether a disguiser
  or a mask was used and with which voice, and marks the stretch with slanted lines. Playback is the real voice.
- Barks use the sound the server names, so they no longer give a disguised person away.
- Radio chat no longer says which body spoke, for anybody. Only the speaker and active admins are told.
- Guide page: Voice Disguisers, under Antagonists.
- Left for later: handheld radio and intercom windows (built in step 4a), character voices.

Checked with a made-up voice sent through the real voice connection:

| | Likeness to the real voice (1 = same) | Loudness | Work per speaker, of one processor core |
|---|---|---|---|
| Not disguised | 1, every byte unchanged | 1 | 0.04 % |
| Robot | 0.09 | 0.96 | 0.19 % |
| Alien | 0.15 | 0.84 | 0.59 % |
| Abductor | 0.06 | 0.92 | 0.61 % |
| Deep | 0.04 | 0.97 | 0.50 % |
| High | 0.04 | 1.02 | 0.50 % |
| Whisper | 0.11 | 1.01 | 0.31 % |

- The likeness compares the sound waves. It does not say whether a friend would still know the voice.
- With 40 people talking on one spot the game loop needed about 3.0 to 3.6 ms for each 20 ms of speech from all of them, with
  no clear difference between none and ten disguised. The changing itself runs beside the game loop. This was not compared
  with the version before the disguiser.
- Deep and High only shift the pitch. Somebody who records them could shift them back roughly with other software.
- Looked at in a real client: panel, button, typed chat, radio chat, speaker list as player and as admin, recordings window
  and guide page.
- To judge by ear: whether each voice hides a person well enough, and whether switching in mid-sentence clicks.

### Step 4a as built (2026-12-25): handheld radios and intercoms

- The windows of both have a voice volume and the talk key with a button to change it. Frequency, channel, microphone and speaker switches are as before.
- The talk key ("Voice Push-to-Talk (Handheld Radio or Intercom)") has no default. It talks into the open intercom window,
  else a radio in the hands, else one that is worn or in a pocket. An intercom's window also has a "Hold to talk" button.
- The server checks on every frame that the device can still be used, and lets go within half a second if it was dropped, its window was closed or its power failed.
- Voice goes by the frequency, like typed messages. Each frequency of a channel has its own mix.
- A switched-on microphone hears by the rules for ears (walls, doors, air, whisper, talk, shout), within its own range.
- The volume sets how far and how loud a speaker plays voices.
- Admin mute, disguiser, voice of god, jammers, telecommunications, the voice log and the speaker list work as for headsets. The log names the
  channel, not the frequency.
- Choices, repaired faults and open questions: `Docs/upstream-sync-review.md`, "Voice step 4a".
- Left for later: character voices, the station AI talking into intercoms.
