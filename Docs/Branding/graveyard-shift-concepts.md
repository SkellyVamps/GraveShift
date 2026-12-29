# The Grave Yard Shift: brand concepts

Working drafts for the rebrand phase, which happens after the upstream merge is finished and green.
Nothing here is wired into the game yet. Each concept is a complete direction; pieces can be mixed.

**Shared premise:** you are one of the last crews sent to a space station that should already be dead.
Nobody is coming to relieve you. Your only job is to keep it running, or die trying.

**Name usage:**
- Full name: **The Grave Yard Shift**. Short form: **Grave Yard Shift**.
- The repository and code name stays `GraveShift`.
- In everyday writing, "the Shift" works as a nickname ("join the Shift", "the Shift is live").

**Constraint for every concept:** the AGPL/MIT license headers and asset attribution files stay exactly as they are. The rebrand changes names, colours, text and new art only.

---

## Concept 1: "Last Light"

*The station is a lighthouse in a dead sector. If the lights go out, everyone out there goes dark with it.*

### Premise
The corporation went bankrupt years ago. Its stations were abandoned one by one, until one is left: a relay and refuelling post that still keeps a few ships, colonies and refugee convoys alive. Each round, a skeleton crew is woken from cryo-storage to keep it lit for one more shift.

The crew doesn't defend a company. They keep a promise to strangers they'll never meet.

### Tone
Melancholy and warm. Hopeful in a stubborn, lonely way: night-shift factory workers or lighthouse keepers, not space marines. Humour comes from tired people making do: duct tape, cold coffee, swearing at the old generator.

### Taglines
- "Keep the lights on."
- "Someone out there is counting on this light."
- "The last shift. Again."

### Visual identity
- **Palette:**
  - Sodium-lamp amber `#F2A33A`: the station's light.
  - Deep space navy `#0B1426`.
  - Rust `#8C3B1F`.
  - Faded hull grey `#5E6670`.
  - Emergency-strip green `#3FD17A`, for small accents only.
- **Logo:** the station silhouette drawn as a lighthouse, a thin hull with one beam sweeping out. The beam forms the "Y" of "Yard". A small flickering cursor-style block sits at the end of the wordmark ("SHIFT▮") to suggest the light could cut out at any moment.
- **Typography:** a condensed industrial sans for headings (stencil-adjacent, like hull lettering) and a plain monospace for UI flavour text (maintenance terminal feel).
- **Imagery:** long shadows, one warm light source in a cold scene, steam, cables, handwritten tape labels ("DO NOT TURN OFF", "PUMP 3 = BAD").

### Audio
Low hum and distant metal creaks under the lobby. The lobby theme is a slow synth piece with a single repeating "beacon" note. The round-start chime is a lamp buzzing on.

### In-game hooks (mostly text and art, little new code)
- **Lobby/MOTD:** "Cryo cycle complete. Station status: barely. Shift begins in…"
- **Round start announcement:** "Good evening, crew. You are the shift. The light must stay on until relief arrives. Relief is not scheduled."
- **Round end screens:** "The light held." vs. "The light went out at 03:41."
- **Station names:** lighthouse-style names: *Waystation Ember*, *Lamp-7*, *Keeper's Rest*, *Night Beacon Theta*.
- **Job flavour:** engineers are "Keepers", the Captain is "Shift Lead" in the flavour text (the job IDs stay the same).
- **Gameplay tie-ins** that already exist in Goob and official: power and atmos failures, meteors and the station's power grid. A "beacon" status line in the round-end summary showing the share of the round the station had power is a small, optional future addition.

### Patreon / admin-granted perks
Tiers named after light levels: **Ember**, **Lantern**, **Floodlight**, **Lighthouse**. Goob's existing patron perks (cosmetics, OOC colour, loadout extras) map onto them unchanged.

### Why it works
It turns ordinary maintenance work into the heroic act. Every engineer fixing a wire is "keeping the light on". It is the most welcoming of the four for new players.

---

## Concept 2: "Dead Man's Roster"

*Every name on the roster belongs to someone who didn't come back. Sign it anyway.*

