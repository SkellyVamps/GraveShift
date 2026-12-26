# Voice step 4b: voices for characters (design)

Status: choices answered by the owner on 2026-12-25, built. What was chosen while building is in
`Docs/upstream-sync-review.md`, under "Character voices, server part" and "Character voices, editor".

| Question | Owner's answer |
|---|---|
| 1 How different | Clearly different: at most 4 semitones, voice size at most 3 |
| 2 Choosing | Ready-made voices plus two sliders (pitch, voice size) |
| 3 Species | Yes, lightly; each player can turn it off for their character |
| 4 Masks and helmets | Their own sound for each kind: gas mask, cloth mask, plague mask, helmet |
| 5 Copied bodies | The voice belongs to the body: clones keep it, changelings copy it, mind swaps change it |
| 6 Lobby and ghosts | The real voice |

The rest of this document is the design as written before the answers.

## A. Questions for the owner (ready to ask)

**1. How far may a character's voice be from the player's real voice?**
- a) A little: about 2 steps (semitones) up or down. You mostly still hear the player.
- b) Clearly different: up to 4 steps, voice size up to 3. **Recommended**
- c) As on your other build: up to 6 steps, voice size up to 4.
- Reason: today's Deep and High disguises move the voice about 6 to 7 steps. With (c), anyone could have nearly a free disguise.

**2. Ready-made voices or sliders?**
- a) Ready-made voices only (Deep, Gravelly, Soft, Elderly and so on).
- b) Ready-made voices, plus two sliders for fine-tuning: pitch and voice size. **Recommended**
- c) Everything, as on your other build: ready-made voices, seven sliders, a random button and voice codes to share.
- Reason: a good voice in one click, and few ways to make an ugly one.

**3. Should species colour the voice (a hiss for lizards, a wobble for slimes)?**
- a) No, only the player's choice counts.
- b) Yes, lightly, for everyone of that species.
- c) Yes, lightly, but each player can turn it off for their character. **Recommended**
- Reason: it adds flavour without forcing a changed voice on anyone.
- Cyborgs, IPCs, xenos and abductors keep their fixed voice, as you decided earlier.

**4. What should masks and helmets do to the voice?** Today anything that covers the mouth, and space helmets, already make it a bit dull.
- a) Leave it as it is. **Recommended for now**
- b) Give each kind its own sound (gas mask, cloth mask, plague mask, helmet), as on your other build.
- c) No muffling from masks and helmets at all.
- Reason: it already works, and (b) can come later without redoing anything.

**5. Who gets the voice when a body is copied or taken over?**
- a) The voice belongs to the body. A clone keeps it, a changeling gets the voice settings of the person it copies, and after a mind swap you sound like your new body. **Recommended**
- b) As (a), but changelings keep their own voice settings, so a good ear can catch them.
- c) The voice always follows the player.
- Reason: the name and looks already go with the body, and so does the disguiser's setting.
- In every case the player's own microphone is underneath, so nobody becomes a perfect copy.

**6. Which voice do ghosts and people in the lobby have?**
- a) Their real voice. **Recommended**
- b) Ghosts keep the character's voice; the lobby has the real one.
- c) The character's voice in both.
- Reason: that is how it works today, and the lobby shows the account name, not the character.

## B. What the player gets

- The character editor has a new part, "Voice in voice chat". You pick how this character sounds. It changes your real microphone voice, and each character has its own setting.
- "Listen" plays your changed voice to you alone, for up to 30 seconds. It needs the voice page to be connected and offers to open it.
- Existing characters keep your real voice until you pick something.
- Others hear the voice nearby, on the radio and in calls. A disguiser replaces it completely.
- It is separate from the existing "voice" choice (emote sounds) and from barks. The label must say so.

## C. Plan

### Rules for the sound
Order: character voice, then species colour, then mask muffling, then megaphone, then loudness limiter, then radio sound.

