# Updates of the server

## The command "serverupdate"

cmd-serverupdate-desc = Shows the state of server updates, and installs or cancels them.
cmd-serverupdate-help = Usage: serverupdate | serverupdate check | serverupdate install <version> [again] | serverupdate cancel | serverupdate webhook
cmd-serverupdate-wrong = That is not how this command is used.
cmd-serverupdate-wrong-version = Type the whole name of the version, such as graveshift-41.
cmd-serverupdate-sudo = Type this without "sudo". The server has to know who it is, because it keeps asking whether whoever approved an update still has the right to do so.
cmd-serverupdate-hint-version = <version>
cmd-serverupdate-again = If you are sure, type: serverupdate install { $version } again
cmd-serverupdate-running = Running version: { $version }
cmd-serverupdate-running-trial = Running version: { $version }. It is still on trial: it has to run for 10 minutes, and one round for 5 minutes.
cmd-serverupdate-running-unknown = Running version: not known. It does not come from one of our releases with updates.
cmd-serverupdate-limit = Disk limit of the panel: { $limit } MB
cmd-serverupdate-limit-none = Disk limit of the panel: none
cmd-serverupdate-limit-unknown = Disk limit of the panel: not known. As long as "disk_limit_mb" is -1 in the config, no update can be approved.
cmd-serverupdate-space = Used now: { $used } MB. Free on the disk: { $free } MB.
cmd-serverupdate-checked = Last look at GitHub: { $time } UTC
cmd-serverupdate-checked-never = GitHub has not answered since the start of the server.
cmd-serverupdate-release = { $version }: { $text }
cmd-serverupdate-settings = New settings that your config does not have: { $settings }

## Answers

server-update-check-none = There is no newer version that can be installed.
server-update-check-found = Newer versions: { $versions }.
server-update-check-refused = Not accepted: { $versions }.
server-update-check-paused = GitHub wants no more questions for now. Try again in { $minutes } min.
server-update-approved = { $version } is approved. It is downloaded and checked now, and goes in after the round. Until then it can be cancelled.
server-update-cancel-none = There is nothing to cancel.
server-update-cancel-done = { $version } will not be installed.
server-update-cancel-files = { $version } will not be installed. Some of its files could not be deleted; the next download does that.
server-update-cancel-not-written = { $version } will not be installed. But this could not be written down, because the disk is full or can't be written. If the server restarts before that is repaired, look again.
server-update-cancel-stuck = The order for { $version } could not be deleted yet, so it could still go in at the next start. The server keeps trying. Look at the disk, and don't restart the server until "serverupdate" says that it is cancelled.
server-update-too-late = Too late: the server is already ending.
server-update-interrupted = The updates of the server have just begun anew. Please try again.
server-update-error = That did not work. The reason is in the log of the server.

server-update-refused-older = That is not newer than the running version, { $running }.
server-update-refused-newer = { $version } is newer and already approved. Cancel it first.
server-update-refused-already = It is already approved, by { $name }.
server-update-refused-trial = The running version is new and still on trial. Please wait until it has run for 10 minutes.
server-update-refused-webhook = Without a webhook that works, nobody would hear of a failed start, so no update can be approved. { $why }
server-update-refused-limit = It is not known how much space the panel allows. Set "disk_limit_mb" under [graveshift.update] in the config: 0 if there is no limit.
server-update-refused-database = The database does not answer, so it is not known what the update would do with it.
server-update-refused-changed = The release has changed since you looked at it. Please look again.
server-update-refused-disk = The approval could not be written down: the disk is full or can't be written. Nothing was approved.

server-update-warning-failed = { $version } was installed before and ended early twice.
server-update-warning-taken-back = { $version } was installed before and was taken back.
server-update-warning-trial = The running version, { $version }, is still on trial. If the new one is taken back later, the server goes back to the last version that has proved itself.
server-update-warning-branch = { $version } was built from the branch "{ $branch }", the running version from "{ $running }". Perhaps it was only made for a trial.

server-update-built-from = Built from the branch "{ $branch }", commit { $commit }.

server-update-webhook-test = A test of the updates, sent by { $name }. Messages about failed updates will come here.

## The state of a version

server-update-step-new = New. Nobody has approved it.
server-update-step-new-refused = New, but it can't be installed. { $why }
server-update-step-rejected = It can't be installed. { $why }
server-update-step-approved = Approved by { $name }.
server-update-step-download-starts = Approved by { $name }. The download begins.
server-update-step-downloading = Approved by { $name }. Downloading, { $percent } %.
server-update-step-checking = Approved by { $name }. It is downloaded and is being checked.
server-update-step-ready = Approved by { $name }. Ready. It goes in after this round, or earlier if the server is empty or restarts.
server-update-step-hold = On hold. { $why }
server-update-step-installing = The server restarts for it now.
server-update-step-trial = It is running, and still on trial.
server-update-step-running = It is running.
server-update-step-installed = It was installed.
server-update-step-failed = It was installed and ended early twice.
server-update-step-taken-back = It was installed and taken back.
server-update-step-not-installed = Not installed: { $why }
server-update-step-cancelled = Cancelled.
server-update-step-cancelled-why = Cancelled: { $why }
server-update-step-replaced = A newer version took its place.
server-update-step-interrupted = It was interrupted. Please approve it again.

