# Voice step 3: the disguiser (design)

Status: built and tested, 2026-12-25; see "Step 3 as built" in the plan. The binding plan is `Docs/Designs/voice-and-exam-notes.md` (answers 9 to
16 and the locked items 3 and 4). Where this file adds a rule the plan does not have, section 13 says so. Facts about
existing code come from reading it, not from running it.

## 1. The feature in short

- A disguiser is in every radio that carries an antagonist channel, and in the identity mask implant.
- One switch and one setting per character, whatever the source. While it is on, the sound of the voice and the shown
  name are changed for everybody else: nearby, over radio, on calls and in typed chat.
- Losing the last source stops it. The setting and the switch are remembered and take effect again with the next source.
- The only sign on the player's own screen is the state of the action button.
- Moderators can always tell: recordings, logs and the live speaker list show who it was.

## 2. What exists and is reused

| Existing part | Used for |
|---|---|
| `VoiceChatSystem` (`Speaker`, `UpdateEffect`, `GetSpeakerName`, `SendSpeakerInfo`) | Choosing the effect and name of a speaker. Extended by the voice identity of section 3.3 |
| `VoiceWebServer.HandleFrame`, `SetEffect`, `VoiceEffectProcessor`, `VoiceEffect` | Changing the sound on the server. No new effect is needed |
| `VoiceRadioSystem.TryGetWornHeadset`, `EncryptionKeyHolderComponent`, `IntrinsicRadioTransmitterComponent` | Finding out which channels a player's radio carries |
| `VoiceMaskComponent` and `VoiceMaskSystem`, `IntrinsicVoiceModulatorComponent` | Masks keep unlocking effects and a name; the implant becomes a source |
| `TransformSpeakerNameEvent`, `TransformSpeechEvent` | The name in typed chat, and hiding the accent |
| `VoiceTuningComponent` (`SendOnlyToOwner`), `VoiceTuningEvents` | The pattern for the new component and its requests |
| `VoiceChannelsControl`, `VoiceChannelsMenuSystem` (Headset channels panel) | The place of the picker |
| `VoiceLogManager`, `VoiceLogSystem`, `VoiceLogsEui`, `VoiceLogsWindow` | Recordings; format extended in section 6 |
| `VoiceGameTest` and the other tests under `Tests/_GraveShift/VoiceChat/` | Test base |

Today a player with an old mask picks the effect on the voice web page. That picker is removed and the page message
`effect` is ignored; the choice moves into the game.

## 3. Data model

### 3.1 Which channels count (data)

`VoiceDisguiserChannelsPrototype`, one entry `Default` in
`Resources/Prototypes/_GraveShift/VoiceChat/voice_disguiser.yml`, field `channels`: `Syndicate`, `Gang`, `CosmicRadio`,
`Xenoborg`, `Mothership`. Adding a channel is one line there.

What this covers in today's data:

| Source | Channel |
|---|---|
| `EncryptionKeySyndie` in any worn headset | Syndicate |
| `EncryptionKeyFuture` | Syndicate, which this key also carries (question 5) |
| `EncryptionKeyGang` | Gang |
| `RadioImplant` (gives a built-in transmitter) | Syndicate |
| Syndicate cyborgs, syndicate pAI, the `MobNukie...` animals | Syndicate |
| Cosmic cultists (transmitter added in code), the colossus | CosmicRadio |
| Xenoborgs, mothership core | Xenoborg, Mothership |

A key counts for whoever wears it, so a captured Syndicate headset works for Security too. A headset in a bag or hand,
or one switched off, does not count. A jammed or unpowered network does not matter: the disguiser is in the radio.

### 3.2 The setting, on the character

`VoiceDisguiseComponent` on the player's body, `SendOnlyToOwner = true`, auto-networked. Added the first time the body
has a source or an old mask, and then kept.

