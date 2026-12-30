#!/bin/bash
# SPDX-License-Identifier: AGPL-3.0-or-later
#
# GraveShift: starts the server and installs approved updates. Start command in the panel: bash start.sh
#
# Everything it has to remember is in files, so it can be killed at any point and goes on at the next start.
# The panel waits for the words "Server" and "Version" side by side as the sign that the game is up. Never print them here.
#
#   start.sh [arguments for the game]   the start command
#   start.sh try-copy                   for the game: a whole copy of the database that is only counted. Prints "COPY bytes seconds"
#   start.sh database-sum               for the game: checksum of the [database] lines, the value CONFIG of an order
#   start.sh cancel graveshift-41       for the game: ends a download with all its children and deletes what it has made
#   start.sh self-test                  looks whether this script can work here. Changes nothing
#
# Files from the game, one KEY=VALUE per line (write each under another name, flush, rename):
#   update/ready       the order; it is carried out at the next start, however the game ended:
#                      VERSION SHA256 COPY=yes|no CONFIG DATABASE LIMIT_MB MADE (seconds since 1970)
#                      and with COPY=yes: COPY_MB COPY_SECONDS, as try-copy measured them
#   update/db          HOST PORT NAME USER PASSWORD MAJOR, and if set: SSLMODE SSLROOTCERT. For try-copy and with COPY=yes.
#                      Without an order it is deleted at each start, so write it again after a restart
#   update/settings    PING (number of a role), COPY_DAYS (90, 0 = no limit). Both can be left out
#   update/webhook     only the address
#   update/leaving     "update graveshift-41" or "uptime": the game ends on purpose
#   update/trial/      deletes not-started and not-proven; makes migrating before it changes the database, and leaves it there, because the
#                      time counts from the start of the game (deletes it only if a step fails); where = "lobby" or "round";
#                      refused (without a trial: update/refused) = unreachable, newer-database, other-database, no-copy,
#                      or because of wrong settings: wrong-config (a mistake in the file itself), wrong-login, no-database, no-rights,
#                      or cannot-change: the user may read the database, but not make its steps
# Files for the game: update/result (RESULT VERSION WHY; WHY: see not_installed), update/trial/info, data/updates/last, data/updates/blocked,
#                     data/clerk-stopped
#
# Stop is a SIGINT for everything here. It also kills the small programs this script is just using, so after it nothing that they said may be
# believed: ask STOPPED before drawing a conclusion, and run what belongs together through "undisturbed".
# Never put two $( ) into one command here, only one after the other: if Stop comes during the first, bash 5.2 loses it or breaks off.
#
# shellcheck disable=SC2015    # "a && b || c" is meant that way here: c for whatever failed
# shellcheck disable=SC2329    # functions that are only called through "undisturbed"
#
# Raise this number with every change, otherwise servers keep their old script.
SCRIPT_VERSION=5

V=versions                      # one folder for each version; current.txt has the name of the one in use
U=update                        # orders and marks. A Reinstall deletes it
T=update/trial                  # the last update
COPIES=data/database-copies
CONFIG=server_config.toml

VERSION='graveshift-[0-9]{1,9}'
SHA='[0-9a-f]{64}'
NUMBER='[0-9]{1,12}'
COPY_FILE="$COPIES/[0-9]{8}-[0-9]{6}_before_$VERSION\\.sql\\.gz"
WEBHOOK='^https://(ptb\.|canary\.)?(discord|discordapp)\.com/api/(v10/)?webhooks/[0-9]+/[A-Za-z0-9_-]+$'
KEEPALIVE='keepalives_idle=30 keepalives_interval=10 keepalives_count=3'

# All of them are set here: the panel puts variables with any name into the environment.
ROOT='' CUR='' NEW='' COPY='' WANTS_COPY='' WHY='' TRY='' CODE=0 STOPPED='' ARGUMENTS='' OTHER_DATABASE=''

# --- Small helpers ----------------------------------------------------------------------------------------------------------------

say() { printf '[start] %s\n' "$*"; }

# value FILE KEY PATTERN: the value of a line KEY=..., but only if it looks as it must.
value() {
    local text
    text=$(tr -d '\0\r' <"$1" | sed -n "s/^$2=//p" | tail -n 1)
    [[ $text =~ ^($3)$ ]] && printf '%s' "$text"
} 2>/dev/null

# word FILE: a file with one word or line in it. Nothing if it is missing.
word() { tr -d '\0\r\n' <"$1"; } 2>/dev/null

# setting KEY PATTERN DEFAULT: the game writes update/settings from its own settings.
setting() { value "$U/settings" "$1" "$2" || printf '%s' "$3"; }

# put FILE TEXT: afterwards the file is either old or new, never half.
put() {
    printf '%s\n' "$2" >"$1.tmp" && sync "$1.tmp" && mv -f "$1.tmp" "$1" && sync "$(dirname "$1")"
} 2>/dev/null

# undisturbed COMMAND...: Stop waits until it is done. A subshell, so variables that it sets are lost.
undisturbed() ( trap '' INT TERM; "$@" )

complete() { [[ -f $V/$1/Robust.Server && -f $V/$1/.verified ]]; }

# The version in use. The file may have been edited by hand, also with an editor that puts three invisible bytes in front.
read_current() {
    CUR=$(word "$V/current.txt" | tr -d '\357\273\277[:space:]')
    [[ $CUR =~ ^$VERSION$ ]] && complete "$CUR" && return 0
    CUR=''
    return 1
}

# switch_to VERSION: writes current.txt. Even if that reports an error, what the file says afterwards counts.
switch_to() {
    put "$V/current.txt" "$1"
    [[ $(word "$V/current.txt") == "$1" ]] && CUR=$1
}