### Premise
The station is a **posting of last resort**. The crew are debtors, deserters, convicts on work release and volunteers who had nothing left. Their contract is simple: serve one shift, keep the station operating for whatever is in the cargo bay, and your debt is cleared. Most contracts are settled posthumously.

A battered paper roster hangs by the arrivals shuttle, covered in crossed-out names. You add yours.

### Tone
Dark, gallows humour. Industrial horror kept just short of grimdark. Think of a mining town cemetery with a sense of humour: people joke because the alternative is screaming.

### Taglines
- "Sign the roster."
- "Nobody retires from the Grave Yard Shift."
- "Clock in. Try to clock out."

### Visual identity
- **Palette:**
  - Bone `#E8E0CC`.
  - Charcoal `#1B1B1E`.
  - Oxidised green `#4F6B4A`.
  - Warning yellow `#E5C229`.
  - Dried-blood red `#6E1A1A`, used sparingly.
- **Logo:** a time-clock punch card with the wordmark printed on it. The punch holes spell out a tombstone silhouette, and one corner is torn off.
- **Typography:** a typewriter face for flavour text (contracts and rosters) and a heavy slab serif for the wordmark.
- **Imagery:** stamped paperwork, ink smudges, crossed-out names, rows of personnel lockers with names taped on, a small shrine of ID cards.

### Audio
Mechanical punch-clock "ka-chunk" as the round-start sound. The lobby has a sparse, plucked-string theme with an off-kilter rhythm.

### In-game hooks
- **Lobby:** the late-join and ready-up buttons get flavour text: "Sign the roster" / "Clock in".
- **Round start announcement:** "Shift contract in effect. Terms: keep the station operational. Compensation: debt cleared upon completion or death, whichever comes first."
- **Round end:** a "Roster" panel lists who signed and who "clocked out" (survived) versus "was settled" (died). This reuses the existing round-end player summary with new wording.
- **Memorial:** an optional future feature is a station memorial wall object that lists that round's dead by name. It's a cheap, character-building piece of content.
- **Station names:** grim, workmanlike names: *Settlement Post 9*, *Tally Station*, *Lot 44*, *Final Draft*.

### Patreon / admin-granted perks
Tiers named after contract grades: **Day Labourer**, **Contract Hand**, **Foreman**, **Shift Boss**. Admin-granted perks can arrive as "commendations" (a stamped certificate cosmetic).

### Why it works
It gives every death a ritual and every survival a punchline, which suits SS14's chaotic rounds. It's the most distinctive concept and has the strongest identity for screenshots and posters.

---

## Concept 3: "Vigil"

*The station is dying slowly. You are its night nurses.*

### Premise
The station is treated almost like a living patient: an ageing, half-sentient habitat whose systems fail in sequence. The crew are the **Vigil**, a rotating watch who keep the station breathing through the night until a dawn that may never come. The station's AI is the one who woke them up. It is polite, tired and a little afraid.

### Tone
Quiet, eerie and tender. Medical-drama mood in space: monitors beeping, the station "breathing" through its vents, crew whispering in maintenance halls. Horror arrives as **things breaking**, not monsters, even though Goob's antags still show up.

### Taglines
- "Keep it breathing."
- "Hold the vigil."
- "Until dawn, or until it's over."

### Visual identity
- **Palette:**
  - Monitor teal `#2BB3A8`.
  - Night-ward blue `#122033`.
  - Sterile white `#F0F4F5`.
  - Alarm magenta `#D6336C`.
  - Soft candle gold `#E9C46A`.
- **Logo:** a heartbeat (ECG) line running across the wordmark. It rises into the silhouette of a station before trailing off flat at the end of "SHIFT", with one more faint blip after the flatline.
- **Typography:** a rounded, clinical sans for the UI and a thin, elegant serif for the wordmark and lore.
- **Imagery:** vital-sign readouts mapped onto station systems (oxygen, power, hull), candles in maintenance tunnels, a crew silhouette at a window watching the stars.

### Audio
The lobby theme is a soft ambient pad with a slow heartbeat pulse. The round start is a monitor beep that settles into rhythm. The round end has a flatline variant if the station was lost.