| Field | Meaning |
|---|---|
| `bool Available` | A disguiser source is present now. Set by the server only |
| `bool MaskUnlocked` | An active old mask unlocks the effects now |
| `bool On` | The player's switch. Kept while there is no source. Starts off |
| `VoiceEffect Voice` | The picked voice, shared with old masks. `None` until picked |
| `string? FakeName` | The typed name. Null until typed |
| `string RolledName` | The ordinary name used while none is typed (section 4.3) |
| `bool HideAccent` | As on the voice mask. Starts true |
| `ProtoId<SpeechVerbPrototype>? SpeechVerb` | Null means the ordinary "says" |
| `ProtoId<JobIconPrototype>? JobIcon` | Icon beside the name in radio chat. Null means the "no ID" icon |
| `bool Active` (computed) | `Available && On` |

The component belongs to the body, not the account: a mind swap or a clone does not carry the setting along. Its owner
is the only client that receives it or even its component id. Server-side replays do contain it.

Not added: any component or field on headsets, keys or implants. Those can be seen by other clients.

### 3.3 The voice identity (server only)

Today a speaker has one constant id, and `MsgVoiceSpeakerInfo` maps it to a name. The same id under a real and a fake
name would link the two. `Speaker` therefore gets a voice identity for each name it speaks under:

| Part of `VoiceIdentity` | Why it is separate |
|---|---|
| `ushort Id` | Listeners' programs key streams, mutes and volumes by it |
| Shown name and channel, and who was told | The name of one id never becomes the name of the other person |
| Sequence offset | The browser's running counter would otherwise continue across the switch |
| Encoder state | A fresh codec state, so no audio state crosses over |

- The **real** identities are for the character's own voice name, and for the account name in the lobby. Another body or name
  has another id.
- The **other** identities are used whenever the shown name is not the character's own: disguiser, voice mask, intrinsic
  modulator. A new shown name gets a new id.
- A name that comes back gets its earlier id, so a listener's mute survives switching off and on, also with a mask in between.
  The last eight names of each kind are kept.
- All ids, for everybody, are drawn at random from the free ones. Today they count up, so a late number would stand out.
- The sequence offset is random for both identities, and the first frame after a change carries the start flag.

## 4. Who decides what on the server

The client only asks. Every decision below is made on the server's main thread.

### 4.1 Source

`VoiceDisguiseSystem.Refresh(body)` sets `Available` when one of these holds: the worn, enabled headset has a listed
channel; the built-in transmitter has one; an implanted `VoiceMaskComponent` with `OverrideIdentity` (the identity mask
implant) is present.

It runs on headset equip, unequip and switch, `EncryptionChannelsChangedEvent`, implant inserted and removed, and
transmitter changes, and again each time a route is built. The one-second radio refresh alone is too slow: for up to a
second the name and the voice could disagree.

### 4.2 Sound: first match wins

1. The species' built-in voice (`VoiceChatEffectComponent`: cyborg, IPC, xeno, abductor). Changed from today, where a
   selected effect wins.
2. Disguiser active: `Voice`, or **Deep** if it is `None` or not allowed for disguisers.
3. An active old mask: `Voice` as picked, `None` included. With a disguiser on the body as well, rule 2's voices apply even
   while it is off, because the panel offers those and must not show the switch.
4. The person's own voice.

Voices offered for a disguiser: Robot, Alien, Deep, High, Abductor, Whisper. Not offered: `None`, `Radio` and
`Muffled`, because the person stays recognisable. With only a mask, the list is today's. Muffling and megaphone come on
top as today.

### 4.3 Name: first match wins

1. Disguiser active: `FakeName`, else `RolledName`. This also applies to species with a built-in voice.
2. Today's rules (voice mask, modulator, heretic cloak and so on).

`RolledName` is an ordinary human first and last name, rolled again if a character in the round has it. It stays the
same until the player types one. "Unknown", the mask's default, would announce a disguise.

`VoiceDisguiseSystem` handles `TransformSpeakerNameEvent` on the body **after** the inventory, implant and action relays,
sets `VoiceName` and `SpeechVerb`, and sets a new field `Disguised` on the event. Everything that already uses the event
(say, whisper, radio, telephones, holopads, tape recorders, cameras, NanoChat call text) then follows.

### 4.4 Requests