| Situation | Voice others hear |
|---|---|
| Built-in voice (cyborg, IPC, xeno, abductor) | Only the built-in one. The editor says so for IPCs |
| Disguiser on, or its test running | Only the disguise. No character voice or species colour |
| Old mask on Robot, Alien, Deep, High, Abductor or Whisper | Only that voice |
| Old mask on None, Radio or Muffled | Character voice, with the mask's sound on top |
| Otherwise | Character voice plus species colour |

A disguise must replace the character voice, not add to it. Otherwise the character's sound would still show through.

### What to port
| From the other build | Verdict |
|---|---|
| `VoiceProfile` (data, `Clamped`) | Port. Move sound creation out of it, so the client needs no sound code. Leave out `FromSeed`; `ToCode` only with 2c |
| `VoicePresetPrototype`, `voice_presets.yml` (13 voices) | Port. Bring Booming, Squeaky and any others inside the limits |
| `SpectralShifter`, `Fft`, `Biquad`, and the needed parts of `Processors.cs` and `VoiceRandom` | Port to the server project |
| `HumanoidProfileEditor.CharacterVoice.cs` | Port the idea; rebuild it in Goob's editor style |
| Species filters in `filters.yml` | Only for 3b/3c; retune |
| `VoiceProfileSystem`, `VoiceModifierSystem`, `VoiceExternalMicSystem`, `VoiceModifierComponent` | Do not port. They are tied to that build's voice chat, and Goob's already covers it |

- **Sample rate:** the other build works at 48 kHz, ours at 16 kHz. Run the shifter at 16 kHz with frame 512, hop 128. The outline that carries the voice size must be averaged over exactly one voice pitch, found anew for each piece (`BeatFinder`), not over a fixed radius of 9 as first written here: that is about 600 Hz, wider than real resonances, so size did almost nothing and pitch dragged the resonances along. Do not copy its step up to 48 kHz, which triples the work. Noise and filters must stay below 8 kHz. The extra delay is 36 ms with pitch or size (measured) and 4 ms without.
- **Why not today's pitch effect:** it moves pitch and voice size together, which gives the chipmunk sound. The ported one moves them separately.
- **Name clashes:** both builds have a `VoiceEffect` and a `VoiceDisguiseComponent` that mean different things.
- **Licence:** that repository is MIT. Keep its notice with the ported files.

### New files
| File | Content |
|---|---|
| `Content.Goobstation.Common/_GraveShift/VoiceChat/VoiceProfile.cs`, `VoicePresetPrototype.cs` | In Common, because `HumanoidCharacterProfile` (Content.Shared) must see them |
| `Content.Goobstation.Common/_GraveShift/VoiceChat/VoiceCharacterComponent.cs` | The voice on the body. Not networked, so other players' programs never get the numbers |
| `Content.Goobstation.Common/_GraveShift/VoiceChat/CharacterVoiceCVars.cs` | Switch and limits |
| `Content.Goobstation.Shared/_GraveShift/VoiceChat/CharacterVoicePreviewEvents.cs` | Start, change, stop, ended |
| `Content.Goobstation.Server/_GraveShift/VoiceChat/Dsp/*` and `CharacterVoiceChain.cs` | Ported sound code and limiter |
| `Content.Goobstation.Server/_GraveShift/VoiceChat/CharacterVoiceSystem.cs` | Spawn, copying, preview, admin reset |
| `Content.Client/Lobby/UI/HumanoidProfileEditor.CharacterVoice.cs` | Editor section |
| `Resources/Prototypes/_GraveShift/VoiceChat/voice_presets.yml`; `species_voices.yml` for 3b/3c | One species list instead of edits in about 20 species files |
| `Resources/Locale/en-US/_GraveShift/voicechat/character.ftl`, a guidebook page | Texts |

