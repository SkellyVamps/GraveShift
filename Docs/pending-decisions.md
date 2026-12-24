# Pending decisions for the owner

Last revised 2026-12-23, after the standing points rebuild of the Service Record. The questions about merits and
demerits no longer apply: that system was replaced. Its answered questions are recorded in
`Docs/Designs/owner-decisions.md` and `Docs/upstream-sync-review.md`, and the earlier text of this file is in the git
history.

## Standing points: open

Each row says what the code does now. If a question has already been answered, record the answer here and build it.

| # | Question | Built now |
|---|---|---|
| S8 | Proposed numbers used as written: the auditor's shuttle leaves 3 minutes after docking if empty and 10 at the latest; a report is 40 to 1000 characters. Accept? | As proposed |
| S18 | Should an undone or voided change still count against its author's 48-hour limit for that person? | No: only applied and overturned changes count |
| S19 | An ID card console save with no job picked (access change, rename, title edit): when should the card's title go into the station record? One option is "only when that save changes the card's title", for every card. That lets typed titles through, and stops an access change after a Crew Ledger move from putting the old card title back into the manifest. | A card an antagonist wrote to themselves: never, so a typed title stays on the card only. Every other card: always, as the game did before, so such a save after a Crew Ledger move puts the old title back |

**R1 (from the merits build, still relevant).** A head's card whose station record is gone, written to Passenger at
the ID card console, takes no authority away, because the console sends Passenger with every save of such a card, a
rename included. Writing any other job demotes. Should Passenger demote too? Built: no.

## Command exams per department (owner, 2026-12-22): to do

Recorded in `Docs/Designs/voice-and-exam-notes.md`. The owner reviews the new questions before they go live.

## To check in a running game

- The Service Record and Crew Ledger pages, the lobby counters row, the notes on gated jobs and the audit terminal:
  nothing of the rebuild has been looked at on screen.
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