Handled for the session's own body only, refused while dead or without the component, limited to 5 a second. Voices are
checked against the allowed list; names are cleaned and cut like voice mask names; an empty name means the rolled one.
Copying the name of a real crew member is allowed: that is what the disguiser is for.

### 4.5 No moment with the real voice

Effects are applied on the web thread, names on the main thread, so frames can be in between at the switch.

1. Switching on calls `SetEffect` at once, not at the 500 ms refresh.
2. Each `VoiceWebFrame` carries the effect it was really processed with (`Applied`).
3. The main thread drops a frame whose `Applied` is not the effect required now. That is a few 20 ms frames at a switch.
4. `ApplyEffect` returns nothing, instead of the original, when a frame that needs an effect cannot be decoded. Today it
   passes the original on.

Undisguised speakers without an effect skip all of this apart from one comparison.

## 5. Where the real name or voice could reach another player

| # | Place | How it is closed |
|---|---|---|
| 1 | Same speaker id under both names | Voice identities (3.3) |
| 2 | Ids that count up | Random ids for everybody |
| 3 | Continuing sequence numbers | Random offset per identity, start flag |
| 4 | Frames processed before the switch | 4.5 |
| 5 | Undecodable frames passed on unchanged | 4.5, point 4 |
| 6 | Name changes on the refresh, voice at once | Both resolved together when a route is built (4.1) |
| 7 | Ids of contributors in mixed radio streams | The shown identity's id is pushed into `VoiceRadioMixer` |
| 8 | Mutes: a mute on the real person silences the fake one and shows the link | Mute checks use the shown identity's id. The verb on a visible body follows the id in use |
| 9 | Radio chat: `ChatMessage.SenderEntity` and the name link hold the real entity | Both left empty for everybody's radio messages, since an empty sender on some would mark the disguised. The speaker gets a copy with their own entity, so their chat does not ping them; active admins get the entity and a working name link. Each message has a random key instead, by which the admin action Erase finds it |
| 10 | Local chat needs the entity for the speech bubble | Kept: the body is in view anyway. The name colour is computed from the shown name, not the entity |
| 11 | `WrapRadioMessage` uses the species' speech verb and font even with an override | Uses the event's verb when `Disguised` |
| 12 | Tape recorder stores the real verb | Stores the event's verb |
| 13 | Job icon and job name from the ID card in radio chat; the icon event is not relayed to implants | `VoiceDisguiseSystem` answers for the body: chosen icon, else "no ID" |
| 14 | Muffled whisper shows the visible identity, not the voice name | Uses the voice name when `Disguised` |
| 15 | Accent in typed text | Hidden while `HideAccent`, as the mask does |
| 16 | Bark voice picked in the character editor | `PlayBarkEvent` gets a bark voice id that is filled in for everybody; for the disguised it is one picked from the shown name |
| 17 | Species speech sound and language | Unchanged. Both come from a body in view, or are the player's choice |
| 18 | The action button: a server-side action sits inside the body, and its "toggled" state can be sent to nearby clients | The button is a client-side action made by the owner's client (section 7). The server has no such entity |
| 19 | The component | Owner only (3.2) |
| 20 | Picker windows | Raw requests from the owner; no window state stored on an item |
| 21 | Real name for admins | A message of its own, sent only to active admins (section 6.3). No empty field in the common message |
| 22 | Listener counts in the panel | Numbers only; no change |
| 23 | Web page | The own page loses its `voiceChanger` flag and picker. The public `/voice` endpoints hold no player data; no change |
| 24 | Phones, holopads, intercoms, cameras, NanoChat calls | Same frames and same name event; covered by 3.3 and 4.3 |
| 25 | Agent ID card renamed by the implant | Existing implant feature; follows the shown name (section 8) |
| 26 | Popups, sounds | Switching makes none, for anybody |

**What stays possible.** Someone who sees a body talk can match the voice to it. A person's way of speaking, and voice
stopping under one name as it starts under another, cannot be hidden. Two people with the same shown name have different
ids; the normal client shows nothing of that, a changed client could. Server replays contain everything.

## 6. Moderators

### 6.1 Recording format