# The lines of one section of the config, without comments and empty lines.
config_lines() {
    tr -d '\r' <"$CONFIG" | awk -v section="[$1]" '
        { gsub(/^[ \t]+|[ \t]+$/, "") }
        /^\[/ { sub(/[ \t]*#.*$/, ""); inside = ($0 == section); next }
        inside && !/^(#|$)/'
}

database_sum() { config_lines database | sha256sum | cut -c 1-64; }

# --- Messages ---------------------------------------------------------------------------------------------------------------------

# tell TEXT [ROLE TO PING]: 0 = sent, 1 = try again later, 2 = there is no webhook (any more).
# The address goes in through stdin, so that it is not in the list of processes.
tell() {
    local url code text=${1//[\"\\]/} mentions='"parse":[]'
    url=$(word "$U/webhook" | tr -d '[:space:]')
    [[ $url =~ $WEBHOOK ]] || return 2
    if [[ $2 ]]; then text="<@&$2> $text" mentions+=",\"roles\":[\"$2\"]"; fi
    code=$(printf 'url = "%s"\n' "$url" | curl -q -s --proto '=https' --max-time 15 --config - -o /dev/null -w '%{http_code}' \
        -H 'Content-Type: application/json' -d "{\"content\":\"$text\",\"allowed_mentions\":{$mentions}}" 2>/dev/null)
    case $code in
        2??) return 0 ;;
        401 | 404) say "The webhook for messages on Discord does not exist any more. Make a new one."; return 2 ;;
        *) return 1 ;;
    esac
}

# For news: two tries, then the server matters more.
notify() { tell "$1" || [[ $? == 2 || $STOPPED ]] || tell "$1"; }

# tell_once TEXT [ROLE]: for a state that is found again at each start. The same text at most once an hour.
tell_once() {
    local sum last now
    sum=$(printf '%s' "$1" | sha256sum | cut -c 1-64)
    now=$(date +%s)
    last=$(value "$U/told" "$sum" '[0-9]{10}') && ((now >= last && now - last < 3600)) && return 0
    tell "$@" || return
    put "$U/told" "$sum=$now"
    return 0
}

# Pelican starts the script once more by itself after it has ended. That second start is recognised by this mark and ends at once,
# so the panel sees two ends within a minute and leaves the server off.
mark_off() { put "$U/off" "OFF=$(date +%s)"; }

just_went_off() {
    local off now
    off=$(value "$U/off" OFF '[0-9]{10}') || return 1
    rm -f "$U/off"
    now=$(date +%s)
    ((now >= off && now - off < 30))
}

# stay_off TEXT: the script ends only when staff know it, or when Stop is pressed.
stay_off() {
    local tries=0 role
    [[ $STOPPED ]] && return
    role=$(setting PING '[0-9]{15,22}' '')
    say "The server stays off."
    until tell_once "$1" "$role"; do
        [[ $? == 2 ]] && { say "No message was sent to Discord."; break; }
        [[ $STOPPED ]] && return
        ((++tries == 1)) && say "Discord does not answer. I keep trying until the message is out. Stop ends this."
        sleep "$((tries <= 10 ? 60 : 300))"
        [[ $STOPPED ]] && return
    done
    [[ $STOPPED ]] || mark_off
}

# --- Download ---------------------------------------------------------------------------------------------------------------------

# Ends a download. Everything that belongs to it has the lock file open: the script, curl and unzip.
end_download() {
    local signal pid
    for signal in TERM TERM TERM KILL KILL KILL KILL KILL; do
        flock -n "$U/fetch.lock" true 2>/dev/null && return 0
        find /proc/[0-9]*/fd -lname "$ROOT/$U/fetch.lock" 2>/dev/null | cut -d / -f 3 | sort -u |
            while read -r pid; do kill -s "$signal" "$pid"; done 2>/dev/null
        sleep 1
    done
    say "A download could not be ended."
    return 1
}

cancel() {
    local version=$1
    [[ $version =~ ^$VERSION$ ]] || return 1
    end_download || return 1
    rm -f "${U:?}/$version.zip.part"
    rm -rf "${V:?}/$version.new"
    [[ $version == "$CUR" || $version == "$(value "$T/info" PREVIOUS "$VERSION")" ]] || rm -rf "${V:?}/$version"
}

# --- Database ---------------------------------------------------------------------------------------------------------------------

# db_run CONNECTION VERSION SECONDS PROGRAM ARGUMENTS...: runs a PostgreSQL program that came with VERSION. 0 seconds = no limit.
# In a subshell: the password never reaches the game. Errors can contain rows with players' data, so they never go to the console.
db_run() (
    umask 077
    exec 2>>"$U/db-error.log"
    db=$1 limit=$3 program=$4
    stop() { echo "$1" >&2; exit 1; }
    unset "${!PG@}"                                                         # whatever the panel has set must not win over the game's values
    PGHOST=$(value "$db" HOST '[A-Za-z0-9._:/%-]+') || stop "wrong HOST"
    PGPORT=$(value "$db" PORT '[0-9]{1,5}') || stop "wrong PORT"
    PGUSER=$(value "$db" USER '.+') || stop "wrong USER"
    PGDATABASE=$(value "$db" NAME '.+') || stop "wrong NAME"
    PGDATABASE=${OTHER_DATABASE:-$PGDATABASE}
    PGPASSWORD=$(value "$db" PASSWORD '.*')
    major=$(value "$db" MAJOR '[0-9]{1,3}') || stop "wrong MAJOR"
    PGSSLMODE=prefer
    if grep -q '^SSLMODE=' "$db"; then PGSSLMODE=$(value "$db" SSLMODE 'prefer|require|verify-full') || stop "wrong SSLMODE"; fi
    PGSSLROOTCERT=$(value "$db" SSLROOTCERT '.+') && export PGSSLROOTCERT
    tools=$ROOT/$V/$2/Tools/postgres/$major
    [[ -x $tools/$program ]] || stop "no $program for PostgreSQL $major"
    export PGHOST PGPORT PGUSER PGPASSWORD PGDATABASE PGSSLMODE PGCONNECT_TIMEOUT=15 LD_LIBRARY_PATH="$tools"
    shift 4
    # --foreground: otherwise Stop does not reach the program.
    exec timeout --foreground -k 10 "$limit" "$tools/$program" --no-password --dbname="$KEEPALIVE" "$@"
)

dump() { db_run "$U/db" "$CUR" "$1" pg_dump --no-owner --no-privileges --lock-wait-timeout=60s </dev/null | gzip -1; }

query() { db_run "$1" "$2" 120 psql -X -q -A -t -v ON_ERROR_STOP=1 -v VERBOSITY=terse -v SHOW_CONTEXT=never -c "$3" </dev/null; }

try_copy() {
    local bytes
    SECONDS=0
    bytes=$(dump 7200 | wc -c) || return 1
    printf 'COPY %s %s\n' "$bytes" "$((SECONDS + 1))"
}

# Reads a copy to its end. Prints its number of tables and of database steps; fails if it is damaged or not complete.
inspect_copy() {
    gunzip -c "$1" 2>/dev/null | awk '
        data { if ($0 == "\\.") data = 0; else rows += steps; next }
        /^COPY .* FROM stdin;$/ { data = 1; steps = ($0 ~ /__EFMigrationsHistory/); next }
        /^CREATE TABLE / { tables++ }
        /^-- PostgreSQL database dump complete$/ { complete = 1 }
        END { if (!complete || !tables || !rows) exit 1; print tables, rows }'
}

# copy_database SECONDS: makes a copy under a name that is not in use, so no older copy can be lost. Sets COPY.
copy_database() {
    local later=0
    rm -f "$U/db-error.log"
    until COPY=$COPIES/$(date -d "$later seconds" +%Y%m%d-%H%M%S)_before_$NEW.sql.gz && [[ ! -e $COPY ]]; do ((++later)); done
    mkdir -p "$COPIES" && chmod 700 "$COPIES" && [[ ! $STOPPED ]] && (umask 077; dump "$1" >"$COPY.part") && inspect_copy "$COPY.part" >/dev/null &&
        sync "$COPY.part" && mv -f "$COPY.part" "$COPY" && sync "$COPIES"
} 2>/dev/null

# Never during a trial: the three newest copies stay, and always the one that belongs to the last update.
tidy_copies() {
    local days keep limit='' name number=0
    days=$(setting COPY_DAYS '[0-9]{1,4}' 90) keep=$(value "$T/info" COPY "$COPY_FILE")
    if ((10#$days > 0)); then
        limit=$(date -d "-$((10#$days)) days" +%Y%m%d)
        find "$COPIES" -maxdepth 1 -name '*_going-back.txt' -mtime "+$((10#$days))" -delete 2>/dev/null
    fi
    find "$U/db-error.log" -mtime +7 -delete 2>/dev/null
    while read -r name; do
        [[ $COPIES/$name =~ ^$COPY_FILE$ ]] || continue
        ((++number == 1)) && continue
        [[ $COPIES/$name == "$keep" ]] && continue
        if ((number > 3)) || [[ $limit && ${name:0:8} < $limit ]]; then rm -f "${COPIES:?}/$name"; fi
    done < <(find "$COPIES" -maxdepth 1 -type f -printf '%f\n' 2>/dev/null | LC_ALL=C sort -r)
}

# --- Installing -------------------------------------------------------------------------------------------------------------------

# room_for MB: counted like the panel counts it.
room_for() {
    local free limit used
    free=$(df --output=avail -m . | tail -n 1)
    ((free >= $1)) || return 1
    limit=$((10#$(value "$U/ready" LIMIT_MB "$NUMBER")))
    ((limit == 0)) && return 0
    used=$(du -sm --apparent-size . 2>/dev/null | cut -f 1)
    ((used + $1 <= limit))
}

# Sets WANTS_COPY. If the order can't be carried out, WHY gets the reason.
check_order() {
    local order=$U/ready made now sum megabytes
    WHY=order
    [[ $NEW ]] && made=$(value "$order" MADE '[0-9]{10}') && WANTS_COPY=$(value "$order" COPY 'yes|no') &&
        sum=$(value "$order" SHA256 "$SHA") && value "$order" DATABASE "$SHA" >/dev/null &&
        value "$order" LIMIT_MB "$NUMBER" >/dev/null || return 1
    WHY=older
    ((10#${NEW#*-} > 10#${CUR#*-})) || return 1

    WHY=files
    complete "$NEW" && [[ $(word "$V/$NEW/.verified") == "$sum" ]] || return 1
    WHY=old now=$(date +%s)
    ((now - made <= 7 * 86400 && made - now <= 86400)) || return 1
    WHY=config
    sum=$(database_sum)
    [[ $(value "$order" CONFIG "$SHA") == "$sum" ]] || return 1

    [[ $WANTS_COPY == no ]] && return 0
    WHY=order
    megabytes=$(value "$order" COPY_MB "$NUMBER") && value "$order" COPY_SECONDS "$NUMBER" >/dev/null || return 1
    WHY=space
    room_for "$((10#$megabytes * 12 / 10 + 50))"
}

drop_order() {
    put "$U/result" "RESULT=not-installed
VERSION=$NEW
WHY=$1"
    [[ $COPY ]] && rm -f "$COPY" "$COPY.part"
    rm -rf "${T:?}.new"
    rm -f "$U/ready"
    rm -f "$U/leaving" "$U/db"
}

not_installed() {
    local text
    [[ $STOPPED ]] && return                                                # the order stays for the next start
    case $1 in
        order) text="the order could not be read" ;;
        older) text="a newer version is already in use" ;;
        files) text="its files are missing or not the approved ones" ;;
        old) text="the approval is older than 7 days" ;;
        config) text="the database settings were changed after the approval" ;;
        space) text="there is not enough disk space for the copy of the database" ;;
        copy) text="the copy of the database failed" ;;
        *) text="the disk is full or cannot be written" ;;
    esac
    undisturbed drop_order "$1"
    say "The update was NOT installed: $text. The old version starts again."
    [[ $1 == copy ]] && say "Details are in $U/db-error.log."
    notify "The update${NEW:+ to **$NEW**} was not installed: $text. The server goes on with $CUR."
}

