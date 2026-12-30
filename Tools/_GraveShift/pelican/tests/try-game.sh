#!/bin/bash
# SPDX-License-Identifier: AGPL-3.0-or-later
#
# Does a finished release run? Installs it with the real egg-install.sh and runs the real game with the real start.sh on a real PostgreSQL:
# started and stopped, updated with a copy of the database, killed until it stays off, taken back, and broken.
#
#   try-game.sh FOLDER graveshift-41 owner/repository
#
# TEST_POSTGRES: host:port:user:password. The user may create databases; those made here are deleted at the end, no other is touched.
# TEST_FOLDER: where to work, 1 GB. TEST_PORT: the port of the game. TEST_SCRIPTS: the scripts, if not those of this project.
# With client_download = server the first answer to the launcher takes long, because the game works through the whole client for it.
# Needs bash, .NET, openssl, unzip and curl, so that it runs in the image of the live server too: try-game-in-image.sh.
# Nothing leaves this machine: GitHub and Discord are played, and the game gets a proxy that isn't there.
set -euo pipefail
FILES=$(cd "$1" && pwd -P) TAG=$2 REPOSITORY=$3
# shellcheck disable=SC2034    # for play-github.sh
SCRIPTS=${TEST_SCRIPTS:-$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)}
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)
PORT=${TEST_PORT:-12171}
IFS=: read -r PG_HOST PG_PORT PG_USER PG_PASSWORD <<<"${TEST_POSTGRES:?host:port:user:password}"
WORK=$(mktemp -d "${TEST_FOLDER:-/tmp}/try-game.XXXXXX")
SERVER=$WORK/server GROUP='' LOG='' HANDED_OUT='' NAME=try_game_$$_$RANDOM MADE=()
BEFORE=graveshift-$((${TAG#*-} - 1)) AFTER=graveshift-$((${TAG#*-} + 1))
WEB=$(command -v curl)

clean_up() {
    if [[ $GROUP ]]; then kill -KILL -- "-$GROUP" 2>/dev/null; fi
    for database in "${MADE[@]}"; do sql postgres "drop database if exists \"$database\" with (force)"; done
    rm -rf "${WORK:?}"
} >/dev/null 2>&1
trap 'clean_up || true' EXIT
trap 'exit 1' INT TERM

bad() {
    echo "THIS RELEASE DOES NOT WORK: $1"
    if [[ -s $LOG ]]; then echo "The end of the console:"; tail -n 60 "$LOG" | sed "s/${PG_PASSWORD:-nothing}/(password)/g; s/^/    | /"; fi
    exit 1
}
is() { [[ $2 == "$3" ]] || bad "$1: \"$2\" instead of \"$3\""; }
says() { grep -qF -- "$1" "$LOG" || bad "the console does not say \"$1\""; }

# within SECONDS COMMAND...: waits until COMMAND works.
within() {
    local end=$((SECONDS + $1))
    shift
    until "$@"; do ((SECONDS < end)) || return 1; sleep 0.2; done
}

sql() { # DATABASE ARGUMENTS FOR psql: with the program that is in the release
    local database=$1
    shift
    if [[ $# == 1 ]]; then set -- -c "$1"; fi
    LD_LIBRARY_PATH=$TOOLS PGPASSWORD=$PG_PASSWORD PGCONNECT_TIMEOUT=15 "$TOOLS/psql" -X -q -At -v ON_ERROR_STOP=1 -h "$PG_HOST" -p "$PG_PORT" -U "$PG_USER" -d "$database" "$@"
}
make_database() { MADE+=("$1"); sql postgres "create database \"$1\" template template0" || bad "there is no database $1"; }
note() { sql "$1" "insert into server (name) values ('$2')"; }
notes() { sql "$1" "select name from server where name like '% the update' order by server_id" | paste -s -d ,; }

# use_database NAME: into the config that comes with the release.
use_database() {
    sed -E -i "s/^engine = .*/engine = \"postgres\"/; s/^pg_host = .*/pg_host = \"$PG_HOST\"/; s/^pg_port = .*/pg_port = $PG_PORT/; s/^pg_username = .*/pg_username = \"$PG_USER\"/
        s/^pg_password = .*/pg_password = \"$PG_PASSWORD\"/; s/^pg_database = .*/pg_database = \"$1\"/" "$SERVER/server_config.toml"
    is "the database lines in the config of the release" "$(grep -cxF -e 'engine = "postgres"' -e "pg_host = \"$PG_HOST\"" -e "pg_port = $PG_PORT" -e "pg_username = \"$PG_USER\"" \
        -e "pg_password = \"$PG_PASSWORD\"" -e "pg_database = \"$1\"" "$SERVER/server_config.toml")" 6
}

# Like the panel: a process group of its own, in which Stop reaches everything.
start() {
    LOG=$WORK/$1.log
    rm -f "$WORK/group"
    (cd "$SERVER" && exec setsid --wait env --default-signal=INT HTTP_PROXY=http://127.0.0.1:1 HTTPS_PROXY=http://127.0.0.1:1 PATH="$WORK/programs:$PATH" \
        bash -c 'echo $$ >"$0"; exec bash start.sh "$@"' "$WORK/group" --cvar "net.port=$PORT" --cvar net.bindto=127.0.0.1 \
        --cvar "status.bind=127.0.0.1:$PORT" --cvar hub.advertise=false --cvar game.map=Empty >"$LOG" 2>&1 </dev/null) &
    STARTED=$!
    within 10 test -s "$WORK/group" || bad "it cannot be started"
    GROUP=$(<"$WORK/group")
}
runs() { kill -0 "$STARTED" 2>/dev/null; }
ended() { ! runs; }

# ready TIMES: "Server Version" is what the panel waits for.
ready() { ended || (($(grep -c 'Server Version' "$LOG") >= $1)); }

# is_up VERSION [TIMES]: the game says that it is ready, for the first or for a later time, and answers to the launcher with its version.
is_up() {
    local began=$SECONDS
    within 300 ready "${2:-1}" || bad "$1 is not up after 5 minutes"
    runs || bad "$1 did not start"
    answers "$1"
    is "the version in use" "$(<"$SERVER/versions/current.txt")" "$1"
    echo "$1 is up after $((SECONDS - began)) seconds."
}
ask() { "$WEB" -q -s -f --noproxy '*' --max-time "$1" -o "$WORK/info" "http://127.0.0.1:$PORT/info${2:-}"; }
hears() { grep -qE "\"$1\": *$2" "$WORK/info" || bad "the launcher hears something else than $1 = $2: $(cut -c 1-500 "$WORK/info")"; }

# answers VERSION: to the launcher, and with the right client.
answers() {
    if grep -q '"download"' "$SERVER/versions/$1/build.json"; then
        within 30 ask 10 || bad "$1 does not answer to the launcher"
        hears version "\"$1\""
    elif [[ $HANDED_OUT ]]; then
        # The client is the same in all versions here, so the game need not work through it again.
        within 30 ask 10 '?can_skip_build=1' || bad "$1 does not answer to the launcher"
        hears public_key '"[^"]+"'
    else
        # The server hands out the client itself. Then the name of the version for the launcher is a checksum over all its files.
        within 60 ask 420 || bad "$1 does not answer to the launcher"
        hears acz true
        hears version '"[0-9A-Fa-f]{64}"'
        hears manifest_hash '"[0-9A-Fa-f]{64}"'
        HANDED_OUT=yes
    fi
}

# finish SECONDS: the start command ends by itself in this time, with code 0.
finish() {
    local code=0
    within "$1" ended || bad "it does not end"
    wait "$STARTED" || code=$?
    GROUP=''
    is "the code at the end" "$code" 0
}
# The panel kills everything 10 seconds after Stop.
stop() { kill -INT -- "-$GROUP"; finish 10; }

# The steps that the database has are those that the release names.
all_steps() {
    is "the steps of the database $1" "$(sql "$1" 'select "MigrationId" from "__EFMigrationsHistory" order by 1' | LC_ALL=C sort | sha256sum)" \
        "$(grep -oE '"id": *"[^"]+"' "$SERVER/versions/$TAG/release-info.json" | cut -d '"' -f 4 | LC_ALL=C sort | sha256sum)"
}

# another_version NAME: the same game under another name. Hard links, so it needs no room.
another_version() {
    local folder=$SERVER/versions/$1 file
    cp -al "$SERVER/versions/$TAG" "$folder"
    for file in build.json release-info.json; do
        sed "s/$TAG\"/$1\"/; s/\"number\": *${TAG#*-},/\"number\": ${1#*-},/" "$folder/$file" >"$folder/new"
        mv -f "$folder/new" "$folder/$file"
    done
}

# order VERSION yes|no DATABASE: what the game leaves when an update is approved, downloaded and checked.
order() {
    local measured=''
    mkdir -p "$SERVER/update"
    printf '%s\n' "HOST=$PG_HOST" "PORT=$PG_PORT" "NAME=$3" "USER=$PG_USER" "PASSWORD=$PG_PASSWORD" "MAJOR=$MAJOR" >"$SERVER/update/db"
    if [[ $2 == yes ]]; then
        measured=$(bash "$SERVER/start.sh" try-copy) || bad "the trial copy of the database fails: $(<"$SERVER/update/db-error.log")"
        [[ $measured =~ ^COPY\ ([0-9]+)\ ([0-9]+)$ ]] || bad "the trial copy says \"$measured\""
        measured="COPY_MB=$((BASH_REMATCH[1] / 1048576 + 1))
COPY_SECONDS=${BASH_REMATCH[2]}"
    else
        rm "$SERVER/update/db"
    fi
    printf '%s\n' "VERSION=$1" "SHA256=$(<"$SERVER/versions/$1/.verified")" "COPY=$2" "CONFIG=$(bash "$SERVER/start.sh" database-sum)" \
        "DATABASE=$(printf 'postgres\n%s\n%s\n%s' "${PG_HOST,,}" "$PG_PORT" "$3" | sha256sum | cut -c 1-64)" "LIMIT_MB=0" "MADE=$(date +%s)" "$measured" >"$SERVER/update/ready"
}

# The game empties this file when it starts, because no webhook is set. So it goes in just before the script needs it.
play_discord() { echo https://discord.com/api/webhooks/1/played >"$SERVER/update/webhook"; }

stays_off() { # VERSION WHERE
    finish 60
    says "$1 ended early twice, the last time $2"
    says "To go back to $BEFORE: make an empty file with the name go-back"
    grep -qF "The server is off.** The update to **$1** ended early twice, the last time $2" "$WORK/told" || bad "Discord was not told that the server is off"
    grep -q "^$1 failed " "$SERVER/data/updates/blocked" || bad "$1 is not noted as failed"
    is "the version in use" "$(<"$SERVER/versions/current.txt")" "$1"
    : >"$WORK/told"
    # The panel starts it once more by itself.
    start "$1-again"
    finish 30
    says "It stays off"
}

sums() { (cd "$FILES" && sha256sum -- *); }
SUMS=$(sums)
# shellcheck source=/dev/null
. "$HERE/play-github.sh"
play_github "$FILES"
: >"$WORK/told"

echo "--- Reinstall in the panel, then Start on an empty database, then Stop"
SERVER_FOLDER=$SERVER GITHUB_REPO=$REPOSITORY RELEASE_TAG=$TAG PATH="$WORK/programs:$PATH" bash "$WORK/egg-install.sh" >"$WORK/install.log" 2>&1 || true
LOG=$WORK/install.log
says "Installed $TAG."
TOOLS=$(printf '%s\n' "$SERVER/versions/$TAG"/Tools/postgres/* | sort -V | tail -n 1)
MAJOR=$(($(sql postgres 'show server_version_num') / 10000)) || bad "psql from the release cannot reach the database"
TOOLS=$SERVER/versions/$TAG/Tools/postgres/$MAJOR
[[ -x $TOOLS/psql ]] || bad "there are no programs for PostgreSQL $MAJOR"
make_database "$NAME"
use_database "$NAME"
start first
is_up "$TAG"
all_steps "$NAME"
stop

echo "--- Update from $BEFORE, with a copy of the database"
another_version "$BEFORE"
echo "$BEFORE" >"$SERVER/versions/current.txt"
make_database "${NAME}_old"
sql "${NAME}_old" -f "$HERE/older-database.sql" >/dev/null || bad "the older database cannot be made"
note "${NAME}_old" "before the update"
use_database "${NAME}_old"
order "$TAG" yes "${NAME}_old"
start update
is_up "$TAG"
says "Installed $TAG."
all_steps "${NAME}_old"
note "${NAME}_old" "after the update"
within 30 test ! -e "$SERVER/update/trial/not-started" || bad "the game does not say that it is up"
[[ ! -e $SERVER/update/ready && ! -e $SERVER/update/db ]] || bad "the order is still there"
copies=("$SERVER"/data/database-copies/*)
[[ ${#copies[@]} == 1 && ${copies[0]} =~ _before_$TAG\.sql\.gz$ ]] || bad "there is not exactly one copy: ${copies[*]##*/}"
grep -qxF "COPY=${copies[0]#"$SERVER/"}" "$SERVER/update/trial/info" || bad "the copy is not noted"

echo "--- $TAG is killed twice while it is on trial"
kill -KILL "$(<"$SERVER/update/game.pid")"
is_up "$TAG" 2
play_discord
kill -KILL "$(<"$SERVER/update/game.pid")"
stays_off "$TAG" "in the lobby"

echo "--- Back to $BEFORE, with the copy"
: >"$SERVER/update/go-back"
MADE+=("${NAME}_old_$(basename "${copies[0]}" | cut -c 1-15 | tr - _)")
start back
is_up "$BEFORE"
says "Went back to $BEFORE."
now=$(sed -n 's/^pg_database = "\(.*\)"$/\1/p' "$SERVER/server_config.toml")
is "the database in the config" "$now" "${MADE[-1]}"
is "in the database from the copy" "$(notes "$now")" "before the update"
is "in the database from before going back" "$(notes "${NAME}_old")" "before the update,after the update"
[[ -s ${copies[0]%%_*}_going-back.txt ]] || bad "there is no list of what going back has changed"
stop

echo "--- Update to a version that does not start, without a copy"
another_version "$AFTER"
rm "$SERVER/versions/$AFTER/Resources/Assemblies/Content.Server.dll"
echo broken >"$SERVER/versions/$AFTER/Resources/Assemblies/Content.Server.dll"
order "$AFTER" no "$now"
play_discord
start broken
within 240 ended || bad "the broken version does not end"
stays_off "$AFTER" "at the start"
: >"$SERVER/update/go-back"
start back-again
is_up "$BEFORE"
is "the database in the config" "$(sed -n 's/^pg_database = "\(.*\)"$/\1/p' "$SERVER/server_config.toml")" "$now"
is "in the database" "$(notes "$now")" "before the update"
stop

if grep -qF -- "$PG_PASSWORD" "$WORK"/*.log "$WORK/told"; then LOG='' bad "the password of the database is on the console"; fi
is "the files of the release" "$(sums)" "$SUMS"
echo "$TAG runs. It took $((SECONDS / 60)) minutes and $((SECONDS % 60)) seconds, and $(du -sm "$WORK" | cut -f 1) MB."