Today: file mark `GVL1`, a version byte (1), the user name, then records of type 1 (frame) and 2 (character name and
channel). The frame's flags byte is full. The reader ignores other versions, and stops at an unknown record type.

New: version byte 2, and a record of **type 3, shown identity**:

| Field | Type |
|---|---|
| Record type | byte, 3 |
| Marks | byte; bit 0 = disguised, bit 1 = by the disguiser (otherwise a mask) |
| Voice | byte, the `VoiceEffect` heard by others |
| Shown name | string, same encoding as type 2 |

- Written before the next frame whenever one of these values changes, and once when a file is opened for writing. It
  holds until the next type 3 record.
- The reader accepts versions 1 and 2 and all three record types in both. A version 1 file has no type 3 record, so it
  plays as today with no mark.
- A file started by the old version and continued after an update keeps version byte 1 and gets type 3 records; the new
  reader handles that. Going back to an older server version makes new files unreadable there, not damaged.
- The **real** voice stays recorded, as today, so a moderator can recognise the person.
- Test audio (section 7) is not recorded, because nobody heard it.

`VoiceLogSegment` gets `bool Disguised`, `string? ShownName` and `VoiceEffect ShownVoice`. A change of any of them starts a
new segment. The timeline label reads "Real name as Shown name"; the segment gets a hatched edge, so it does not depend
on colour.

### 6.2 Admin log

One entry each for: switched on or off, voice picked, name set, style changed, source gained or lost while on. Each names the
player, the shown name, the voice, the radio icon and the source. Typed chat is already logged with both names.

### 6.3 Live speaker list

`MsgVoiceSpeakerReal` (speaker id, real name) goes to active admins only, for each identity whose shown name is not the
real one, together with the normal `MsgVoiceSpeakerInfo`. The card shows "Shown name (Real name)". Becoming an active
admin sends the current ones; on de-admin the client clears them and gets no more.

## 7. Picker, action and test (client)

**Picker.** A section "Voice" in the Headset channels panel, shown only while `Available` or `MaskUnlocked`:

- a drop-down of voices;
- with a disguiser: a name field, "Hide accent", and speech verb and radio icon under "More";
- with a disguiser: a button "Test".

There is no "you are disguised" text, icon or colour. The section looks the same with the switch on or off. The name field
shows the rolled name in grey.

**Action.** "Voice disguise", visible only while `Available`. The client makes the action entity itself when the component
says so, marks it `ClientExclusive`, and sets "toggled" from `On`. The action system keeps client-made actions when server
states arrive, and saved mapping actions already work this way. Pressing it sends `VoiceDisguiseToggleEvent`. It can be put
in any action slot and used with that slot's key. A key function "Voice disguise" is added too, without a default key.

To check while building: Goob's saved action bar must put the button back in its slot after the source was lost.

**Test.** While testing, the player's voice gets the picked voice and goes back to that player only. Nobody else hears
anything, also when the switch is off. It ends by the button, by closing the panel, on losing the source, or after 30
seconds. The existing "hear myself" setting is unchanged and plays what others hear.

## 8. Interplay

**Old masks.** Craftable, chrono, chameleon and other voice masks keep their windows, names and verbs. They unlock the
picker's voices, without switch, rolled name or test. With an active disguiser on top, the disguiser's name and voice
count. When it goes off, the mask's name is shown again. Putting on or taking off a mask never changes the setting.

**Identity mask implant.** Its voice name, verb, accent and icon move to the shared setting, and its action opens the
Headset channels panel at the "Voice" section. Its other two abilities stay with the implant and follow the shared switch:
the examined name becomes the shown name, and the worn agent ID is renamed. Radios do not get these two (question 1).
Today the implant works from the moment it is implanted; now it starts off like a radio (question 2).

**Species voices.** Cyborgs, IPCs, xenos and abductors keep their sound and get the fake name. The picker says "Your own
voice is kept" instead of the drop-down. "Test" plays the species voice.

**NanoChat calls.** The call window shows the name and job of the card, not of the voice, so a disguised caller must also
think of the card. The voice and the live text of the call use the shown name.