server-update-hold = { $hold ->
    [Approver] Whoever approved it does not have the right "Server" now, or that can't be read. Somebody else can approve it.
    [StaffActions] It was approved on Discord, and staff actions from there are stopped.
    [StaffLog] It was approved on Discord, and the staff log there does not work.
    [Webhook] The webhook for messages about updates does not work.
    [DiskLimit] It is not known how much space the panel allows.
    [Space] There is not enough disk space.
    [Database] The database does not answer, or it or its settings have changed.
    [Disk] A file could not be written or deleted. Perhaps the disk is full.
    [Trial] The running version is still on trial.
   *[other] Something is not right.
}

# The words of start.sh and our own
server-update-why = { $why ->
    [order] the order could not be read.
    [older] a newer version is already in use.
    [files] its files were missing or not the approved ones.
    [old] the approval is older than 7 days.
    [config] the settings of the database were changed after the approval.
    [space] there was not enough disk space for the copy of the database.
    [copy] the copy of the database failed. The panel has more in update/db-error.log.
    [disk] the disk is full or can't be written.
    [went-back] the server went back to an older version after the approval. Approve it again if you still want it.
    [switched-off] the updates were switched off in the config.
    [gone] the release is not on GitHub any more.
    [changed] the release is not the approved one any more.
    [download] the download failed again and again.
    [wrong-file] the downloaded file was not the approved one.
    [wrong-contents] something in the downloaded file was not as it must be.
    [dotnet] it needs another version of .NET than the panel has.
    [try-copy] a copy of the database was tried and failed. The panel has more in update/db-error.log.
    [database-format] the start script can't use the settings of the database. Either the address, name, user or password has an unusual sign in it, or "verify-full" is set for a PostgreSQL older than 16 without a file in "graveshift_ssl_root_certificate".
   *[other] the reason is not known.
}

server-update-off = { $off ->
    [Starting] The server is still starting. Ask again in a moment.
    [SwitchedOff] Updates are switched off in the config.
    [NoStartScript] The server was not started with "bash start.sh", so it can't be updated.
    [NoReleaseInfo] The running version does not come from one of our releases with updates, or a file was changed by hand.
    [NoKey] The running version has no key to check releases with, so it can't be updated.
   *[other] The server does not look for updates.
}

server-update-problem = { $problem ->
    [NoKey] The running version has no key to check it with.
    [WrongSignature] Its signature is not ours. Perhaps somebody has exchanged a file. Look at GitHub before you do anything else.
    [Unreadable] Its description can't be read.
    [OtherVersion] Its signature belongs to another version. Perhaps somebody has exchanged a file.
    [OtherRepository] Its signature belongs to another repository.
   *[other] Something is wrong with it.
}

server-update-source-error = { $error ->
    [Unreachable] GitHub does not answer.
    [RateLimited] GitHub wants no more questions for now.
    [Gone] This release is not on GitHub.
    [Unreadable] The answer of GitHub can't be read.
   *[other] GitHub does not give what the server needs.
}

server-update-webhook = { $state ->
    [Missing] No webhook for messages about updates is set.
    [WrongAddress] What is set as the webhook is not the address of a Discord webhook.
    [Gone] The webhook does not exist any more. Make a new one.
    [NoAnswer] Discord has not said yet whether the webhook works.
    [Works] The webhook for messages about updates works.
   *[other] The webhook does not work.
}

server-update-database = { $kind ->
    [None] It does not change the database.
    [Steps] It changes the database, { $steps ->
        [one] 1 step
       *[other] { $steps } steps
    }. The server saves a copy first.
    [OtherContents] It does not change the database, but steps that were made earlier are different in it. The server saves a copy first.
    [Unknown] The database has steps that this version does not know. It is older, or comes from another line of the code.
    [Sqlite] It needs another database, and SQLite can't be copied before an update.
    [NoPrograms] It changes the database, and the running version has no programs to copy this version of PostgreSQL.
   *[other] It is not known what it does with the database.
}
server-update-database-changed = Steps that were made earlier are different in it.

## What staff hear

server-update-notice-found = There is a new version: { $version }. { $built } To install it: serverupdate install { $version }
server-update-notice-rejected = There is a release with the name { $version } that is not accepted. { $why }
server-update-notice-rejected-many = There are { $count } releases that are not accepted. The first is { $version }: { $why } "serverupdate" lists them. More of them are told at most once a day.
server-update-notice-approved = { $name } approved the update to { $version } ({ $kind ->
    [Console] in the console
    [Game] in the game
   *[Discord] on Discord
}). It goes in after the round in which it is ready, or when the server is empty or restarts.
server-update-notice-cancelled = { $name } cancelled the update to { $version }.
server-update-notice-ready = { $version }, approved by { $name }, is ready. The server restarts for it after this round, or when it is empty.
server-update-notice-ready-instead = { $version }, approved by { $name }, is ready and takes the place of { $before }. The server restarts for it after this round, or when it is empty.
server-update-notice-hold = The update to { $version } is on hold. { $why }
server-update-notice-failed = The update to { $version } was not installed: { $why }
server-update-notice-result = The update to { $version }: { $text }
server-update-notice-proven = { $version } has proved itself. The trial is over.
server-update-notice-running = The server has started with { $version }, approved by { $name }.
server-update-notice-running-unknown = The server has started with { $version }. No approval is on record for it.
server-update-notice-damaged = The file with the approvals of updates is damaged. Whatever was approved has to be approved again.
server-update-notice-webhook = The webhook for messages about updates does not exist any more. No update goes in until there is a new one in the config.

## What players hear

server-update-ready = A new version of the server is ready. It will be installed after this round. The server will be gone for a few minutes.
server-update-ready-long = A new version of the server is ready. It will be installed after this round. The server will be gone for about { $minutes } minutes.
server-update-round-end = The server restarts for the update after this screen.
server-update-put-off = The update of the server has been put off. The server goes on as normal.