on_trial() { [[ -e $T/not-proven && $(value "$T/info" VERSION "$VERSION") == "$CUR" ]]; }

# The marks of the new version, made aside. finish_install puts them in place after the switch.
prepare_trial() {
    local previous=$CUR copy=${COPY:-none} sum=none db=$U/db changed=no old
    if [[ $COPY ]]; then changed=yes sum=$(sha256sum <"$COPY" | cut -c 1-64) || return 1; fi
    # Installed over a version that is still on trial: the way back leads to the last proven one, with its copy.
    if on_trial; then
        previous=$(value "$T/info" PREVIOUS "$VERSION") || previous=$CUR
        old=$(value "$T/info" COPY "$COPY_FILE") && copy=$old sum=$(value "$T/info" COPY_SHA256 "$SHA") db=$T/db
    fi
    rm -rf "${T:?}.new"
    mkdir -m 700 "$T.new" && : >"$T.new/try1" && : >"$T.new/try2" && : >"$T.new/not-started" && : >"$T.new/not-proven" || return 1
    if [[ $copy != none ]]; then cp -p "$db" "$T.new/db" && chmod 600 "$T.new/db" && sync "$T.new/db" || return 1; fi
    put "$T.new/info" "VERSION=$NEW
PREVIOUS=$previous
COPY=$copy
COPY_SHA256=$sum
DATABASE=$(value "$U/ready" DATABASE "$SHA")
CHANGED=$changed"
} 2>/dev/null