**Radio slots.** The disguise applies to both slots and to nearby talk, on every channel, also Common. It does not follow
the channel in use. Changing the primary or secondary channel does not touch it. The panel's slots are per headset, the
disguise per body.

**Typed chat.** Say, whisper and radio use the shown name. Emotes, LOOC and OOC do not change. The speech bubble uses the
shown name when it shows names. Examining a disguised person shows what it does today.

**Megaphone, whisper, shout.** Range, colours and talking modes do not change. Whether somebody talks loudly is not hidden.

**Death, ghosts, lobby.** A ghost and a lobby player have no source; their names are as today. A revived body has its old
setting.

**Voice of God.** A separate stream; not touched.

## 9. Cost

- Undisguised speaker: one comparison per frame and no copy, no extra coding step, no added delay.
- Disguised speaker: one effect, as with a mask today, on the web threads.
- The source check on route building looks at one headset and one component.
- A second identity costs one encoder and a set of listeners, only for those who used one.

To measure in the build: 40 speakers, none and ten disguised, against the branch head.

## 10. Shared types

All in `Content.Goobstation.Shared/_GraveShift/VoiceChat/`, namespace `Content.Goobstation.Shared._GraveShift.VoiceChat`,
unless stated. The server part creates them; the client part does not change them.

| Type | Members | Direction |
|---|---|---|
| `VoiceDisguiseComponent` | as 3.2 | server to owner |
| `VoiceDisguiserChannelsPrototype` | `HashSet<ProtoId<RadioChannelPrototype>> Channels` | data |
| `VoiceDisguiseVoices` (static) | `Default`, `ForDisguiser`, `ForMask` | both |
| `VoiceDisguiseToggleEvent` | `bool On` | client to server |
| `VoiceDisguiseSetVoiceEvent` | `VoiceEffect Voice` | client to server |
| `VoiceDisguiseSetNameEvent` | `string Name` (empty = rolled name) | client to server |
| `VoiceDisguiseSetStyleEvent` | `bool HideAccent`, `SpeechVerb`, `JobIcon` | client to server |
| `VoiceDisguiseTestEvent` | `bool Testing` | both ways: the server answers when it ends |
| `VoiceDisguiseOpenEvent` | none | server to client, from the implant's action |
| `MsgVoiceSpeakerReal` | `ushort Speaker`, `string Name` (empty = clear) | server to active admins |
| `VoiceLogSegment` (existing, `Shared/VoiceChat/VoiceLogs.cs`) | adds `Disguised`, `ShownName`, `ShownVoice` | server to admins |
| `TransformSpeakerNameEvent` (existing, `Content.Shared`) | adds `bool Disguised` | server |
| `PlayBarkEvent` (existing) | adds the bark voice id | server to client |

The toggle carries the wanted state, not "change it", so two quick presses cannot end up wrong.

## 11. Split of the work

**Server part**

1. The shared types and the prototype file.
2. `Content.Goobstation.Server/_GraveShift/VoiceChat/VoiceDisguiseSystem.cs`: source, requests, name, verb, accent, icon,
   admin log, implant extras.
3. `VoiceIdentity` in the same folder, and its use in `VoiceChatSystem`, the radio mixer calls and the speaker messages.
4. `VoiceWebServer`: `Applied` on frames, failing closed, ignoring `effect`; removal of the picker from `index.html` and
   `voice.js`.
5. Small marked edits in `ChatSystem`, `RadioSystem`, the tape recorder, `BarkSystem` and `VoiceMaskSystem`.
6. Recording format, `VoiceLogSystem`, `MsgVoiceSpeakerReal`.
7. All tests of section 12 marked S.

**Client part** (needs only section 10)

1. `Content.Goobstation.Client/_GraveShift/VoiceChat/VoiceDisguiseSystem.cs`: action, key function, requests, test state.
2. `VoiceDisguiseControl.cs`: the "Voice" section, placed in `VoiceChannelsControl`.
3. Speaker card with the real name; the bark voice id; recording labels in `VoiceLogsWindow` and `VoiceLogTimeline`.
4. Texts in `Resources/Locale/en-US/_GraveShift/`, the action icon, the guide page.
5. Tests marked C, and the pictures.

