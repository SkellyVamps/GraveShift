# Pending decisions for the owner

Last revised 2026-12-25. The questions about merits and
demerits no longer apply: that system was replaced. Its answered questions are recorded in
`Docs/Designs/owner-decisions.md` and `Docs/upstream-sync-review.md`, and the earlier text of this file is in the git
history.

## For the morning of 2026-12-25

The owner asked on 2026-12-25 at 12:20 AM Eastern to hold every decision until the morning and keep building. Work goes
on with the plan's settled steps; add new questions here instead of asking.

1. **Older bugs:** which ones to fix (`Docs/older-bugs-found.md`). Those that change what players see or how strong
   something is need the owner's yes: the changeling's screech and its unused last sound, the cultist count on cosmic
   glyphs, floor decals of Lavaland ruins, the outer clothing penalty popup, clown car animation.
2. **Voice panel, second talk key:** it has no default key, as on the owner's other build. Keep that or choose a key.
   **Voice on the Common channel** is off by default (Goob's setting `voice.radio_common`). While it is off, someone whose
   headset only has Common, such as a Passenger, has no voice radio at all and Common 1 to 4 are hidden. Turn it on for
   everyone, or keep it off?
3. **Voice step 3 (disguiser):** starts only after the owner has tried the panel and says so.
4. **Engine crash report:** whether to post the text below to the engine's project.

5. **Job skills, guns:** should bows get the 30% wider spread for untrained people too, and should the nail gun? Both play
   as before for now.

6. **Wraith's Haunt:** it flashes only people who have had some status effect earlier in the round, which looks like a
   leftover of an old change. Should it flash everyone nearby?
7. **Protection against stuns that never works:** Realignment, the Rustbringer and Rust Charge, the Spellblade shield and
   the Hulk were meant to block stuns or knockdowns but do not, and Ninjutsu's Dirty Kill was meant to paralyse. Repairing
   them makes those antagonists and fighters stronger. Repair, or leave as it plays today?

8. **Hacking mishap explosion:** the answers gave no strength. As built, a person on the exact tile takes about 45 damage,
   beside a machine about 11, and beside a closed airlock none, because the door takes it. So at a closed airlock, where
   most hacking happens, the 10% explosion does not hurt the hacker. Keep it, or make it stronger
   (`graveshift.skills.mishap_blast` and `graveshift.skills.mishap_blast_max`)?
9. **Skill handbooks, supply:** one filled bookshelf in five holds a handbook, and the cargo crate with all eleven costs
   1,000. Both numbers are placeholders and decide how easily people learn. Keep them?
10. **Old solution format (one of the last two warnings):** 138 prototypes use it. For 25 things the old data hides a newer
    list. Which is right? Organs of cake cats, bread dogs and banana people hold raw meat protein, the newer list says cake,
    bread or banana ingredients; mice hold 3 protein and 3 mouse bites, the newer list 15 protein; the syndicate cigarette
    holds 10 nicotine and 30 omnizine, the newer list 15 nicotine. Keep what plays today and convert, or take the newer?
11. **Small fixes that came with the clean-up, keep them?** Abductor and wraith windows close after a choice, as their code was
    meant to; admin ghosts finish crafting at once (it never finished before).
12. **Texts and roles found in the log:**
    - Central Command's codeword registry says "no known codewords" all round. Should it list the real ones? Central Command
      could then recognise traitors.
    - The rat king event has no cost for the Dynamic mode, so it never appears there. Give it one (similar pests cost 10)?
    - The mime assassin probably gets neither of the two implants meant for the role. Repairing it makes the role stronger.
    - Admin help on Discord lost official's links to earlier messages when Goob added custom webhooks. Bring them back?
    - Admin help window: any word can become a player link, also short ones. Only words of four letters or more?
    - The dart monkey cube was meant to make an unwrap sound. Add it?

## Standing points

No question is open. The answers on S18 and S19 were built on 2026-12-24.

## Department exams

No question is open. The 127 questions were approved and the exams built on 2026-12-24 (`Docs/editing-exams.md`).

## To check in a running game

- The Service Record and Crew Ledger pages, the lobby counters row, the notes on gated jobs and the audit terminal:
  nothing of the rebuild has been looked at on screen.
- The Exams tab: taking an exam on screen. Voice steps 1 and 1b with real microphones.
- The auditor's shuttle docking on the real station maps. It is tested only on a dock added to the test station; a
  map with no free dock that is not a priority dock uses the arrivals spawn point instead.
- A change, an overturn and a void written to a real Postgres database. The new migrations themselves were applied
  on an empty Postgres 17 database on 2026-12-23 (tests run SQLite only).

## Answered, still to be done: post the engine crash report upstream

The client can crash while connecting to a dual-stack host name (engine code, item 6 of the earlier list). The owner
chose the client setting workaround, which is built; no question is open. **The upstream report has not been posted
yet.** The text below is ready to post; details of the workaround are in `Docs/upstream-sync-review.md`, "Client
connect setting".

**Upstream bug report (for space-wizards/RobustToolbox, ready to post):**

> **Title:** Client can crash with "Collection was modified" in NetManager.ProcessPackets while connecting to a
> dual-stack host name
>
> **Version:** RobustToolbox v299.2.1 (unmodified), Windows, seen in a Debug build; the code path is the same in
> Release.
>
> **What happens:** Rarely (once in about 45 client launches in our test runs), a client connecting to a host name
> that resolves to both an IPv6 and an IPv4 address dies with:
>
> ```
> System.InvalidOperationException: Collection was modified; enumeration operation may not execute.
>    at System.Collections.Generic.List`1.Enumerator.MoveNext()
>    at Robust.Shared.Network.NetManager.ProcessPackets()   NetManager.cs:644
>    at Robust.Client.GameController.Input(FrameEventArgs)  GameController.cs:579
>    at Robust.Shared.Timing.GameLoop.Run()                 GameLoop.cs:195
> ```
>
> Last log lines: `First attempt IP address is ::1, second attempt 127.0.0.1`, then
> `"[::1]:1312": Status changed to InitiatedConnect`. The host name was `localhost`.
>
> **Cause:** `NetManager.CCHappyEyeballs` passes `AttemptConnection` to `HappyEyeballsHttp.ParallelTask`.
> `ParallelTask` awaits `Task.WhenAny(whenAnyDone, timeoutTask).ConfigureAwait(false)`, so after
> `net.happy_eyeballs_delay` (25 ms), or after the first attempt faults, the loop continues on a thread-pool thread
> and calls the task builder there. `AttemptConnection` then runs `_netPeers.Add(peerData)`
> (NetManager.ClientConnect.cs, in `CCHappyEyeballs`) on that thread, while the main thread may be inside
> `foreach (var peer in _netPeers)` in `ProcessPackets`. `_netPeers` is a plain `List<NetPeerData>`.
>
> **To reproduce:** connect clients repeatedly to a host name with both address families (for example `localhost`
> with a server listening on both); it needs the second attempt to start, which with the 25 ms default is the
> usual case. Raising `net.happy_eyeballs_delay` makes it much rarer because the second attempt is then seldom
> started, which supports the diagnosis.
>
> **Suggested fix:** do not touch `_netPeers` off the main thread: either build the task with the main thread's
> synchronization context (drop `ConfigureAwait(false)` for the path that calls `taskBuilder`, or post the builder
> call back to the main thread), or have `AttemptConnection` put the new peer in a concurrent queue that
> `ProcessPackets` drains into `_netPeers` before it enumerates.