# The owner's own presets, which the release does not know. A preset that the release has too is taken from the release.
carry_presets() {
    local file from=$V/$CUR/Resources/ConfigPresets target
    while IFS= read -r -d '' file; do
        target=$V/$NEW/Resources/ConfigPresets/$file
        [[ -e $target ]] && continue
        mkdir -p "${target%/*}" && cp "$from/$file" "$target.tmp" && sync "$target.tmp" && mv -f "$target.tmp" "$target" || return 1
    done < <(find "$from" -type f -name '*.toml' -printf '%P\0')
} 2>/dev/null

install_update() {
    local seconds
    NEW='' COPY='' WANTS_COPY=''
    [[ -f $U/ready ]] || { rm -f "$U/leaving" "$U/db"; return; }
    NEW=$(value "$U/ready" VERSION "$VERSION")
    [[ $NEW && $NEW == "$CUR" ]] && { undisturbed finish_install; return; } # it was cut off after the switch

    # However the game ended: an order goes in at the next start. Cancel or "on hold" takes the file away.
    check_order || { not_installed "$WHY"; return; }

    if [[ $WANTS_COPY == yes ]]; then
        seconds=$((10#$(value "$U/ready" COPY_SECONDS "$NUMBER") * 3))
        say "Saving a copy of the database first. This can take a while."
        copy_database "$((seconds < 600 ? 600 : seconds))" || { not_installed copy; return; }
        say "Copy saved: $COPY"
    fi
    [[ $STOPPED ]] && return
    carry_presets && prepare_trial || { not_installed disk; return; }
    [[ $STOPPED ]] && return

    # Another name in current.txt: this is the update. Before it nothing that is in use has changed.
    undisturbed switch_and_finish || { not_installed disk; return; }
    CUR=$NEW
    say "Installed $CUR."
}

switch_and_finish() {
    switch_to "$NEW" || return 1
    finish_install
    return 0
}

# After the switch. Can be repeated; the order goes last.
finish_install() {
    local from
    if [[ $(value "$T.new/info" VERSION "$VERSION") == "$CUR" ]]; then
        rm -rf "${T:?}" && mv -T "$T.new" "$T" || return
    fi
    from=$(value data/updates/last DATABASE_FROM "$VERSION")
    [[ $(value "$T/info" CHANGED yes) ]] && from=$CUR
    write_last "$(value "$T/info" PREVIOUS "$VERSION")" "$(value "$T/info" COPY "$COPY_FILE")" "$from" no
    rm -f "$U/result" "$U/db" "$U/leaving"
    rm -f "$U/ready"
}

# write_last PREVIOUS COPY DATABASE_FROM PROVEN: only information, for the install script and for people.
# DATABASE_FROM is the version that changed the database last. Nothing older may run on it.
write_last() {
    mkdir -p data/updates && put data/updates/last "VERSION=$CUR
PREVIOUS=${1:-none}
COPY=${2:-none}
DATABASE_FROM=${3:-none}
PROVEN=$4"
}

# block VERSION WHY: the game asks twice before it installs such a version again.
block() {
    grep -q "^$1 " data/updates/blocked && return
    mkdir -p data/updates && printf '%s %s %s\n' "$1" "$2" "$(date +%Y%m%d-%H%M%S)" >>data/updates/blocked
} 2>/dev/null

# --- Going back, when the owner asks for it ---------------------------------------------------------------------------------------

asked_for() { compgen -G "$U/$1*" >/dev/null; }

go_back() {
    local info=$T/info from to copy new=''
    from=$(value "$info" VERSION "$VERSION") && to=$(value "$info" PREVIOUS "$VERSION") && copy=$(value "$info" COPY "none|$COPY_FILE") ||
        { say "There is no update that could be taken back."; return 1; }
    if [[ $CUR != "$to" ]]; then
        [[ $CUR == "$from" ]] || { say "The last update was $from, but $CUR is in use."; return 1; }
        complete "$to" || { say "The version from before, $to, is not here any more."; return 1; }
    fi
    if [[ -e $T/taken-back && $copy != none ]]; then
        [[ $CUR == "$to" ]] || { say "The database from before $from is in use already and has changed since. This works only once."; return 1; }
        rm -rf "${U:?}"/go-back*
        say "$from was already taken back."
        return 0
    fi

    # Also if the old version is in use: somebody may have written its name into current.txt, or this was cut off.
    if [[ $copy != none ]]; then
        new=$(new_database "$copy") || { say "The database has an unusual name. Load the copy by hand, as the guide says."; return 1; }
        restore_database "$copy" "$to" "$new" || return 1
    fi
    [[ $STOPPED ]] && return 1
    undisturbed switch_back || return 1
    CUR=$to
    say "Went back to $to."
    [[ $copy != none ]] || return 0
    say "Staff rights, bans and account links are as they were before the update. Look at $(changes_file "$copy")."
    say "Staff actions on Discord stay stopped until somebody types: clerkstart"
    settings_elsewhere || return 0
    say "One thing is left for you: the name of the database is not set in $CONFIG, but in the panel."
    say "Change it there to $new, then press Start."
    return 1
}

# Uses the variables of go_back. First the version, then the database: cut off in between, the old version refuses the newer database.
# The other way round the new version would change the old copy. Everything here can be repeated; the request goes last.
switch_back() {
    local since before=$CUR
    switch_to "$to" || { say "The disk is full or cannot be written."; return 1; }
    if [[ $copy != none ]] && ! settings_elsewhere && ! use_database "$(value "$T/db" NAME '.+')" "$new"; then
        switch_to "$before"
        return 1
    fi
    since=$(value data/updates/last DATABASE_FROM "$VERSION")
    [[ $copy != none ]] && since=$to
    write_last '' '' "$since" yes
    block "$from" taken-back
    put "$U/result" "RESULT=taken-back
VERSION=$from"
    rm -f "$U/ready"
    rm -f "$U/leaving" "$U/db"
    rm -rf "${T:?}.new"
    [[ $copy != none ]] && put data/clerk-stopped "$from was taken back"
    put "$T/taken-back" yes && rm -f "$T/db"                                # it has the password in it
    rm -rf "${U:?}"/go-back*
}

# Has players' data in it, so it lies beside the copies and goes when they go.
changes_file() { printf '%s_going-back.txt' "${1%%_*}"; }

new_database() {
    local name stamp=${1#"$COPIES/"}
    name=$(value "$T/db" NAME '[A-Za-z0-9_-]+') && printf '%s_%s' "${name:0:40}" "$(tr - _ <<<"${stamp:0:15}")"
}

# The game also takes settings from the environment and from its arguments, and they win over the file.
settings_elsewhere() { env | grep -i '^ROBUST_CVAR.*pg_database' >/dev/null || [[ $ARGUMENTS == *pg_database* ]]; }

# restore_database COPY VERSION NEW-DATABASE: loads the copy into a new database. The one in use is not touched.
restore_database() {
    local copy=$1 to=$2 new=$3 db=$T/db expected found
    rm -f "$U/db-error.log"
    [[ -f $copy ]] || { say "The copy $copy is missing."; return 1; }
    say "Checking $copy."
    found=$(sha256sum <"$copy" | cut -c 1-64)
    [[ $(value "$T/info" COPY_SHA256 "$SHA") == "$found" ]] && expected=$(inspect_copy "$copy") ||
        { say "The copy is damaged."; return 1; }
    found=$(query "$db" "$to" "select count(*) from pg_database where datname = '$new'") ||
        { say "The database cannot be reached. Details are in $U/db-error.log."; return 1; }
    if [[ $found == 0 ]] && ! query "$db" "$to" "CREATE DATABASE \"$new\" TEMPLATE template0"; then
        say "The game may not make a database. Run this line where PostgreSQL runs, then press Start again:"
        say "    CREATE DATABASE \"$new\" OWNER \"$(value "$db" USER '.+')\" TEMPLATE template0;"
        return 1
    fi
    found=$(count_database "$db" "$to" "$new")
    [[ $STOPPED ]] && return 1
    if [[ $found == "0 0" ]]; then
        say "Loading it into the new database $new. This can take a while."
        # All or nothing: COMMIT is only sent when the whole file could be read.
        { echo 'BEGIN;'; gunzip -c "$copy" 2>/dev/null && echo 'COMMIT;'; } |
            OTHER_DATABASE=$new db_run "$db" "$to" 0 psql -X -q -v ON_ERROR_STOP=1 -v VERBOSITY=terse -v SHOW_CONTEXT=never -f - >/dev/null
        [[ $STOPPED ]] && return 1
        found=$(count_database "$db" "$to" "$new")
    fi
    [[ $found == "$expected" ]] || { say "The new database $new is not complete. Details are in $U/db-error.log."; return 1; }
    list_changes "$db" "$to" "$new" "$(changes_file "$copy")"
}

# count_database CONNECTION VERSION DATABASE: number of tables and of database steps.
count_database() {
    local tables steps=0
    tables=$(OTHER_DATABASE=$3 query "$1" "$2" "select count(*) from pg_tables where schemaname not in ('pg_catalog', 'information_schema')") || return 1
    [[ $tables == 0 ]] || steps=$(OTHER_DATABASE=$3 query "$1" "$2" 'select count(*) from "__EFMigrationsHistory"') || return 1
    echo "$tables $steps"
}

# list_changes CONNECTION VERSION NEW-DATABASE FILE: what going back changes for staff, bans and links. Never stops going back.
list_changes() {
    local db=$1 to=$2 new=$3 table columns ask before now
    (
        umask 077
        exec >"$4.tmp" 2>/dev/null
        echo 'Going back to the database from before the update. Rows with "back" are valid again, rows with "lost" are gone.'
        for table in admin admin_flag ban ban_player ban_role unban rmc_linked_accounts; do
            ask="select quote_ident(column_name) from information_schema.columns where table_schema = 'public' and table_name = '$table'"
            columns=$(LC_ALL=C comm -12 <(query "$db" "$to" "$ask" | LC_ALL=C sort) <(OTHER_DATABASE=$new query "$db" "$to" "$ask" | LC_ALL=C sort) |
                paste -s -d ,)
            printf '\n%s (%s)\n' "$table" "${columns:-this table cannot be compared}"
            [[ $columns ]] || continue
            ask="copy (select $columns from public.$table) to stdout"
            before=$(OTHER_DATABASE=$new query "$db" "$to" "$ask" | LC_ALL=C sort) now=$(query "$db" "$to" "$ask" | LC_ALL=C sort)
            LC_ALL=C comm -23 <(printf '%s\n' "$before") <(printf '%s\n' "$now") | sed -n 's/^./back  &/p'
            LC_ALL=C comm -13 <(printf '%s\n' "$before") <(printf '%s\n' "$now") | sed -n 's/^./lost  &/p'
        done
    ) && mv -f "$4.tmp" "$4"
    return 0
}

# use_database OLD NEW: puts the new name into the line pg_database of the config.
use_database() {
    local line='^[[:space:]]*pg_database[[:space:]]*=[[:space:]]*'
    grep -Eq "${line}[\"']$2[\"']" "$CONFIG" && return 0
    if [[ $(grep -Ec "$line" "$CONFIG") != 1 ]] || ! grep -Eq "${line}[\"']$1[\"']" "$CONFIG"; then
        say "Put this into $CONFIG under [database], then press Start again:"
        say "    pg_database = \"$2\""
        return 1
    fi
    { cp -p "$CONFIG" "$CONFIG.before-going-back" && cp -p "$CONFIG" "$CONFIG.tmp" &&
        sed -E "s/($line)[\"']$1[\"']/\\1\"$2\"/" "$CONFIG" >"$CONFIG.tmp" && sync "$CONFIG.tmp" && mv -f "$CONFIG.tmp" "$CONFIG"; } 2>/dev/null ||
        { say "The disk is full or cannot be written."; return 1; }
}

# --- Running ----------------------------------------------------------------------------------------------------------------------

# Tries are counted by deleting, before the start. That also works on a full disk and when everything is killed.
take_try() {
    if [[ -e $T/try1 ]]; then TRY=$T/try1; elif [[ -e $T/try2 ]]; then TRY=$T/try2; else return 1; fi
    : >"$T/not-started"                                                     # first, or a kill right here would look like a good start
    rm -f "$T/ended" "$T/where" "$T/migrating"
    unlink "$TRY"
}

give_back() { [[ $TRY ]] && : >"$TRY"; }

# Stop never counts as a failure.
note_stop() { if [[ $TRY ]]; then : >"$TRY"; echo stop >"$T/ended"; fi; }

# The version had started, but nobody noted how it ended: a power cut or Kill. That says nothing about the version, unless it goes on like that.
return_lost_try() {
    on_trial && [[ ! -e $T/not-started && ! -e $T/ended ]] || return 0
    if [[ ! -e $T/try2 ]]; then : >"$T/try2"; elif [[ ! -e $T/try1 ]]; then : >"$T/try1"; fi
    echo x >>"$T/cut-off"
    [[ $(wc -l <"$T/cut-off") == 5 ]] || return 0
    say "$CUR was cut off 5 times in a row while it was running."
    notify "**$CUR** was cut off 5 times in a row while it was running, together with everything around it. Perhaps the server has too little memory."
}

end_game() {
    local pid
    pid=$(word "$U/game.pid")
    [[ $pid =~ ^[0-9]+$ ]] || return
    kill -s INT "$pid"
    sleep 10
    kill -s KILL "$pid"
}

# Runs beside the game and ends one that hangs. It counts its own sleeps, because the clock can jump.
watch_game() {
    local step=5 starting=0 leaving=0 told='' limit
    # Pelican kills everything 10 seconds after Stop. If the game is not done by then, nobody else could note that it was Stop.
    trap note_stop INT
    while sleep "$step" && kill -0 "$$"; do
        if [[ -e $U/leaving ]]; then
            ((leaving += step))
            ((leaving >= 180)) && { end_game; return; }
        elif [[ $TRY && -e $T/not-started ]]; then
            ((starting += step))
            limit=1800
            [[ -e $T/migrating ]] && limit=7200
            if ((starting >= limit)); then
                tell "**$CUR** is still not up after $((limit / 60)) minutes. The server ends this try."
                end_game
                return
            fi
            # The game itself waits 10 minutes for its database and says so. This comes later, or there would be two messages.
            if ((starting >= 660)) && [[ ! $told ]]; then
                told=1
                tell "**$CUR** has been starting for more than 10 minutes. The server waits up to 30, or 2 hours while it changes the database."
            fi
        fi
    done
} </dev/null >/dev/null 2>&1

run_game() {
    local logs=(--cvar "log.path=$ROOT/logs") watcher
    config_lines log | grep -E '^path[[:space:]]*=' >/dev/null && logs=()
    rm -f "$U/leaving" "$U/refused" "$T/refused" "$U/game.pid"
    watch_game &
    watcher=$!
    # In the foreground, so that the console and Stop reach the game. No &, no pipe. The detour of stderr only hides what bash itself says
    # about a program that was killed.
    {
        (
            [[ $STOPPED ]] && exit
            exec 2>&3 3>&-
            echo "$BASHPID" >"$U/game.pid"
            export GRAVESHIFT_HOME=$ROOT GRAVESHIFT_START_SCRIPT=$SCRIPT_VERSION
            exec "$V/$CUR/Robust.Server" --config-file "$ROOT/$CONFIG" --data-dir "$ROOT/data" "${logs[@]}" "$@"
        )
        CODE=$?
    } 3>&2 2>/dev/null
    { kill "$watcher"; wait "$watcher"; } 2>/dev/null
    if [[ $STOPPED ]]; then
        note_stop
    elif [[ $TRY ]]; then
        echo "$CODE" >"$T/ended"
    fi
    rm -f "$T/cut-off"
}

# The game itself refused, before it touched the database (or, with cannot-change, between two steps). No try is used. 0 = start it again.
refused() {
    local text reason check='' more='' touched="The database was not touched." trial="The update is not the reason, and its trial goes on after that."
    local place="under [database] in $CONFIG, or in the panel if they are set there"
    reason=$(word "$T/refused")
    [[ $reason ]] || reason=$(word "$U/refused")
    case $reason in
        unreachable)
            say "The database cannot be reached. I start $CUR again and keep waiting. Stop ends this."
            tell_once "The database cannot be reached, so the server cannot start. It keeps trying."
            sleep 10
            return 0 ;;
        newer-database) text="the database was already changed by a newer version" ;;
        no-copy) text="it would change the database, but no copy was made" ;;
        # From here on the answer stays the same until a person changes something, so there is no use in trying again.
        other-database)                                                     # only on trial
            text="this is not the database from before the update"
            check="Check engine, pg_host, pg_port and pg_database $place: they must be as before the update."
            more="If $CONFIG was lost or replaced, put back the one from before the update." ;;
        wrong-config)
            text="there is a mistake in its settings file $CONFIG"
            check="The console names the mistake and its line. Correct it."
            more="A setting may be there only once, under one section, and texts need quotes." ;;
        wrong-login)
            text="the database does not accept the user or the password from the settings"
            check="Check pg_username and pg_password $place."
            more="If they are right, PostgreSQL may not let this server in from its address (file pg_hba.conf)." ;;
        no-database)
            text="there is no database with the name from the settings"
            check="Check pg_database, pg_host and pg_port $place."
            more="If they are right, the database is missing in PostgreSQL. This server does not make a new one by itself."
            # Otherwise the reason would be other-database.
            if on_trial; then
                check="The settings are still those from before the update, so the database was renamed or deleted in PostgreSQL. Bring it back there under the same name."
                more="With another name in the settings the trial cannot go on."
            fi ;;
        no-rights)
            text="the user from the settings has no right to use the database"
            check="Check pg_username and pg_database $place."
            more="If they are right, the user needs the right to connect and to read and change the tables, in PostgreSQL." ;;
        cannot-change)
            text="the user from the settings has no right to change the tables of the database"
            check="Check pg_username $place."
            more="If it is right, give this user the tables and the right to make new ones, in PostgreSQL."
            touched="Steps that were finished before that stay in the database."
            trial="The trial goes on after that." ;;
        *) text="it refused to use the database" ;;
    esac
    say "$CUR did not start: $text. $touched"
    if [[ $check ]]; then
        check+=" Then press Start."
        say "$check"
        say "$more"
        on_trial && check+=" $trial"
        check+=" The console of the panel says more. "
    fi
    stay_off "**The server is off.** $CUR did not start: $text. $touched ${check}Please do **not** press Reinstall."
    return 1
}

