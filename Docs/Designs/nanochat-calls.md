# NanoChat: contact list and calls

Owner's decisions of 2026-12-24. This page says how they are carried out and which judgement calls were made.

## Contact list
- **Who is listed.** Everyone who carries a PDA that has NanoChat and an ID card in it, on the station or elsewhere on
  its map. Somebody off the station sees the list of the station on their map. "Carries" means anywhere on the body:
  hand, belt, pocket, ID slot, backpack. A PDA on a table lists nobody.
- **What is shown.** Name and job title from the ID card, nothing else. The state sent to a client also has the
  NanoChat number, because messages and calls are addressed by it; it is not shown.
- **One entry a person.** Somebody with two PDAs is listed once, with the one in the ID slot first.
- **Copied numbers.** An agent card that copies another card also takes its number. Both people stay in the list,
  because a person who vanishes would give the copying away. A call sends the name and job of the chosen entry along
  with the number, and these decide who is rung. Text chat goes by number alone, as before, so both get the message.
  A modified client could see that two entries have one number, but not which card is the copy.
- **Everyone is listed at the start.** `listNumber` is now on for agent cards, adaptive syndicate cards and the cluwne
  card. It is off for people who are not crew: nuclear operatives, CentCom and the navy, response teams, death squad,
  pirates, ninjas, xenoborgs, HECU, the G-Man, future agents, plain syndicate cards, executive access cards and the
  admin card. The button still hides and lists a person.
- **Titles.** The filter reads only the text on the card, never the player's role, so the list cannot tell an agent
  from the crew. It hides the title, not the person:
  1. The name of a job in a visible department is always shown.
  2. A title is left out if it is an antagonist name, a job outside the visible departments (CentCom, response teams,
     mercenaries), CentCom Auditor, Future Agent or Executive Access, or contains such a name of two or more words, or
     one of the words Syndicate, Pirate, Ninja and Wizard.
  3. Ordinary words are shown although an antagonist or visitor has that name: Apprentice, Contractor, Corporate Agent,
     Diplomat, Familiar, Free Agent, Survivor.
  4. Any other text is shown as typed: custom titles from the ID computer are part of the game.
  The same filter works on the title in the chat list. A person can see how others see them.
- **Dead people** stay listed while they wear their PDA. Dropping them would make the list a death detector.
- **Order.** By name, with a search box over name and job. Departments are not sent.
- **Updates.** Once a second, only while somebody has NanoChat open, the list is built once, and a new state goes only
  to viewers whose list or call state changed, or whose PDA has sent its own window state since. Listing or hiding no longer sends a state to every PDA.
- **Window.** NanoChat opens on the contact list unless a chat was left open. Each row has a Chat and a Call button; an
  open chat has a Call button at the top. A line under the top bar shows a ringing or running call.
- **Gang tip-offs.** The gang mode warns random people whose card is listed. That now includes agent cards.

## Calls
- **When.** `graveshift.nanochat.calls` is on (default), and the common radio channel works by the radio's own rule: a
  powered telecommunications server with the Common key on the same map. Being on the station is not needed. Jammers,
  solar flares and EMP count too, through the same radio events. Otherwise the button is off and its tooltip says why.
  Text messages keep their older rule, which needs both people on the station.
- **Flow.** Call, 30 seconds of ringing, accept or decline, hang up. One call at a time; a ringing one counts. The same
  person can be rung again 10 seconds after an unanswered ring has stopped, so nobody can keep a PDA ringing. A PDA
  with muted NanoChat or muted notifications makes no sound, but still shows the call. Hidden people can be called by
  number.
- **Neutral notices.** A dead or unconscious person's PDA rings until time is up. When a call ends because of the other
  side's state, the notice says only that the line went dead. The person whose side failed is told the reason.
- **End of a call.** Checked four times a second: telecommunications, both cards still in both PDAs, same map, both
  conscious, the PDA on the person or within 2 tiles of them and not on somebody else.
- **Alerts.** One icon at the side of the screen: click to answer while it rings, click to hang up otherwise. Declining
  is done in the PDA. Hanging up works in handcuffs, answering does not.
- **Voice.** A new route, `Call`, gives the partner a clear copy. They hear the speaker in person instead only if that
  is unmuffled and within half of the talking mode's range (`CallInPersonShare`), because a voice fades towards the end
  of its range. The call also comes before loudspeakers and before the radio. Each listener has one route, so nothing is
  heard twice. Bystanders are untouched. Mute, gags, death, masks and voice effects are handled before routing, as for
  radio.
- **Radio key.** What is said while the radio talk key is held stays out of the call, like a typed radio message. A
  radio channel that is always on does not silence the call: both hear the speaker.
- **Text.** Everything said or whispered in local chat also reaches the partner, marked [Call], with radio's name,
  verb, language and deafness rules. It is left out if they are in clear hearing range (10 tiles, or 2 for a whisper).
  Somebody 2 to 5 tiles from a whisper gets the garbled local line and the clear call line. Messages for a radio
  channel are not repeated in the call.
- **Records.** A voice recording made in a call names the speaker and the other person. The admin log has start,
  answer, decline and end with both people.

## Code
- `NanoChatDirectorySystem` (list, title filter, updates) and `NanoChatCallSystem` (calls, text), server.
- The PDA program is older code in `Content.Server` and `Content.Client`, which cannot use our server and client
  projects. It asks through events in `Content.Goobstation.Shared`; the call bar is in `Content.Client/_GraveShift`.