### In-game hooks
- **Round start announcement**, voiced as the station AI: "You're awake. Thank you. I've been holding this together alone for a while. Please keep me breathing until morning."
- **"Station vitals":** a future option is a crew monitor-style display panel showing oxygen, power and hull integrity as "vitals" on the bridge. Much of the data already exists in atmos and power monitors.
- **Round end:** "The station survived the night." vs. "Time of death: 02:17."
- **Station names:** *Ward Nine*, *Hospice Ring*, *Saint Vesper Station*, *Night Watch Delta*.
- **Job flavour:** medical and engineering are framed as two halves of the same care team.

### Patreon / admin-granted perks
Tiers: **Watcher**, **Night Nurse**, **Warden of the Ward**, **Keeper of the Vigil**.

### Why it works
It's the most atmospheric and the most unusual tone in the SS14 space, and it fits roleplay-heavy servers. It also pairs naturally with Goob's voice chat: hushed voices in a dark station is a great moment.

---

## Concept 4: "Overtime" (lighter alternative)

*Corporate abandoned you. The coffee machine didn't.*

### Premise
The same last-crew setup, played as **workplace comedy**. The corporation pulled out but forgot to cancel the crew's contract. HR is a pre-recorded message, the corporate mascot is a peeling poster, and the crew keeps the place running mostly out of spite and habit.

### Tone
Absurdist and upbeat, in the spirit of "office sitcom in a death trap". It suits chaos-heavy, low-roleplay servers.

### Taglines
- "Mandatory overtime. Forever."
- "This station is held together by spite."
- "Your shift has been extended indefinitely."

### Visual identity
- **Palette:**
  - Fluorescent office white `#F7F7F2`.
  - Corporate teal `#1F7A8C`.
  - Sticky-note yellow `#FFE66D`.
  - Hazard orange `#FF6B35`.
- **Logo:** a "Hello, my name is" name tag reading **THE GRAVE YARD SHIFT**, with the last word scrawled in marker over a crossed-out "DAY".
- **Typography:** chunky, friendly rounded sans for headings, and handwriting for sticky-note jokes.

### In-game hooks
- Round start: a recorded HR voice line: "Congratulations on your continued employment. Benefits have been discontinued. Please enjoy your shift."
- Round end awards: "Employee of the Shift" titles from the existing round-end stats (most repairs, most deaths caused, and so on).

### Patreon / admin-granted perks
Tiers: **Intern**, **Associate**, **Middle Manager**, **Regional Overlord**.

### Why it works
It's the easiest to write for, has the lowest risk of feeling grim, and works well in clips and memes.

---

## Recommendation

- **Concept 1 ("Last Light") as the main identity.** It is welcoming, it ties directly into "keep it functioning", and it has a strong, simple logo.
- **Borrow two pieces from Concept 2:** the roster and memorial ritual for deaths, and "clock in / clock out" wording for joining and surviving. They give the brand teeth without making it grimdark.
- **Keep Concept 3's station-AI voice** for announcements if you want more atmosphere later.

## What the rebrand phase will touch (later, not now)

- **Text:** server and lobby name, window title, MOTD, round start and end text, and the main menu logo and splash. These live in the Locale `.ftl` files and the `Resources/Textures/Logo` area.
- **Discord/webhook names, the launcher description and the README.**
- **Goob-named UI strings** shown to players. `Content.Goobstation.*` code namespaces stay as they are, because renaming them would make every future upstream sync painful.
- **Patreon perks:** keep Goob's patron and sponsor system intact. Map its tiers to the new tier names and add an admin command or menu option to grant a tier by hand.
- **Never changed:** SPDX license headers, `attributions.yml` files, RSI `meta.json` credits, or the credits screen's list of upstream contributors.

## Pictures in this folder

- `night-clerk.png` and `night-clerk.svg`: the profile picture of the Night Clerk, the Discord bot of the server. It was drawn from scratch
  for this project, in the colours of "Last Light", and contains nothing from elsewhere. The owner chose this version on 2026-12-28.
  `Docs/discord-bot-setup.md` says where to upload it. The PNG is made from the SVG.
- `night-clerk-banner.png` and `night-clerk-banner.svg`: the banner for the bot's Discord profile (1360 x 480), the Night Clerk's desk at three in the
  morning. Also drawn from scratch for this project, on 2026-12-29. The lower left stays empty, because Discord puts the profile picture there.