The two parts share no file apart from the shared types. The web page belongs to the server part.

## 12. Tests

In `Content.IntegrationTests/Tests/_GraveShift/VoiceChat/`, on `VoiceGameTest`. Its `HandleFrame` helper must fill `Applied`
and `Raw`.

| Test | Part |
|---|---|
| Each listed channel gives a source by headset key, transmitter or implant; Common, Freelance and Security do not | S |
| Headset off, in the hand, or key pulled: the source is gone at once, name and voice change on the same frame | S |
| Radio and implant: losing either changes nothing, losing both stops it, regaining one resumes voice, name and switch | S |
| On: a nearby listener, a radio listener, a phone, a holopad and a NanoChat call partner all get the shown name and the effect | S |
| On: say, whisper, muffled whisper and radio text hold the shown name; no message to others holds the real name or entity | S |
| Off, or never used: names, frames and bytes as before the change | S |
| Same id after off and on with the same name; new id after a new name; never the real id | S |
| Sequence numbers and ids of the two identities are unrelated; the first frame carries the start flag | S |
| A frame processed without the effect, or undecodable, is not sent while disguised | S |
| Muting the real person does not mute the shown one, and the other way round | S |
| Built-in species voice beats disguiser and mask; the name is still the shown one | S |
| Mask only: voices, name and `None` as today. Mask and disguiser: the disguiser counts | S |
| No voice picked gives Deep; `Radio`, `Muffled` and `None` are refused for a disguiser | S |
| The state sent to a second client has neither the component nor a changed entity when the switch is used | S |
| Radio icon, verb, font and accent do not show ID card, species or accent | S |
| Implant: examined name and agent ID follow the switch; a radio changes neither | S |
| Requests from others, from the dead, too fast, too long, or with a bad voice are refused | S |
| Test audio reaches only the speaker, is not recorded, and ends on source loss and after 30 seconds | S |
| A stored version 1 file still parses to the same segments (a small file made by the present writer, kept as test data) | S |
| Version 2: marks, shown name and voice come back; a version 1 file that is continued reads fully | S |
| Real name message: active admin yes, player no, de-admin clears it | S |
| Each switch, voice and name change makes one admin log entry | S |
| The action appears and goes with the source, its state follows `On`, and a second client sees no such action | C |
| The picker shows the right voices for disguiser, mask only and species voice, and no sign of being on | C |
| The speaker card shows the real name only with the admin message | C |

Existing tests to run again: voice log names, voice tuning, voice panel, and official's voice mask and implant tests.

By ear, for the owner: whether each voice hides a person well enough, and whether a switch in mid-sentence clicks.

## 13. Decisions

### Chosen here

- A disguiser with no voice picked uses Deep.
- `Radio` and `Muffled` are not offered as disguises.
- The disguiser beats a mask when both are active.
- A listener's mute applies to the shown person only. Otherwise a sudden silence would give the person away.
- Moderator marks also cover masks, told apart from the disguiser.
- The test is private and lasts at most 30 seconds.
- The extra key has no default.
- Masks get a separate speaker id too, which closes the same leak for them.
- The setting stays with the body.

### Questions for the owner

All answered on 2026-12-25 as built: `Docs/upstream-sync-review.md`, "Voice disguiser: answers and choices".

1. **Implant extras.** Today the 20 TC implant also changes the examined name and renames a worn agent ID. The plan says
   implant and radio behave the same. To be built: the implant keeps both, radios do not get them. Otherwise a radio would be a
   full identity change for the price of a key, or the implant would lose what it is bought for.
2. **Implant at the start.** Today it works at once after implanting. To be built: it starts off, like a radio.
3. **No name typed.** To be built: an ordinary made-up human name. The other choice is "Unknown", which masks use but which tells
   everyone that somebody is hiding.
4. **Radio icon.** To be built: "no ID" until the player picks one. A crew icon would hide better, but claims a job the player
   did not pick.
5. **Future key.** You left out the Future channel for now, but its key also carries Syndicate. To be built: it counts, because
   the rule looks at channels.
