# Voice step 1, talking modes: build plan

Draft of 2026-12-24, from reading the code only; nothing here is built. "The fork" is `SkellyVamps/space-station-14`, branch `claude/quirky-ritchie-a91d6f`, at `0880e07a`. Line numbers are those of that day.

## 0. Findings that shape the plan
1. **Most of the plumbing exists.** The server already has three ranges, a `directRange` per frame, megaphone = shout, and self/log flags for shout and whisper. Step 1 swaps the source of the mode (loudness -> the player's key) and adds the key, the label and the circle.
2. **"No effect on radio" is not true if we only change the range.** `VoiceChatSystem.cs:600-615` gives each listener one path, and direct voice beats radio out to `directRange + 2` tiles.
   - Shouting would take the radio copy away from channel members 10-16 tiles away.
   - Whispering would leave members 3-5 tiles away with silence, because the client cuts sound at 3.
   - Talking already has the same silent band at 10-12 tiles today.
   - The fix is in 2.4.
3. **A shout at about 12.5-16 tiles can be silent.** The client drops a voice whose source entity it does not know (`Client/VoiceChat/VoiceChatSystem.cs:439-444`). `net.pvs_range` is 25, a square side, so entities are only certain to be sent out to about 12.5 tiles. The current 15-tile shout has the same problem. The fix is `FallbackPosition` in 2.3.
4. **Goob already muffles voices through walls and doors on the client** (`GetObstruction`, same file `:460-491`). It never blocks them, so a whisper is audible through a wall.
5. **The fork uses the same numbers**: range 10, scales 0.3 and 1.6, giving 3/10/16. Its colours and 2.5 s circle also match the locked plan.

## 1. Acoustics: separate, as step 1b straight after modes
**Recommendation:** its own commit and owner check, before step 2.
- It concerns nearby voice, so it belongs next to step 1. Step 2's handheld radio and intercom loudspeakers need it.
- It is a different player-facing rule: walls stop voice completely, vacuum is silent, closed doors shorten the reach. The locked plan never mentions those rules, so the owner should confirm them (section 6).
- It touches 14 shared prototype files and server load, and needs per-listener data in the frame message. Mixing it in would hide range bugs.
- Goob's client muffling stays active in step 1.

## 2. Step 1 changes, file by file
New C# files start with `// SPDX-License-Identifier: AGPL-3.0-or-later`. Edits to existing files are marked `// GraveShift`.

### 2.1 Shared
**New** `Content.Goobstation.Shared/_GraveShift/VoiceChat/VoiceTalkMode.cs`
```csharp
public enum VoiceTalkMode : byte { Talk = 0, Whisper = 1, Shout = 2 }   // default(T) == Talk
public static class VoiceTalkModes
{
    public static readonly Color WhisperColor = Color.FromHex("#3D7BE0");
    public static readonly Color TalkColor    = Color.FromHex("#EDEDED");
    public static readonly Color ShoutColor   = Color.FromHex("#F2994A");
    public static VoiceTalkMode Next(VoiceTalkMode m);   // Whisper->Talk->Shout->Whisper
    public static Color GetColor(VoiceTalkMode m);
    public static float GetRange(VoiceTalkMode m, float whisper, float talk, float shout); // Min(whisper,talk) / talk / Max(shout,talk)
    public static VoiceTalkMode Resolve(VoiceTalkMode selected, VoiceTalkMode detected, bool megaphone);
    // megaphone -> Shout; selected != Talk -> selected; otherwise detected
}
```
The server and the circle both call `GetRange`, so they cannot disagree.

**New** `.../VoiceChat/MsgVoiceTalkMode.cs`: a `NetMessage`, `MsgGroups.Command`, one byte, client -> server.

`Content.Goobstation.Shared/VoiceChat/VoiceChatMessages.cs`, `MsgVoiceFrame`: add `public Vector2? FallbackPosition;` after `Range` (`:23`). Read it after `:36` and write it after `:60` as a bool plus two floats. `VoiceSelfFlags` and `VoiceLogFlags` need no change.

### 2.2 Settings: `Content.Goobstation.Common/CCVar/CCVars.Goob.cs`
| Line | Change |
|---|---|
| 510 | `voice.dynamic_range` default `true` -> `false` |
| 513 | `voice.shout_range` `15f` -> `16f`; `SERVERONLY` -> `SERVER \| REPLICATED` (keep ARCHIVE) |
| 516 | `voice.whisper_range` stays `3f`; same flag change |
| after 537 | new `VoiceChatRangeCircle` = `voice.range_circle`, true, `CLIENTONLY \| ARCHIVE` |

`voice.range` (`:474`) is already 10 and replicated. No file under `Resources/ConfigPresets` sets these. A live server with an old saved config can still hold 15 or `dynamic_range = true`; tell the owner.

### 2.3 Server
`Content.Goobstation.Server/VoiceChat/VoiceChatManager.cs`
- After `:52`: `public event Action<NetUserId, VoiceTalkMode>? TalkModeReceived;`
- After `:66`: register `MsgVoiceTalkMode` with `OnTalkMode`. **The server validates here**: if `!Enum.IsDefined(message.Mode)` it ignores the message. The user comes from `MsgChannel.UserId`, never from the payload.

`Content.Goobstation.Server/VoiceChat/VoiceChatSystem.cs`
- `:75` `ListenerMargin` `2f` -> `0.5f`. Routes are rebuilt every tick, and 2 tiles means whisper audio is sent to clients 5 tiles away, where a modified client could play it.
- `:131-132` and `:140-141`: subscribe and unsubscribe `TalkModeReceived` -> `SetTalkMode`.
- Next to `OnMicMute` (`:151`): `public void SetTalkMode(NetUserId, VoiceTalkMode)` and `public VoiceTalkMode GetTalkMode(NetUserId)`.
- `Speaker` class (`:1146`): `public VoiceTalkMode TalkMode;`
- `:213`: make `HandleFrame` public (test entry point).
- `:262-266` become:
```csharp
var detected = _dynamicRange
    ? ToMode(speaker.Loudness.Update(db, _shoutThreshold, _whisperThreshold))
    : VoiceTalkMode.Talk;
var megaphone = HasActiveMegaphone(uid);
var mode = VoiceTalkModes.Resolve(speaker.TalkMode, detected, megaphone);
var directRange = VoiceTalkModes.GetRange(mode, _whisperRange, _range, _shoutRange);
```
- `:288-291`: test `mode` instead of `loudness`. `:534-542`: delete `GetDirectRange`.
- `:307-318`: set `FallbackPosition = group.Position`. Add `Vector2? Position` to `RouteGroup` and `Route.Add`; fill it only for `Direct` when `directRange > _range` (source position, same for all listeners, so it does not split groups).

### 2.4 Listener choice (`BuildRoute`, `:600-615`)
```csharp
var nearRange = MathF.Min(directRange, _range);          // before the loop
if (direct is { } near && CanHear(directOrigin, nearRange, 0f, primary, secondary, out var global)) { /* direct */ }
else if (TryHearRelay(...)) { /* unchanged */ }
else if (_broadcastRecipients.Contains(session)) { /* unchanged */ }
else if (AssignRadio(session, primary, secondary, route)) { }
else if (direct is { } far && CanHear(directOrigin, directRange, ListenerMargin, primary, secondary, out global)) { /* direct */ }
```
- `CanHear` (`:858`) gains `float margin`; the caller at `:842` passes `ListenerMargin`.
- `AssignRadio` (`:621`) returns `bool`: true at `:631` and `:637`, false at the end.
- Result: every tuned listener gets the voice in every mode. Within `min(mode range, 10)` tiles they hear it in person, otherwise by radio.
- **Test helper:** `public List<VoiceAudienceEntry> GetAudience(ICommonSession speaker)` with `record struct VoiceAudienceEntry(NetUserId Listener, VoiceRoute Route, float Range)`. It runs the same `BuildRoute` plus `route.Radio[].Targets`.

### 2.5 Client
`Content.Goobstation.Client/VoiceChat/VoiceChatManager.cs`
- Add `VoiceTalkMode TalkMode { get; private set; }`, `TimeSpan TalkModeChangedAt`, `SetTalkMode(mode)`, `CycleTalkMode()`, `ResetTalkMode()`, `SendTalkMode()`. Inject `IGameTiming`.
- Register the message after `:56`.
- In `OnConnected` (`:139-148`): reset to Talk and send. This also corrects the server's per-user state, which survives reconnects. A reset must not set `TalkModeChangedAt`, or the circle would flash on joining.

`Content.Goobstation.Client/VoiceChat/VoiceChatSystem.cs`
- `:63-64`: use the shared colours. `:196` and `:248`: `Color.White` -> `TalkColor`.
- After `:123` and `:136`: set and clear `ContentKeyFunctions.VoiceCycleMode` -> `_manager.CycleTalkMode()` on press only.
- `:296` `OnRoundRestart`: also `_manager.ResetTalkMode()`.
- `:415-419`: copy `FallbackPosition` onto the stream (new field in `VoicePlaybackStream.cs` near `:69`).
- `:439-444`: if the entity is unknown, or in nullspace because it left view, and the stream has a fallback position, use that position on `listener.MapId`. Otherwise keep the zero-gain return.
- `GetLoudness` (`:274`) still works by comparing ranges, so no extra message field is needed.

**New** `Content.Goobstation.Client/_GraveShift/VoiceChat/VoiceRangeCircleOverlay.cs`
- `OverlaySpace.WorldSpaceBelowFOV`. Register it next to `VoiceChatSystem.cs:114` and remove it next to `:134`.
- Port `DrawRangeCircle` from the fork. Alpha: whisper 0.65, or 1 while speaking; otherwise it fades over 2.5 s after `TalkModeChangedAt`.
- Fill only the whisper circle (0.12 alpha). Radius from `VoiceTalkModes.GetRange` with the replicated settings.
- Hidden when: voice chat is disabled, `voice.range_circle` is off, there is no local entity, the player is dead or critical, or the entity has `StationAiHeldComponent` (its voice comes from a camera).

**New** `Content.Goobstation.Client/_GraveShift/VoiceChat/VoiceModeLabel.cs`
- A `Label`, not a button (locked answer 3: key only). Fixed minimum width so the chat bar does not shift. Visible whenever `voice.enabled`.
- Shows Whisper / Talk / Shout in the mode's colour; tooltip gives the range and the bound key.
- While `Self.Flags` has `Megaphone` and `Self.Activity > 0`, it shows the existing megaphone text in shout orange.
- Hook: `UI/VoiceChatButtons.cs:18`, `yield return new VoiceModeLabel();` first. `ChatInputBox.xaml.cs` needs no edit.

### 2.6 Key binding
| File | Change |
|---|---|
| `Content.Shared/Input/ContentKeyFunctions.cs` after `:74` | `VoiceCycleMode = "VoiceCycleMode"` |
| `Content.Client/Input/ContentContexts.cs` after `:41` | `common.AddFunction(...)` |
| `Content.Client/Options/UI/Tabs/KeyRebindTab.xaml.cs` after `:242` | `AddButton(...)` |
| `Resources/keybinds.yml` after `:60` | `type: State`, `key: J` (no other binding uses J) |

### 2.7 Text and docs
- **New** `Resources/Locale/en-US/_GraveShift/voice-chat/voice.ftl`: `ui-options-function-voice-cycle-mode`, `voice-mode-whisper`, `voice-mode-talk`, `voice-mode-shout`, tooltip.
- `Resources/ServerInfo/_Goobstation/News/VoiceChat.xml:7` says loudness makes you shout, which becomes false. Rewrite it for the key. `:12` says radio users are heard nearby "as if you are speaking normally"; change that to "at your current whisper, talk or shout distance".
- The handoff asks for the fork decision to be recorded in `voice-and-exam-notes.md` before starting. Record the judgement calls in `Docs/upstream-sync-review.md`.

## 3. How it interacts with the rest
| Case | Result |
|---|---|
| Loudness detection | Off by default; tracker kept. If a server turns it on, it acts only while the player is on Talk. |
| Megaphone | Always shout range; the selected mode is kept and returns afterwards. |
| Radio, intercom, handheld microphones | Mode ignored. Microphones still use their own listen range (`:769`), so a whisper into one still transmits. |
| Phones, holopads | Mode ignored; volume still sets reach. |
| Station broadcast | Whole station hears it; people nearby still hear by mode. |
| Voice of God | Handled before the mode code (`:224`); unaffected. |
| Lobby | Handled at `:227`; no effect. |
| Ghosts | Mode applies between ghosts; the living still never hear them. |
| Station AI | Mode sets reach from the camera it speaks through; `FindCamera` stays at 10. |
| Species or mask effects | Change the sound only, not the reach. |
| Muted, critical, dead, sleeping, gagged, mime, stasis | `CanTransmit` (`:249`) runs before the mode is used. Shouting cannot bypass it. |
| Listeners who are asleep, critical or dead | Hear as today. |
| Mode changed mid-sentence | Applies from the next server tick. |

**Typed whisper:** separate, and stays so. It is clear to 2 tiles, muffled to 5, and needs line of sight (`ChatSystem.PrivateAPI.cs:295-327`). Voice whisper is 3 tiles and ignores line of sight until 1b. The key does not change typed chat.

## 4. Fork: port or rewrite
The fork's `LICENSE.TXT` is MIT (Space Wizards Federation), and the voice files I read have no headers. GraveShift is AGPL-3.0-or-later with `LICENSES/MIT.txt` present. MIT code can go in; put this at the top of each ported file:
`// SPDX-License-Identifier: MIT` and `// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f)`.
Its `docs/voice/THIRD-PARTY.md` says the effects code copies no outside code.

| Fork piece | Verdict |
|---|---|
| `Content.Client/Voice/VoiceIndicatorOverlay.cs:151-196` (circle), `:37-38` (colours) | Port in step 1 |
| `VoiceRangeMode`, `VoiceSetRangeEvent` (`Content.Shared/Voice/VoiceEvents.cs:150-164`) | Rewrite as a NetMessage like Goob's others |
| `Content.Client/Voice/VoiceRangeSlider.cs` | Skip: clickable slider, the plan says key only |
| `VoiceRoutingTest.cs:417` whisper/shout test | Port the idea |
| `Content.Server/Voice/Acoustics/{AcousticField,AcousticMath,AcousticTile}.cs` | Port nearly as is in 1b |
| `Content.Server/Voice/VoiceAudibilitySystem.cs` | Port and adapt in 1b |
| `Content.Tests/Server/Voice/AcousticFieldTest.cs`, `VoiceAudibilityTest.cs`, `VoiceIntercomMapTest.cs` | Port in 1b (last one in step 2) |
| Handheld radio, intercom, channel menu | Step 2 |
| Codec, jitter buffer, web server, transcription, character voices | Skip; Goob has its own or it is out of scope |

## 5. Step 1b outline (acoustics)
- **Location:** `Content.Goobstation.Server/_GraveShift/VoiceChat/Acoustics/`. Components `VoiceAcousticBarrier` and `VoiceContainerAcoustics` go in `Content.Goobstation.Shared/_GraveShift/VoiceChat/`.
- **Prototypes:** add the components to the same 14 files as the fork; all 14 paths exist here. Values (penalty/muffle): airlock 3/0.7, glass airlock 2/0.55, high security 6/0.9, firelock 3/0.75, shutter 4/0.8, window 2.5/0.6, reinforced 3.5/0.7, blast door blocks. Check doors and walls under `Resources/Prototypes/_*` too.
- **Routing:** apply it to `Direct`, phone and loudspeaker checks between living players. Ghosts use plain distance. Cache each speaker's result for 0.2 s, because `BuildRoute` runs every tick.
- **Message:** add per-listener `Gain` and `Muffle` bytes to `MsgVoiceFrame`, rounded to about 16 steps so `RouteGroup` still batches. When present, the client skips `GetObstruction`; otherwise walls count twice.
- **Scale differs:** Goob's `stream.Muffle` is a sum of obstruction weights, not 0-1. Convert it.
- **Double muffling:** Goob already muffles people in containers on the server (`GetMuffle`, `:896-903`). Port the container distance penalty only.
- **Cache bug to avoid:** `AirtightSystem.cs:44` raises `AirtightChanged` with a default position on rotation; use `LastPosition` then.
- **Settings:** `voice.acoustics` on/off plus the fork's pressure and barrier settings.

## 6. Open choices for the owner
**Step 1**
1. Default key: **J** (free). The fork left it unbound.
2. Cycle order: **whisper -> talk -> shout -> whisper**, so the first press from Talk is Shout.
3. When it returns to Talk: **on joining and at round start**; kept through death and body changes.
4. Label when the microphone is not connected: **still shown** while the server has voice chat on ("always").
5. Circle: **only you see your own**; hidden when dead, critical or playing the AI. Add an options-menu switch? **Not now**, only the setting.
6. Label during megaphone use: **"Megaphone" in orange**, then back to your mode.
7. Someone near you who is also on your channel: **in person when close, radio otherwise** (2.4).
8. Phones and holopads: **ignore the mode**, like radio.
9. Ghosts: **modes work among ghosts**.
10. Typed chat: **unchanged by the mode**.

**Step 1b**
11. Walls: **block voice completely** (fork behaviour) or only muffle as now? Recommend blocking; typed whispers already need line of sight.
12. No voice in vacuum without radio: **yes**. This is a big change for spacewalks, so ask explicitly.
13. Critical or sleeping listeners hear muffled, as in the fork: **leave as today** unless wanted.

## 7. Tests
`Content.IntegrationTests/Tests/_GraveShift/VoiceChat/`; the project already references Goobstation Client, Server and Shared.

`VoiceTalkModeTest.cs` (plain): cycle order, colours, range clamping, and `Resolve` (megaphone wins; detection only on Talk).

`VoiceTalkModeRoutingTest.cs` (`GameTest`, dummy sessions through `Server.AddDummySession()`, `GetAudience`):
| Speaker | Listener at | Expected |
|---|---|---|
| Talk (default) | 9 / 11 | hears / not |
| Whisper | 2 / 4 | hears / not |
| Shout | 15 / 17 | hears / not |
| Whisper + active megaphone | 15 | hears |
| Any mode, both on one channel | 2, 6, 14, 40 | always hears; the same set in all modes |
| Whisper, critical / muted / asleep | 1 | not (through `HandleFrame`) |
| Ghost, shout | living / ghost at 12 | not / hears |
| Voice of God, whisper | 40 | hears |
| Different map | any | not |

Also test:
- An undefined mode byte is ignored.
- The client's cycle reaches the server.
- Reconnect and round restart return to Talk.
- With `HandleFrame`, the real client receives a frame at 9 and none at 11.
- A shout at 15 with the speaker's entity unknown still has gain above 0.
- The J binding exists and its text resolves.

**Not testable here:** real sound, the look of the label and circle, narrow chat layouts. The owner must play-test with two clients.

## 8. Risks
- The message format changes, so client and server must be updated together.
- The outer part of the shout circle is off screen on normal zoom. That is expected.
- Shout covers about 2.5 times the area of talk, so more traffic; still one encode per speaker.
- `FallbackPosition` tells a client where an unseen shouter is. Direction is audible anyway, and it is sent only for shouts within range.
- In 1b, a 16-tile search covers several hundred tiles per speaker; measure it with many speakers.

## 9. Order
Record decisions -> shared types and settings -> server mode and routing with tests -> client manager and key -> label and circle -> text -> build, linter, integration tests -> owner play-test and OK -> 1b.

### Critical Files for Implementation
- Content.Goobstation.Server/VoiceChat/VoiceChatSystem.cs
- Content.Goobstation.Client/VoiceChat/VoiceChatSystem.cs
- Content.Goobstation.Client/VoiceChat/VoiceChatManager.cs
- Content.Goobstation.Shared/VoiceChat/VoiceChatMessages.cs
- Content.Goobstation.Common/CCVar/CCVars.Goob.cs