failed_twice() {
    local where="while it was running"
    [[ $STOPPED ]] && return
    case $(word "$T/where") in lobby) where="in the lobby" ;; round) where="in the round" ;; esac
    [[ -e $T/not-started ]] && where="at the start"
    [[ $STOPPED ]] && return
    undisturbed block "$CUR" failed
    say "$CUR ended early twice, the last time $where (code $(word "$T/ended" | tr -cd '0-9'))."
    say "To go back to $(value "$T/info" PREVIOUS "$VERSION"): make an empty file with the name go-back in the folder $U, then press Start."
    value "$T/info" COPY "$COPY_FILE" >/dev/null &&
        say "That also brings back the database from before the update. Everything since then is lost."
    say "To give $CUR two more tries: make an empty file with the name try-again there, then press Start."
    stay_off "**The server is off.** The update to **$CUR** ended early twice, the last time $where. The console of the panel says what to do. Please do **not** press Reinstall."
}

# Only for a version that is not on trial (any more).
after_trial() {
    local last=data/updates/last new=$V/$CUR/start.sh number
    tidy_copies
    if [[ $(value "$T/info" VERSION "$VERSION") == "$CUR" ]]; then
        value "$last" PROVEN no >/dev/null &&
            write_last "$(value "$last" PREVIOUS "$VERSION")" "$(value "$last" COPY "$COPY_FILE")" "$(value "$last" DATABASE_FROM "$VERSION")" yes
    fi
    # A newer script comes with each version. It is used from the next start on.
    number=$(value "$new" SCRIPT_VERSION '[0-9]{1,6}') || return
    ((10#$number > SCRIPT_VERSION)) && ! cmp -s "$new" start.sh || return
    if ! { bash -n "$new" && GRAVESHIFT_HOME=$ROOT bash "$new" self-test; } >/dev/null 2>&1; then
        say "The new start script does not work here. I keep the old one."
        return
    fi
    cp start.sh start.sh.tmp && mv -f start.sh.tmp start.sh.before && cp "$new" start.sh.tmp && sync start.sh.tmp && mv -f start.sh.tmp start.sh &&
        say "The start script was renewed. The one from before is start.sh.before."
}

# The install script from before the automatic updates puts the game directly into the server folder. The new one leaves only a small script
# with the name Robust.Server there, which starts this one. The .dll alone does not tell the two apart: if a Reinstall was cut off while it
# deleted the old files, it may still be there. Starting the small script from here would go on without end.
as_before_the_updates() {
    local begin=''
    [[ ! -e $V/current.txt && -x Robust.Server && -f Robust.Server.dll ]] || return
    IFS= read -r -d '' -n 300 begin <Robust.Server
    [[ $begin != *start.sh* ]]
}

self_test() {
    local program
    for program in awk cat chmod cmp comm cp curl cut date df dirname du env find flock grep gunzip gzip mkdir mv paste rm sed sha256sum \
        sleep sort sync tail timeout tr unlink wc; do
        command -v "$program" >/dev/null || { say "The program $program is missing."; return 1; }
    done
    [[ -r $CONFIG && -s $CONFIG && $(database_sum) =~ ^$SHA$ ]] || { say "$CONFIG cannot be read."; return 1; }
    read_current || { say "$V/current.txt does not name an installed version."; return 1; }
    say "Script $SCRIPT_VERSION works here."
}

main() {
    set -o pipefail
    ROOT=$(cd "${GRAVESHIFT_HOME:-$(dirname "${BASH_SOURCE[0]}")}" && pwd -P) && cd "$ROOT" || return 1
    case $1 in
        self-test) self_test; return ;;
        database-sum) database_sum; return ;;
        try-copy) read_current && try_copy; return ;;
        cancel) read_current; cancel "$2"; return ;;
    esac

    trap 'STOPPED=1' INT TERM
    ARGUMENTS=$*
    if as_before_the_updates; then
        say "This server was installed with the old install script, so it runs without automatic updates, as before."
        say "To get them: put the new install script into the egg, enter the release, then press Reinstall."
        trap - INT TERM
        exec ./Robust.Server "$@"
    fi
    mkdir -p "$U" data logs
    chmod 700 "$U"
    if just_went_off; then
        say "The panel started the server again by itself. It stays off; the lines above say why. Press Start to try again."
        return 0
    fi
    read_current && return_lost_try

    while [[ ! $STOPPED ]]; do
        TRY=''
        end_download
        rm -f "${COPIES:?}"/*.part
        if [[ ! -r $CONFIG || ! -s $CONFIG ]]; then
            say "$CONFIG is missing, empty or cannot be read. Put it back, then press Start."
            stay_off "**The server is off.** Its config file is missing or empty. The console of the panel says what to do."
            return 0
        fi
        if ! read_current; then
            [[ $STOPPED ]] && return 0
            say "$V/current.txt does not name an installed version. Installed are: $(find "$V" -maxdepth 1 -name 'graveshift-*' ! -name '*.new' -printf '%f ' 2>/dev/null)"
            say "Write one of these names into the file, then press Start."
            stay_off "**The server is off.** The file $V/current.txt does not name an installed version. The console of the panel says what to do."
            return 0
        fi

        if asked_for go-back; then
            # An installation that was cut off after the switch is finished first, or it could not be taken back.
            [[ $(value "$T.new/info" VERSION "$VERSION") == "$CUR" ]] && undisturbed finish_install
            [[ $STOPPED ]] && return 0
            if ! go_back; then
                [[ $STOPPED ]] && return 0
                if ! asked_for go-back; then :
                elif [[ $CUR == "$(value "$T/info" PREVIOUS "$VERSION")" ]]; then
                    say "Going back is not finished yet. Leave $U/go-back there. When the problem is solved, press Start."
                else
                    say "Going back is not possible yet. The server was not changed. To start it as before: delete $U/go-back, then press Start."
                fi
                mark_off
                return 0
            fi
        else
            install_update
        fi
        [[ $STOPPED ]] && return 0

        if on_trial; then
            if asked_for try-again; then
                : >"$T/try1"
                : >"$T/try2"
                rm -f "$U/told"                                             # or a second failure of the same kind would be kept quiet
                rm -rf "${U:?}"/try-again*                                  # -r: the panel has a button for folders too
            fi
            take_try || { [[ $STOPPED ]] && give_back; failed_twice; return 0; }
        else
            undisturbed after_trial
        fi
        [[ $STOPPED ]] && { give_back; return 0; }
        run_game "$@"

        [[ $STOPPED ]] && return 0
        if [[ -e $U/leaving ]]; then
            give_back
            [[ $(word "$U/leaving") == update* ]] && continue
            return "$CODE"
        fi
        if [[ -e $T/refused || -e $U/refused ]]; then
            give_back
            refused && continue
            return 0
        fi
        # As without this script: the panel decides. A version that proved itself during this run is not on trial any more.
        if [[ ! $TRY ]] || ! on_trial; then return "$CODE"; fi
        say "$CUR ended by itself (code $CODE). While a new version is on trial that counts as failed, also after the command shutdown."
        sleep 10
    done
}

main "$@"; exit $?
