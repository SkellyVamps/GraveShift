# SPDX-License-Identifier: AGPL-3.0-or-later

entity-category-name-station-goals = Station goals
guide-entry-station-goals = Station Goals

## Paper
station-goal-paper-name = station goal directive
station-goal-fax-sender = Central Command
station-goal-paper-letterhead = [color=#006600][head=2]CENTRAL COMMAND[/head][/color]
station-goal-paper-reference = Station goal directive {$id} - {$station} - issued {$time} into the shift
station-goal-paper-rule = ----------------------------------------
station-goal-paper-title = [head=3]{$name}[/head]
station-goal-paper-objectives = [bold]Objectives[/bold]
station-goal-paper-objective = [bullet/]{$task}
station-goal-paper-reward-account = On completion {$credits} credits will be released to the {$account} account.
station-goal-paper-reward-split = On completion {$credits} credits will be released to the station's accounts.
station-goal-paper-reward-none = No payment is attached to this goal; it goes on the station's record.
station-goal-paper-status-note = The strip below updates itself. Examine this directive to read it.
station-goal-paper-signature = - Central Command, Night Operations Desk

## Announcements (plain text, no markup)
station-goal-announce-issued = Central Command has set a station goal: {$name}. {$summary} The directive was faxed to: {$faxes}.
station-goal-announce-issued-no-fax = Central Command has set a station goal: {$name}. {$summary} No fax machine aboard accepted the directive.
station-goal-announce-issued-quiet = A station goal directive from Central Command has arrived at: {$faxes}. Command staff are to brief the crew.
station-goal-announce-replaced = Central Command has replaced the station goal. New goal: {$name}. {$summary}
station-goal-announce-withdrawn = Central Command has withdrawn the station goal "{$name}".
station-goal-announce-completed = Station goal "{$name}" has been met. Well done.
station-goal-announce-completed-reward = Station goal "{$name}" has been met. {$credits} credits have been released to {$account}.
station-goal-account-named = the {$account} account
station-goal-account-split = the station's accounts

## Examine (status strip)
station-goal-examine-open = Status strip - [bold]{$name}[/bold]: in progress, {$percent}% overall.
station-goal-examine-met = Status strip - [bold]{$name}[/bold]: [color=green]met[/color] at {$time}.
station-goal-examine-none = The status strip is blank. No station goal is in force.

## Round end
station-goal-round-end-header = [color=#2ed2fd][bold]Station goal: {$name}[/bold][/color] - {$summary}
station-goal-round-end-met = [color=green]Met[/color] {$time} into the shift.
station-goal-round-end-not-met = [color=red]Not met[/color] ({$percent}% reached).

## Objective and status lines
station-goal-task-technologies = Unlock {$required} further technologies at the research server.
station-goal-status-technologies = Technologies unlocked since the directive: {$current} / {$required}
station-goal-task-bounties = Complete {$required} cargo bounties.
station-goal-status-bounties = Cargo bounties completed since the directive: {$current} / {$required}
station-goal-task-funds = Raise the combined balance of the station's accounts to {$required} credits. It stood at {$baseline} when this directive was issued.
station-goal-status-funds = Combined balance: {$current} / {$required} credits
station-goal-task-salvage-jobs = Complete {$required} jobs from the salvage job board.
station-goal-status-salvage-jobs = Salvage jobs completed since the directive: {$current} / {$required}
station-goal-task-power = Sell {POWERJOULES($required)} with a power transmission laser.
station-goal-status-power = Energy sold since the directive: {POWERJOULES($current)} / {POWERJOULES($required)}
station-goal-task-gas = Sell canisters holding {$required} mol in total of tritium, frezon, BZ, healium, nitrium or pluoxium.
station-goal-status-gas = Refined gas sold: {$current} / {$required} mol
station-goal-task-exosuits = Build {$required} new exosuits and keep them in working order. Vim and H.A.M.T.R. units do not count.
station-goal-status-exosuits = New exosuits in working order: {$current} / {$required}
station-goal-task-hard-currency = Sell {$required} units of refined uranium, diamond or bananium.
station-goal-status-hard-currency = Refined materials sold: {$current} / {$required}
station-goal-task-ash-census = Sell {$required} fauna trophies from Lavaland: watcher wings, legion skulls or goliath hide plates.
station-goal-status-ash-census = Trophies sold: {$current} / {$required}
station-goal-task-night-harvest = Sell {$required} pieces of fresh produce, loose on the pallet or in crates.
station-goal-status-night-harvest = Produce sold: {$current} / {$required}
station-goal-task-midnight-buffet = Sell {$required} whole dishes - bread, cakes or soups, not slices. Bagels, miso soup and birthday cakes do not count.
station-goal-status-midnight-buffet = Dishes sold: {$current} / {$required}

## Goals
station-goal-midnight-oil-name = Midnight Oil
station-goal-midnight-oil-summary = Push the research programme forward before the day shift arrives.
station-goal-midnight-oil-briefing = The laboratories have gone quiet and the board wants results on its desk by morning. Put the station's research points to work instead of letting them pile up.
station-goal-iron-watch-name = Iron Watch
station-goal-iron-watch-summary = Build new exosuits and keep them standing.
station-goal-iron-watch-briefing = Central Command is reviewing which stations can field heavy equipment without calling for help. Robotics is to put new exosuits on the floor and keep them in one piece.
station-goal-lighthouse-name = Operation Lighthouse
station-goal-lighthouse-summary = Keep a power transmission laser fed and firing.
station-goal-lighthouse-briefing = A relay buoy off your bow is running on reserve cells. Set up a power transmission laser with a clear line into open space and give it everything the engine can spare. A laser can be ordered through Cargo; the Chief Engineer's locker holds one.
station-goal-rare-air-name = Rare Air
station-goal-rare-air-summary = Bottle refined gas and ship it out.
station-goal-rare-air-briefing = The fleet tenders are short of refined gas. Atmospherics is to bottle its best work and send the canisters out with Cargo.
station-goal-full-order-book-name = Full Order Book
station-goal-full-order-book-summary = Clear the cargo bounty board.
station-goal-full-order-book-briefing = Our clients do not care what time it is on your station. Work through the bounty board; every department can help fill a crate.
station-goal-rainy-day-fund-name = Rainy Day Fund
station-goal-rainy-day-fund-summary = Build up a cash reserve and resist spending it.
station-goal-rainy-day-fund-briefing = Head office would like proof that this station can hold on to money. Every department account counts towards the total. Earn more than you spend until the reserve is reached.
station-goal-wreck-clearance-name = Wreck Clearance
station-goal-wreck-clearance-summary = Work the salvage job board.
station-goal-wreck-clearance-briefing = The lanes around the station are littered with wrecks, and somebody is paying to have them picked clean. Take jobs from the salvage job board and see them through.
station-goal-hard-currency-name = Hard Currency
station-goal-hard-currency-summary = Refine rare materials and sell them.
station-goal-hard-currency-briefing = The mint needs feedstock that cannot simply be ordered in. Refine what the miners bring home and send it out on the pallets rather than into the lathes.
station-goal-ash-census-name = Ash Census
station-goal-ash-census-summary = Bring back specimens from the ash wastes.
station-goal-ash-census-briefing = Our xenobiologists want to know what is still alive down on Lavaland, and they would like proof. Trophies only - nobody here wants a live one.
station-goal-night-harvest-name = Night Harvest
station-goal-night-harvest-summary = Grow food for a relief convoy.
station-goal-night-harvest-briefing = A relief convoy is loading tonight and its pantry is empty. Hydroponics is to grow whatever grows fastest and send it out fresh.
station-goal-midnight-buffet-name = Midnight Buffet
station-goal-midnight-buffet-summary = Cater for the officers' mess at Central Command.
station-goal-midnight-buffet-briefing = The officers' mess has heard things about your kitchen and would like to find out whether they are true. Whole dishes only, made aboard.

## Admin command
cmd-stationgoal-desc = Sends, shows, re-faxes or withdraws this round's station goal.
cmd-stationgoal-help = Usage: stationgoal send <goalId|random> | stationgoal status | stationgoal resend | stationgoal clear
cmd-stationgoal-hint-action = send, status, resend or clear
cmd-stationgoal-hint-goal = goal prototype id, or "random"
cmd-stationgoal-not-in-round = A station goal can only be sent while a round is running.
cmd-stationgoal-unknown-goal = "{$goal}" is not a station goal prototype.
cmd-stationgoal-no-station = There is no event-eligible station to give a goal to.
cmd-stationgoal-no-goal = No station goal is in force.
cmd-stationgoal-none-possible = No station goal is possible on this station right now.
cmd-stationgoal-sent = Station goal {$goal} sent to {$station} ({$faxes} fax machines).
cmd-stationgoal-replaced = Station goal replaced with {$goal}.
cmd-stationgoal-resent = Directive re-faxed to {$faxes} fax machines.
cmd-stationgoal-cleared = Station goal {$goal} withdrawn.
cmd-stationgoal-status-header = {$goal} for {$station}, issued {$time}, {$state}, {$percent}% overall.
cmd-stationgoal-state-open = open
cmd-stationgoal-state-met = met