### Small marked edits
- **`VoiceEffectProcessor.cs`**: `VoiceEffectSettings` gains the character voice and a `Preview` mark. The chain is rebuilt only when they change.
- **`VoiceChatSystem.UpdateEffect`**: fills in the character voice by the rules above.
- **`VoiceChatSystem.HasRequiredVoice`**: compares the effect, character voice and preview mark. Today it compares the effect alone, so after a body change a few frames could carry the old character's voice.
- **`VoiceChatSystem.HandleLobbyFrame`**: needs the same check, which it lacks today. Without it, the last preview frames could reach the whole lobby after "Listen" ends.
- **`HumanoidCharacterProfile.cs`**: a `CharacterVoice` data field, `WithCharacterVoice`, the copy constructor, equality, hash, and clamping in `EnsureValid`. Random characters stay neutral.
- **`HumanoidProfileEditor.xaml` and `.xaml.cs`**: the section goes below the bark row.
- **`Model.cs`, `ServerDbBase.cs`**: see Database.

### Where the processing runs, and its cost
It runs in `VoiceWebServer.Connection.ApplyEffect`, on the web threads beside the game loop, once per speaker however many people listen.

| | Of one core, per person talking |
|---|---|
| Unchanged voice (measured) | 0.04 % |
| Today's Deep or High (measured) | 0.50 % |
| Character voice with pitch or size (estimate) | 0.5 to 0.7 % |
| Only roughness, breath or brightness (estimate) | about 0.1 % |
| Species colour on top (estimate) | about 0.05 to 0.1 % |

- 10 people talking at once: about 5 to 8 % of one core. 40 at once: about 20 to 32 %. Only people who are talking cost anything.
- Neutral characters keep today's path, byte for byte.
- At the default 64 kbps the traffic does not grow. A changed voice is decoded and encoded once more, a small quality loss that disguises already have.

### Preview
- Today's test needs a body with a disguiser, so the lobby needs its own session-based preview.
- The client sends the unsaved voice and species. The server clamps it and marks the frames. It returns them only to that player and records nothing.
- `HandleFrame` must check for it before the "voice of God", lobby and body paths.
- It ends by button, on closing the editor, on joining the round, on disconnect or after 30 seconds. The server confirms each start and end. Changes are limited to 5 a second.
- In push-to-talk mode the page probably sends sound only while the talk key is held. Check that this works with the editor open; otherwise "Listen" must open the microphone itself.

### Database
- Seven number columns on `profile`: `voice_pitch`, `voice_formant`, `voice_brightness`, `voice_roughness`, `voice_breathiness`, `voice_nasality`, `voice_tremble`. Not null, default 0. The existing `voice` column (emote sounds) stays.
- Store the numbers, not the preset name, so a changed or removed preset breaks no character. All seven are needed even with 2a, because presets use them.
- One migration, `GraveShiftCharacterVoice`, made with `Content.Server.Database/add-migration` for **both Sqlite and Postgres**. It must be newer than `20261224100005`. Do not copy the other build's two migrations, whose dates and snapshots differ.
- Old characters get 0, their real voice. Back up before updating: going back to an older server drops these columns and the chosen voices.

### Export and import
- The data field is enough, and import already runs `EnsureValid`, so edited files are clamped. Old files load as neutral.
- With the same field name (`characterVoice`), character voices exported from the other build should load here too. To be tested.

### Bodies
| Case | How |
|---|---|
| Joining the round | `PlayerSpawnCompleteEvent` has both body and profile |
| Nukies and others with their own character | `AfterAntagEntitySelectedEvent`, when the rule has `AntagLoadProfileRuleComponent`. The other build misses this |
| Cloning, humanoid polymorph, changelings | One marked line in `SharedHumanoidAppearanceSystem.CloneAppearance`, which all of them use. The other build has no copying at all |
| Polymorph into an animal | Real voice, or the creature's built-in one. The character voice returns with the body |
| Mind swap | Stays with the body |
| Wizard mirror | Voice stays. This is why the voice must **not** be set in `LoadProfile`: the mirror builds a fresh profile and would wipe it |
| DNA scramble | Voice stays by default. That is a clue to who it was; mention it to the owner |

With 5b or 5c, the `CloneAppearance` line is replaced by separate handling for each case.

### Admins
- Recordings already store the voice **before** any change, so moderators keep hearing the real person. No change to playback.
- Add record type 4 (character voice) and raise the file version; the reader keeps accepting older ones. The window shows "Character voice: Gravelly" or the numbers.
- An admin log entry when someone joins with a changed voice.
- An admin command resets a player's character voice to neutral for the round.

### Server switch
- `voice.character_voices` (on by default). Off means everyone has their real voice at once, the editor section is hidden and saved choices are kept.
- `voice.character_max_pitch` and `voice.character_max_formant` set the limits and are applied again at spawn.

### Abuse
- **Painful:** hard limits, roughness and breath capped (suggest 0.6), a limiter at the end and presets matched in loudness. Today there is only hard clipping.
- **Unrecognisable:** limits below the disguiser's, and the real voice in the recordings.
- **Evading mutes:** not possible with this. An admin mute follows the account; a player's mute follows the character's name. The voice affects neither.
- **Changed game client:** sound is made on the server and values are clamped there. Someone can still use a voice changer on their own computer, as today.

## D. Tests

1. Neutral voice: every byte unchanged.
2. Sound code: a known tone moves by the chosen pitch; voice size moves separately; extreme or invalid numbers stay finite and within the loudness limit; every preset lies within the limits.
3. Sound through the real connection, modelled on `VoiceDisguiseSoundTest`: each preset is audible and changed.
4. Every row of the rules table. With a disguiser on, the output is the same whatever the character voice.
5. No frame with an old voice after a switch, a body change or the end of a preview, including in the lobby.
6. Preview: only the player hears it, it is not recorded, and it ends in every listed way.
7. Database: save and load on Sqlite; an old row loads as neutral. The existing Sqlite and Postgres snapshot checks (`ServerDbSqliteTests`, `MeritDatabaseTest`) must pass.
8. Export and import, an old file, and a file with out-of-range values.
9. Join, nukie, clone, polymorph and back, changeling, mind swap, wizard mirror.
10. Speaker id and mutes unchanged by the voice; admin mute still blocks.
11. Recordings: old versions still read; the new record comes back.
12. Switch off and on; other clients never receive the voice numbers.
13. Editor: choosing, saving, switching character, hidden when off.
14. Load: 40 speakers with none, 10 and 40 changed voices, against the branch before the change.

By ear, for the owner: whether each voice sounds natural, and the delay when listening to yourself.

## E. Risks and size

- **Sound quality is the main risk.** The ported shifter was tuned for 48 kHz and has not been heard at 16 kHz. Build that part first and let the owner listen before the editor is finished.
- The disguiser has not been heard with a real microphone either. Both touch the same code, so play-test it first.
- The cost is an estimate until test 14 runs.
- The database change affects every character. It only adds columns, but needs a backup.
- `HumanoidCharacterProfile`, the editor and `ServerDbBase` often change in official updates. Keep the edits small.
- Size: medium to large. About 15 to 20 new files, 10 to 12 small edits and one migration for each of the two databases. My guess is 2,000 to 3,000 lines with tests, without the generated migration files.
- Order: (1) sound code and listening sample, (2) profile, database and bodies, (3) editor and preview, (4) admin parts and guide, (5) species colour if chosen.

## F. Chosen here, to be recorded if accepted

- Old and random characters start with the real voice, and the switch is on by default.
- The preview is private, lasts at most 30 seconds and is not recorded.
- Moderators keep hearing the real voice; the character voice is only noted.
- The voice stays after a DNA scramble.
- The numbers for 1b (4 and 3) and the 0.6 cap are my cautious suggestions, not taken from any source.
