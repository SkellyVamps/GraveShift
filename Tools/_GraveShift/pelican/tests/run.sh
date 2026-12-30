#!/bin/bash
# SPDX-License-Identifier: AGPL-3.0-or-later
#
# Tests of start.sh, fetch-update.sh and egg-install.sh.
#
#   run.sh                all tests
#   run.sh 'fetch_*'      only those
#   run.sh list           their names, for running them side by side
#
# Needs bash, python3, curl, zip, unzip, openssl. The tests real_* also need PostgreSQL and its programs; its address is in TEST_POSTGRES
# as host:port:user:password (127.0.0.1:5599:postgres:postgres). They make their own databases and one role and remove them again.
# TEST_PROGRAMS: a folder as postgres-programs.sh makes it. Then these tests use the programs that travel in a release, for the version
# that PostgreSQL has, instead of those of this computer.
# Some tests need root. What is missing is reported as skipped; with TEST_ALL=1 that is a failure (for the workflow).
# TEST_FOLDER: where to work.
#
# shellcheck disable=SC2010,SC2012,SC2015,SC2016,SC2317,SC2329
set -o pipefail
export LC_ALL=C
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)
SCRIPTS=${HERE%/*}
IFS=: read -r PG_HOST PG_PORT PG_USER PG_PASSWORD <<<"${TEST_POSTGRES:-127.0.0.1:5599:postgres:postgres}"
MAJOR=16                                                                    # with a real PostgreSQL: its own, see real_postgres
TEST_ROOT=$(mktemp -d "${TEST_FOLDER:-/tmp}/update-tests.XXXXXX") || exit 1
export TEST_ROOT
PREFIX=gsu_${TEST_ROOT##*.}
PREFIX=${PREFIX,,}
PASSWORD='p"a$s '\''w=rd#1'
PASSED=0 FAILED=0 SKIPPED=0 NAME='' TEST='' S='' RESULT=0 STRICT=''

# --- The world around the scripts --------------------------------------------------------------------------------------------------

clean_up() {
    local item
    [[ $SERVER ]] && kill "$SERVER" 2>/dev/null
    if [[ $USED_POSTGRES ]]; then
        for item in $(sql postgres "select datname from pg_database where datname like '$PREFIX%'"); do
            sql postgres "drop database \"$item\" with (force)" >/dev/null
        done
        sql postgres "drop role if exists ${PREFIX}_role" >/dev/null
    fi
    stop_strict_postgres
    rm -rf "${TEST_ROOT:?}"
}
trap clean_up EXIT
trap 'exit 1' INT TERM

sql() { PGPASSWORD=$PG_PASSWORD psql -h "$PG_HOST" -p "$PG_PORT" -U "$PG_USER" -d "$1" -X -q -A -t -v ON_ERROR_STOP=1 -c "$2" 2>&1; }

start_server() {
    openssl req -x509 -newkey rsa:2048 -nodes -days 2 -subj /CN=test -keyout "$TEST_ROOT/key.pem" -out "$TEST_ROOT/certificate.pem" \
        -addext 'subjectAltName=DNS:discord.com,DNS:discordapp.com,DNS:*.discord.com,DNS:github.com,DNS:release-assets.githubusercontent.com' 2>/dev/null
    cat "$TEST_ROOT/key.pem" "$TEST_ROOT/certificate.pem" >"$TEST_ROOT/both.pem"
    python3 -I "$HERE/serve.py" "$TEST_ROOT" "$TEST_ROOT/both.pem" "$TEST_ROOT/port" 2>"$TEST_ROOT/serve.log" &
    SERVER=$!
    until [[ -e $TEST_ROOT/port ]]; do kill -0 "$SERVER" || exit 1; sleep 0.05; done
}

sha() { sha256sum | cut -c 1-64; }

version() { # NUMBER: an installed version with the fake game in it
    local folder=$S/versions/graveshift-$1
    mkdir -p "$folder/Tools/postgres/$MAJOR" "$folder/Resources/ConfigPresets"
    cp "$HERE/fake-game.sh" "$folder/Robust.Server"
    cp "$HERE/fake-postgres.sh" "$folder/Tools/postgres/$MAJOR/pg_dump"
    cp "$SCRIPTS/start.sh" "$SCRIPTS/fetch-update.sh" "$folder/"
    echo "of the release" >"$folder/Resources/ConfigPresets/ours.toml"
    echo "graveshift-$1" | sha >"$folder/.verified"
}

new_server() { # a server folder with version 40 in use and 41 prepared
    TEST=$TEST_ROOT/$NAME S=$TEST_ROOT/$NAME/server
    export TEST
    rm -rf "${TEST:?}"
    mkdir -p "$S/data/database-copies" "$S/update"
    cp "$SCRIPTS/start.sh" "$S/start.sh"
    version 40
    version 41
    echo graveshift-40 >"$S/versions/current.txt"
    printf '%s\n' 'hostname = "x"' '[database]' 'engine = "postgres"' 'pg_host = "db"' '  pg_database = "ss14" # the live one' '[log]' 'level = 2' >"$S/server_config.toml"
    echo "https://discord.com/api/webhooks/1/$NAME" >"$S/update/webhook"
    printf 'dump-header = "%s"\n' "$TEST/hacked" >"$S/.curlrc"             # always() looks whether anybody has read it
    touch "$TEST/sleeps" "$TEST/discord" "$TEST/console"
}

plan() { printf '%s\n' "$@" >"$S/plan"; rm -f "$S/runs"; }

connection() { # what the game writes into update/db
    if [[ $1 ]]; then
        printf '%s\n' "HOST=$PG_HOST" "PORT=$PG_PORT" "NAME=$1" "USER=$2" "PASSWORD=$3" "MAJOR=$MAJOR"
    else
        printf '%s\n' HOST=db.internal PORT=5439 NAME=ss14 USER=ss14user "PASSWORD=$PASSWORD" "MAJOR=$MAJOR"
    fi >"$S/update/db"
}

order() { # NUMBER yes|no [TIME OF THE COPY] [CHANGED LINES...]: an approved order, with "leaving"
    local line stamp=${3:-20270103-201500}
    echo "${stamp:0:8} ${stamp:9:2}:${stamp:11:2}:${stamp:13:2}" >"$TEST/stamp"
    printf '%s\n' "VERSION=graveshift-$1" "SHA256=$(cat "$S/versions/graveshift-$1/.verified")" "COPY=$2" \
        "CONFIG=$(bash "$S/start.sh" database-sum)" "DATABASE=$(echo db | sha)" LIMIT_MB=0 "MADE=$(date +%s)" COPY_MB=1 COPY_SECONDS=1 >"$S/update/ready"
    for line in "${@:4}"; do echo "$line" >>"$S/update/ready"; done
    [[ $2 == no ]] || connection
    echo "update graveshift-$1" >"$S/update/leaving"
}

run() { # starts the start script like the panel, until it ends
    rm -f "$TEST/step" "$TEST/killed" "$TEST/killed-late"
    {
        # shellcheck disable=SC2016
        (cd / && LC_ALL=C.UTF-8 HOME=$S PATH=$HERE/stand-ins:$PATH exec /usr/bin/timeout -s KILL 50 setsid --wait env --default-signal=INT,TERM \
            bash -c 'echo "$$" >"$TEST/group"; exec bash "$@"' - "$S/start.sh" "$@") \
            </dev/null >>"$TEST/console" 2>&1
        RESULT=$?
    } 2>/dev/null
}

run_later() { rm -f "$S/update/off"; run; } # a person presses Start some time after the server went off

# --- Checks ------------------------------------------------------------------------------------------------------------------------

passed() { PASSED=$((PASSED + 1)); }
failed() { FAILED=$((FAILED + 1)); printf '  FAILED %s: %s\n' "$NAME" "$1"; }
is() { if [[ $2 == "$3" ]]; then passed; else failed "$1: \"$2\" instead of \"$3\""; fi; }
yes() { if "${@:2}" >/dev/null 2>&1; then passed; else failed "$1"; fi; }
no() { if "${@:2}" >/dev/null 2>&1; then failed "$1"; else passed; fi; }
skip() {
    if [[ $TEST_ALL ]]; then failed "$1"; return; fi
    SKIPPED=$((SKIPPED + 1))
    printf '  SKIPPED %s: %s\n' "$NAME" "$1"
}

current() { cat "$S/versions/current.txt"; }
runs() { paste -s -d ' ' "$S/runs" 2>/dev/null | sed 's/graveshift-//g'; }
info() { sed -n "s/^$1=//p" "$S/update/trial/info"; }
last() { sed -n "s/^$1=//p" "$S/data/updates/last"; }
result() { sed -n "s/^$1=//p" "$S/update/result" 2>/dev/null; }
copies() { find "$S/data/database-copies" -type f ! -name '*_going-back.txt' | wc -l; }
messages() { wc -l <"$TEST/discord"; }
said() { grep -qF -- "$1" "$TEST/console"; }
told() { grep -qF -- "$1" "$TEST/discord"; }

no_order() { # nothing of an order is left
    is "$1: nothing left" "$(cd "$S/update" && ls -d ready leaving db trial.new 2>/dev/null; find "$S" -name '*.part' -o -name '*.tmp')" ""
}

always() { # what must be true in every test
    no "the panel's words are never printed" grep -E 'Server +Version' "$TEST/console"
    no "no password on the console" grep -F 'p"a$s' "$TEST/console"
    no "no webhook address on the console" grep -F 'api/webhooks' "$TEST/console"
    no "no player data on the console" grep -iF 'secret row' "$TEST/console"
    no "nothing secret on a command line" test -e "$TEST/leaks"
    no "a .curlrc in the server folder does not count" test -e "$TEST/hacked"
    is "no error of bash" "$(grep -E 'line [0-9]+: ' "$TEST/console" | head -n 3)" ""
    [[ -e $S/environment ]] && no "the game does not get the password" grep -E '^PG[A-Z]+=|p"a\$s' "$S/environment"
}

# --- Normal running ----------------------------------------------------------------------------------------------------------------

test_start_normal() {
    new_server
    plan 'exit 0' 'exit 7' 'stop'
    ROBUST_CVARS='a=b;c=d' run --cvar 'game.hostname=a b' '*'
    is "code of the game" "$RESULT" 0
    is "arguments" "$(paste -s -d '|' "$S/arguments")" "--config-file|$S/server_config.toml|--data-dir|$S/data|--cvar|log.path=$S/logs|--cvar|game.hostname=a b|*"
    yes "environment" grep -xF 'ROBUST_CVARS=a=b;c=d' "$S/environment"
    yes "the game knows the script" grep -x 'GRAVESHIFT_START_SCRIPT=[0-9]*' "$S/environment"
    is "the folder is private" "$(stat -c %a "$S/update")" 700
    run
    is "other code of the game" "$RESULT" 7
    run
    is "Stop" "$RESULT $(cat "$S/signals")" "0 SIGINT"
    is "only the version in use" "$(runs)" "40 40 40"
    is "no message" "$(messages)" 0
    printf 'path = "own"\n' >>"$S/server_config.toml"
    run
    no "the owner's log folder" grep log.path "$S/arguments"
}

test_start_terminal() {
    new_server
    plan 'echo ready-for-input; read -r text; echo "got <$text>"; [[ -t 0 && -t 1 ]] && echo "is a terminal"; while :; do /bin/sleep 0.1; done'
    HOME=$S PATH=$HERE/stand-ins:$PATH python3 -I "$HERE/terminal.py" "$TEST/console" 'ready-for-input' 'hello there\r' 'is a terminal' '\x03' -- bash "$S/start.sh"
    is "ends" "$?" 0
    yes "console line arrives" said 'got <hello there>'
    is "Stop arrives once" "$(cat "$S/signals")" SIGINT
    # The script itself is busy: Stop during the copy of the database.
    echo wait >"$S/dump-mode"
    order 41 yes
    local began=$SECONDS
    HOME=$S PATH=$HERE/stand-ins:$PATH python3 -I "$HERE/terminal.py" "$TEST/console" 'the copy is running' '\x03' -- bash -c "
        (until [[ -e $S/dumping ]]; do /bin/sleep 0.1; done; echo the copy is running) & exec bash $S/start.sh"
    is "Stop during the copy ends it at once" "$((SECONDS - began < 10))" 1
    is "Stop during the copy: old version" "$(current)" graveshift-40
    yes "the order stays" test -e "$S/update/ready" -a -e "$S/update/leaving"
    is "no failure is reported" "$(messages) $(result RESULT)" "0 "
    rm "$S/dump-mode"
    plan stop
    run
    is "the next start installs it" "$(current) $(runs)" "graveshift-41 41"
}

test_config_missing() {
    local kind
    for kind in missing empty; do
        new_server
        plan stop
        if [[ $kind == empty ]]; then : >"$S/server_config.toml"; else rm "$S/server_config.toml"; fi
        run
        is "$kind config: no start" "$(runs)" ""
        yes "$kind config: told" told "config file"
        run
        yes "the panel's own second start ends at once" said "by itself"
        is "$kind config: one message" "$(messages)" 1
        always
    done
}

test_current_wrong() {
    local text
    for text in '' 'graveshift-99' '../../x' 'graveshift-40 graveshift-41' $'graveshift-40\nrm' 'graveshift-41.new' '$(touch x)'; do
        new_server
        mkdir "$S/versions/graveshift-41.new"
        plan stop
        printf '%s' "$text" >"$S/versions/current.txt"
        run
        is "wrong name <$text>: no start" "$(runs) $(messages)" " 1"
        yes "names what is there" said 'graveshift-40'
    done
    printf ' graveshift-41 \r\n' >"$S/versions/current.txt"
    run_later
    is "spaces and line ends of the panel's editor" "$(runs)" 41
    printf '\xef\xbb\xbfgraveshift-40\r\n' >"$S/versions/current.txt"
    plan stop
    run
    is "from a Windows editor, with a mark in front" "$(runs)" 40
}

# --- Installing --------------------------------------------------------------------------------------------------------------------

test_update_without_copy() {
    new_server
    echo "of the owner" | tee "$S/versions/graveshift-40/Resources/ConfigPresets/mine.toml" >"$S/versions/graveshift-40/Resources/ConfigPresets/ours.toml"
    plan 'proven; stop'
    order 41 no
    run
    is "installed at once and in the same container" "$(current) $(runs)" "graveshift-41 41"
    is "way back" "$(info PREVIOUS) $(info COPY)" "graveshift-40 none"
    is "own preset" "$(cat "$S/versions/graveshift-41/Resources/ConfigPresets/mine.toml")" "of the owner"
    is "preset of the release" "$(cat "$S/versions/graveshift-41/Resources/ConfigPresets/ours.toml")" "of the release"
    is "summary" "$(last VERSION) $(last PREVIOUS) $(last DATABASE_FROM) $(last PROVEN)" "graveshift-41 graveshift-40 none no"
    is "no copy" "$(copies)" 0
    no_order "after it"
    is "no message" "$(messages)" 0
}

test_update_in_the_loop() {
    new_server
    order 41 yes
    mv "$S/update/ready" "$S/ready.later"; mv "$S/update/db" "$S/db.later"; rm "$S/update/leaving"
    plan 'mv db.later update/db; mv ready.later update/ready; leave graveshift-41' 'proven; exit 0'
    run
    is "both ran in one container" "$(runs)" "40 41"
    is "a proven version ends like before" "$RESULT" 0
    is "copy" "$(copies) $(info COPY)" "1 data/database-copies/20270103-201500_before_graveshift-41.sql.gz"
    is "checksum of the copy" "$(sha <"$S/$(info COPY)")" "$(info COPY_SHA256)"
    is "nobody else reads it" "$(stat -c '%a' "$S/$(info COPY)" "$S/data/database-copies" "$S/update/trial/db" | paste -s -d ' ')" "600 700 600"
    yes "options of pg_dump" grep -x -- '--lock-wait-timeout=60s' "$S/dump-arguments"
    is "server and database" "$(grep SERVER "$S/dump-arguments")" "SERVER ss14user@db.internal:5439/ss14"
    yes "the connection for going back is flushed" grep -q '^sync .*trial.new/db$' "$TEST/steps"
    is "password with special signs" "$(grep PASSWORD "$S/dump-arguments")" "PASSWORD $PASSWORD"
    is "database changed" "$(last DATABASE_FROM)" graveshift-41
    plan stop
    run
    is "proven is noted" "$(last PROVEN)" yes
    no_order "after it"
}

test_order_goes_in_at_the_next_start() { # however the game ended
    local case
    for case in 'exit 1' 'exit 0' stop 'kill -SEGV $$' 'echo uptime >update/leaving; exit 0' 'echo "update graveshift-99" >update/leaving; exit 0' 'power_cut'; do
        new_server
        order 41 yes
        mv "$S/update/ready" "$S/ready.later"; mv "$S/update/db" "$S/db.later"; rm "$S/update/leaving"
        plan "mv db.later update/db; mv ready.later update/ready; $case" 'proven; stop'
        run
        [[ $(wc -l <"$S/runs") == 1 ]] && run
        is "<$case>: installed at the next start" "$(current) $(runs)" "graveshift-41 40 41"
        is "<$case>: with a copy, no message" "$(copies) $(messages)" "1 0"
        no_order "<$case>"
    done
    # Cancel, or on hold: the game has taken the order away.
    new_server
    order 41 yes
    mv "$S/update/ready" "$S/ready.later"; rm "$S/update/leaving"
    plan 'mv ready.later update/ready; rm update/ready; exit 1' stop
    run; run
    is "taken away: not installed" "$(current) $(runs) $(copies)" "graveshift-40 40 40 0"
}

test_order_replaces_a_failing_version() { # an order was given while 41 was on trial, and 41 breaks down
    on_trial yes
    version 42
    order 42 no
    mv "$S/update/ready" "$S/ready.later"; rm "$S/update/leaving"
    plan 'up; mv ready.later update/ready; exit 134' stop
    run
    is "42 comes at once" "$(current) $(runs) $(info PREVIOUS) $(messages)" "graveshift-42 41 42 graveshift-40 0"
}

test_leaving_without_order() {
    new_server
    echo "update graveshift-41" >"$S/update/leaving"
    plan stop
    run
    is "nothing is installed" "$(current) $(runs)" "graveshift-40 40"
    no_order "after it"
}

test_order_wrong() {
    local line why
    while IFS='|' read -r why line; do
        new_server
        order 41 yes 20270103-201500 "$line"
        plan stop
        run
        is "<$line>" "$(current) $(runs) $(result WHY) $(messages)" "graveshift-40 40 $why 1"
        no_order "<$line>"
        is "<$line>: no copy stays" "$(copies)" 0
    done <<LINES
order|MADE=yesterday
order|COPY=maybe
order|LIMIT_MB=-5
order|COPY_MB=lots
order|DATABASE=1
order|SHA256=abc
files|SHA256=$(echo other | sha)
config|CONFIG=$(echo other | sha)
old|MADE=$(($(date +%s) - 8 * 86400))
old|MADE=$(($(date +%s) + 3 * 86400))
space|LIMIT_MB=1
space|COPY_MB=999999999
LINES
    for line in 'graveshift-41/../graveshift-40' '../x' 'graveshift-41 x' '' 'graveshift-1234567890'; do
        new_server
        order 41 yes 20270103-201500 "VERSION=$line"
        plan stop
        run
        is "version <$line>" "$(current) $(runs) $(copies) $(result WHY) $(messages)" "graveshift-40 40 0 order 1"
        no_order "version <$line>"
    done
    new_server
    version 39
    order 39 yes
    plan stop
    run
    is "an order for an older version" "$(current) $(result WHY) $(copies)" "graveshift-40 older 0"
    new_server
    order 41 no
    rm "$S/versions/graveshift-41/.verified"
    plan stop
    run
    is "a folder that is not complete" "$(current) $(result WHY)" "graveshift-40 files"
    new_server
    order 41 yes
    sed -i 's/pg_host = "db"/pg_host = "elsewhere"/' "$S/server_config.toml"
    plan stop
    run
    is "database settings changed after the approval" "$(current) $(result WHY)" "graveshift-40 config"
    new_server
    order 41 no 20270103-201500 'LIMIT_MB=0008'
    plan stop
    run
    is "numbers with a zero in front" "$(current)" graveshift-41
}

test_copy_fails() {
    local mode
    for mode in refuse half late-error; do
        new_server
        echo old >"$S/data/database-copies/20260101-000000_before_graveshift-30.sql.gz"
        echo "$mode" >"$S/dump-mode"
        order 41 yes
        plan stop
        run
        is "$mode: not installed" "$(current) $(runs) $(result RESULT) $(result WHY)" "graveshift-40 40 not-installed copy"
        is "$mode: only the older copy" "$(copies)" 1
        no_order "$mode"
        is "$mode: one message" "$(messages)" 1
        yes "$mode: it says why" told "the copy of the database failed"
        always
    done
    is "errors are kept, only for the owner" "$(stat -c %a "$S/update/db-error.log")" 600
    new_server
    echo hang >"$S/dump-mode"
    order 41 yes
    plan stop
    TIME_LIMIT=1 run
    is "a silent network: time limit" "$(current) $(result WHY)" "graveshift-40 copy"
    is "at least 10 minutes" "$(awk '{ print $4 }' "$TEST/timeouts")" 600
    order 41 yes 20270103-201500 COPY_SECONDS=1000
    TIME_LIMIT=1 run
    is "three times the trial" "$(tail -n 1 "$TEST/timeouts" | awk '{ print $4 }')" 3000
    new_server
    order 41 yes
    sed -i 's/^MAJOR=.*/MAJOR=99/' "$S/update/db"
    plan stop
    run
    is "no programs for this PostgreSQL" "$(current) $(result WHY)" "graveshift-40 copy"
    new_server
    order 41 yes
    echo "SSLMODE=requires" >>"$S/update/db"
    plan stop
    run
    is "a mistyped encryption setting is not ignored" "$(current) $(result WHY)" "graveshift-40 copy"
    new_server
    order 41 yes
    printf '%s\n' SSLMODE=verify-full 'SSLROOTCERT=/a b/c.pem' >>"$S/update/db"
    plan stop
    run
    is "encryption setting" "$(current) $(grep SSL "$S/dump-arguments")" "graveshift-41 SSL verify-full /a b/c.pem"
}

test_copies_are_kept() {
    local n names
    new_server
    for n in 1 2 3; do old_copy $((20 - n)) "3$n"; done
    echo mine >"$S/data/database-copies/my own.sql.gz"
    echo refuse >"$S/dump-mode"
    plan stop stop stop stop stop stop stop
    for n in 1 2 3; do order 41 yes "2027010$n-000000"; run; done
    is "three failed attempts leave the old copies alone" "$(copies)" 4
    rm "$S/dump-mode"
    order 41 yes "$(date +%Y%m%d)-000000"
    run
    is "on trial: nothing is deleted" "$(copies)" 5
    rm "$S/update/trial/not-proven"
    echo COPY_DAYS=0 >"$S/update/settings"
    run
    names=$(cd "$S/data/database-copies" && ls | cut -c 1-8 | paste -s -d ' ')
    is "proven: the three newest" "$names" "$(date -d '-18 days' +%Y%m%d) $(date -d '-17 days' +%Y%m%d) $(date +%Y%m%d) my own.s"
    touch "$S/data/database-copies/20200101-000000_before_graveshift-1.sql.gz"
    rm "$S"/data/database-copies/*_graveshift-3*
    sed -i "s|^COPY=.*|COPY=data/database-copies/20200101-000000_before_graveshift-1.sql.gz|" "$S/update/trial/info"
    touch "$S/data/database-copies/20200102-000000_before_graveshift-2.sql.gz"
    rm "$S/update/settings"
    run
    is "older than 90 days go, but not the one of the last update" "$(cd "$S/data/database-copies" && ls 2020* | cut -c 1-8)" 20200101
}

test_script_renewal() {
    new_server
    local new=$S/versions/graveshift-41/start.sh
    sed -i 's/^SCRIPT_VERSION=.*/SCRIPT_VERSION=99/' "$new"
    order 41 no
    plan stop 'proven; stop' stop
    run
    run
    no "not from a version on trial" grep -q '^SCRIPT_VERSION=99' "$S/start.sh"
    run
    yes "from a proven one" grep -q '^SCRIPT_VERSION=99' "$S/start.sh"
    yes "the old one stays" cmp "$S/start.sh.before" "$SCRIPTS/start.sh"
    cp "$SCRIPTS/start.sh" "$S/start.sh"
    echo 'if' >>"$new"
    run
    yes "not a broken one" cmp "$S/start.sh" "$SCRIPTS/start.sh"
    sed -e 's/^SCRIPT_VERSION=.*/SCRIPT_VERSION=99/' -e 's/for program in awk/for program in no-such-program awk/' "$SCRIPTS/start.sh" >"$new"
    run
    yes "not one that does not work here" cmp "$S/start.sh" "$SCRIPTS/start.sh"
    yes "self-test" bash "$S/start.sh" self-test
}

# --- A version that does not start -------------------------------------------------------------------------------------------------

on_trial() { # version 41 has just been installed
    new_server
    order 41 "${1:-no}"
    plan stop
    run
    : >"$TEST/console"
}

test_trial_fails() {
    local case where
    while IFS='|' read -r where case; do
        on_trial yes
        plan "$case" "$case"
        run
        is "<$case>: two tries" "$(runs)" "41 41"
        yes "<$case>: told where" told "$where"
        is "<$case>: one message" "$(messages)" 1
        yes "<$case>: blocked" grep '^graveshift-41 failed' "$S/data/updates/blocked"
        is "<$case>: it does not go back by itself" "$(current)" graveshift-41
        run
        yes "<$case>: the panel's own second start" said "by itself"
        run_later
        is "<$case>: no third try" "$(runs)" "41 41"
        is "<$case>: the same message at most once an hour" "$(messages)" 1
        always
    done <<'LINES'
at the start|exit 0
at the start|exit 134
at the start|kill -SEGV $$
while it was running|up; exit 0
in the lobby|up; echo lobby >update/trial/where; exit 134
in the round|up; echo round >update/trial/where; exit 0
LINES
    sed -i -E 's/=[0-9]{10}$/=1600000000/' "$S/update/told"
    run_later
    is "after an hour once more" "$(messages)" 2
    : >"$S/update/try-again"
    plan 'exit 1' 'proven; exit 3'
    run_later
    is "try-again gives two tries" "$(runs) $RESULT" "41 41 3"
    no "the request is used up" test -e "$S/update/try-again"
}

test_trial_program_missing() {
    on_trial
    chmod -x "$S/versions/graveshift-41/Robust.Server"
    : >"$S/runs"
    run
    is "told" "$(messages)" 1
    is "tries are used up" "$(ls "$S/update/trial" | grep -c try)" 0
    sed -i '/Permission denied/d' "$TEST/console"
}

test_trial_not_counted() {
    local case
    for case in 'up; stop' 'stop' 'up; echo uptime >update/leaving; exit 0' 'up; power_cut' 'echo unreachable >update/trial/refused; exit 0'; do
        on_trial
        plan "$case" "$case" "$case" "$case" 'proven; stop'
        run; run; run; run; run
        yes "<$case>: four times, and it still runs" grep -q 41 <(sed -n 5p "$S/runs")
    done
    on_trial
    plan 'exit 1' 'up; stop' 'up; power_cut' 'exit 1'
    run; run; run
    is "one failure, Stop, power cut: one try was left" "$(runs) $(messages)" "41 41 41 41 1"
    on_trial
    plan 'power_cut' 'power_cut' 'stop'
    run; run; run
    is "killed before the version was up: counts" "$(runs) $(messages)" "41 41 1"
    on_trial
    plan 'proven; exit 0' 'exit 0' 'exit 0' 'exit 0' 'exit 0'
    run; run; run; run; run
    is "code 0 five times after a good start: as without the script" "$(runs) $(messages)" "41 41 41 41 41 0"
}

test_refused() {
    local reason where
    while read -r reason where; do
        on_trial
        plan "echo $reason >$where; exit 0" stop
        run
        is "$reason: off, no try used" "$(runs) $(ls "$S/update/trial" | grep -c try) $(messages)" "41 2 1"
        run
        is "$reason: the panel's own second start does not start the game" "$(runs)" 41
        run_later
        is "$reason: a person can try again" "$(runs)" "41 41"
        always
    done <<'LINES'
newer-database update/trial/refused
other-database update/trial/refused
no-copy update/trial/refused
wrong-config update/trial/refused
wrong-login update/trial/refused
no-database update/trial/refused
no-rights update/trial/refused
cannot-change update/trial/refused
nonsense update/refused
LINES
    new_server
    plan 'echo newer-database >update/refused; exit 0' stop
    run
    is "without a trial" "$(runs) $(messages)" "40 1"
    # The game waits 10 minutes by itself. Away for 5: it never refuses. Away for 15: it refuses once.
    on_trial
    plan 'echo unreachable >update/trial/refused; exit 0' 'echo unreachable >update/trial/refused; exit 0' 'proven; stop'
    run
    is "database away: waits, one message, goes on" "$(runs) $(messages)" "41 41 41 1"
}

test_wrong_settings() { # the server stays off until somebody has changed them
    local reason what check only trial number tries blameless
    while IFS='|' read -r reason what check only; do
        for trial in no yes; do
            [[ $only && $only != "$trial" ]] && continue
            if [[ $trial == yes ]]; then on_trial yes; else new_server; : >"$S/runs"; fi
            plan "echo $reason >update/$([[ $trial == yes ]] && echo trial/)refused; exit 1" 'proven; stop'
            number=40 tries=''
            [[ $trial == yes ]] && number=41 tries='try1 try2'
            run
            is "$reason, trial $trial: it is not started again, one message" "$(runs) $(messages) $RESULT" "$number 1 0"
            yes "$reason, trial $trial: Discord hears what is wrong" told "$what"
            yes "$reason, trial $trial: and what to check" told "$check"
            yes "$reason, trial $trial: and how to go on" told "Then press Start."
            yes "$reason, trial $trial: the console too" said "$what"
            yes "$reason, trial $trial: the console too, what to check" said "$check"
            no "$reason, trial $trial: nobody is told that it keeps trying" grep -E 'keeps trying|keep waiting' "$TEST/console" "$TEST/discord"
            no "$reason, trial $trial: no value of a setting on Discord" grep -E 'ss14|"db"|db\.internal' "$TEST/discord"
            yes "$reason, trial $trial: Discord points to the console" told "The console of the panel says more. Please do **not** press Reinstall."
            is "$reason, trial $trial: only a trial is mentioned as one" "$(grep -c 'trial goes on after that' "$TEST/discord")" "$([[ $trial == yes ]] && echo 1 || echo 0)"
            # With cannot-change the update may well be the reason: it wants to change more than the user may.
            blameless=0
            [[ $trial == yes && $reason != cannot-change ]] && blameless=1
            is "$reason, trial $trial: a trial is not to blame" "$(grep -c 'The update is not the reason' "$TEST/discord")" "$blameless"
            is "$reason, trial $trial: only true words about the database" "$(grep -c 'The database was not touched' "$TEST/discord")" "$([[ $reason == cannot-change ]] && echo 0 || echo 1)"
            is "$reason, trial $trial: no try is used, nothing is blocked" "$(cd "$S/update/trial" 2>/dev/null && ls -d try* | paste -s -d ' ')$(cat "$S/data/updates/blocked" 2>/dev/null)" "$tries"
            run
            is "$reason, trial $trial: the panel's own second start does not start the game" "$(runs)" "$number"
            always
            run_later
            is "$reason, trial $trial: after a change it goes on with the same version" "$(runs) $(messages) $(current)" "$number $number 1 graveshift-$number"
            [[ $trial == yes ]] && no "$reason: and the trial ends well" test -e "$S/update/trial/not-proven"
        done
    done <<'LINES'
wrong-config|a mistake in its settings file server_config.toml|The console names the mistake and its line. Correct it.
wrong-login|does not accept the user or the password|Check pg_username and pg_password under [database] in server_config.toml
no-database|no database with the name|Check pg_database, pg_host and pg_port under [database] in server_config.toml|no
no-database|no database with the name|the database was renamed or deleted in PostgreSQL. Bring it back there under the same name|yes
no-rights|no right to use the database|Check pg_username and pg_database under [database] in server_config.toml
cannot-change|no right to change the tables|Check pg_username under [database] in server_config.toml
other-database|not the database from before the update|they must be as before the update|yes
LINES
    # Many wrong starts in a row are never a failure of the version.
    on_trial yes
    plan 'echo wrong-login >update/trial/refused; exit 1' 'echo wrong-login >update/trial/refused; exit 1' 'echo wrong-login >update/trial/refused; exit 1' 'exit 1' 'proven; stop'
    run_later; run_later; run_later; run_later
    is "three wrong starts, one failure: it still has a try" "$(runs) $(messages) $(cat "$S/data/updates/blocked" 2>/dev/null)" "41 41 41 41 41 1 "
    # The database is away first, and then its password is wrong.
    on_trial
    plan 'echo unreachable >update/trial/refused; exit 1' 'echo wrong-login >update/trial/refused; exit 1' stop
    run
    is "away, then a wrong password: two messages, then off" "$(runs) $(messages)" "41 41 2"
    # A version from before knows only one word for both. Then it goes on trying, as before.
    new_server
    plan 'echo unreachable >update/refused; exit 1' 'echo unreachable >update/refused; exit 1' 'echo unreachable >update/refused; exit 1' stop
    run
    is "an older version" "$(runs) $(messages)" "40 40 40 40 1"
    new_server
    echo PING=123456789012345678 >"$S/update/settings"
    plan 'echo wrong-login >update/refused; exit 1' stop
    run
    yes "the role is pinged" told '<@&123456789012345678>'
}

test_hang_at_start() {
    on_trial
    plan 'hang' 'hang'
    SPEED=1000 run
    is "both tries end" "$(runs)" "41 41"
    is "10 minutes, 30 minutes, each time, and off" "$(grep -c 'more than 10 minutes' "$TEST/discord") $(grep -c 'after 30 minutes' "$TEST/discord") $(messages)" "2 2 5"
}

test_hang_with_database_steps() {
    on_trial
    plan '/bin/sleep 0.2; : >update/trial/migrating; hang' stop
    SPEED=2500 run
    is "2 hours" "$(grep -c 'after 120 minutes' "$TEST/discord") $(grep -c 'after 30' "$TEST/discord")" "1 0"
}

test_long_database_steps() { # the steps take longer than 30 minutes, and then the game still has to load
    on_trial
    : >"$TEST/sleeps"
    plan ': >update/trial/migrating; until (($(grep -cx 5 "$TEST/sleeps") > 400)); do /bin/sleep 0.05; done; proven; stop'
    SPEED=1000 run
    yes "it took longer than 30 minutes" test "$(grep -cx 5 "$TEST/sleeps")" -gt 400
    is "it is left alone" "$(runs) $(grep -c 'The server ends this try' "$TEST/discord")" "41 0"
    no "and has proved itself" test -e "$S/update/trial/not-proven"
}

test_hang_at_end() {
    on_trial
    order 41 no
    rm "$S/update/leaving" "$S/update/ready"
    version 42
    order 42 no
    mv "$S/update/ready" "$S/later"; rm "$S/update/leaving"
    plan 'proven; mv later update/ready; echo "update graveshift-42" >update/leaving; hang' stop
    run
    is "the update goes on after 3 minutes" "$(current) $(runs) $(messages)" "graveshift-42 41 42 0"
    on_trial
    plan 'up; echo "update graveshift-42" >update/leaving; trap "exit 0" INT; while :; do /bin/sleep 0.1; done' stop
    run
    is "a second SIGINT is enough" "$(runs)" "41 41"
}

test_second_order_during_trial() {
    on_trial yes
    version 42
    cp "$S/update/trial/info" "$TEST/first"
    order 42 yes 20270104-201500
    plan stop
    run
    is "installed" "$(current) $(copies)" "graveshift-42 2"
    is "the way back leads to the last proven version" "$(info PREVIOUS) $(info COPY)" "graveshift-40 data/database-copies/20270103-201500_before_graveshift-41.sql.gz"
    is "with its checksum" "$(info COPY_SHA256)" "$(sed -n 's/^COPY_SHA256=//p' "$TEST/first")"
    on_trial no
    version 42
    order 42 yes 20270104-201500
    plan stop
    run
    is "the first had no copy: the new one is right" "$(info PREVIOUS) $(info COPY)" "graveshift-40 data/database-copies/20270104-201500_before_graveshift-42.sql.gz"
    on_trial yes
    rm "$S/update/trial/not-proven"
    version 42
    order 42 no
    run
    is "after a proven one" "$(info PREVIOUS) $(info COPY) $(last DATABASE_FROM)" "graveshift-41 none graveshift-41"
}

# --- Messages ----------------------------------------------------------------------------------------------------------------------

test_discord() {
    local address status
    on_trial
    plan 'exit 1' 'exit 1'
    echo 503 >"$TEST/discord-status"
    (until (($(grep -cx 300 "$TEST/sleeps") >= 2)); do sleep 0.1; done; echo 204 >"$TEST/discord-status") &
    SPEED=1000 run
    is "refusing: the script stays until the message is out" "$(messages)" 1
    is "every minute, then every 5" "$(grep -cx 60 "$TEST/sleeps") $(($(grep -cx 300 "$TEST/sleeps") >= 2))" "10 1"

    on_trial
    plan 'exit 1' 'exit 1'
    echo 500 >"$TEST/discord-status"
    HOME=$S PATH=$HERE/stand-ins:$PATH SPEED=20 python3 -I "$HERE/terminal.py" "$TEST/console" 'does not answer' '\x03' -- bash "$S/start.sh"
    is "Stop ends the waiting" "$? $(messages)" "0 0"
    echo 204 >"$TEST/discord-status"
    run
    is "the message comes at the next start" "$(messages)" 1

    for status in 401 404; do
        on_trial
        plan 'exit 1' 'exit 1'
        echo "$status" >"$TEST/discord-status"
        run
        is "$status: one try, then off" "$(wc -l <"$TEST/discord-refused")" 1
        yes "$status: the console says so" said "does not exist any more"
        always
    done
    for address in https://ptb.discord.com/api/webhooks/1/$NAME https://canary.discord.com/api/v10/webhooks/1/$NAME https://discordapp.com/api/webhooks/1/$NAME; do
        on_trial
        printf ' %s \r\n' "$address" >"$S/update/webhook"
        plan 'exit 1' 'exit 1'
        run
        is "$address" "$(messages)" 1
    done
    for address in "http://discord.com/api/webhooks/1/$NAME" "https://discord.com.evil/api/webhooks/1/$NAME" "https://discord.com/api/webhooks/1/$NAME\" -o x" '' \
        "https://github.com/api/webhooks/1/$NAME"; do
        on_trial
        printf '%s' "$address" >"$S/update/webhook"
        plan 'exit 1' 'exit 1'
        run
        is "not an address of Discord <$address>" "$(messages)" 0
        yes "the console says so" said "No message was sent"
    done
    on_trial
    echo PING=123456789012345678 >"$S/update/settings"
    plan 'exit 1' 'exit 1'
    run
    is "the message is valid, and pings one role" "$(sed 's/^[^ ]* //' "$TEST/discord" | python3 -I -c '
import json, sys
m = json.load(sys.stdin)
print(m["content"][:24], m["allowed_mentions"])')" "<@&123456789012345678> * {'parse': [], 'roles': ['123456789012345678']}"
}

test_discord_silent() {
    new_server
    order 41 yes
    echo refuse >"$S/dump-mode"
    echo silent >"$TEST/discord-status"
    plan stop
    run
    is "news do not keep the server off" "$(runs)" 40
}

# --- Disk --------------------------------------------------------------------------------------------------------------------------

test_disk_flush_fails() {
    new_server
    order 41 yes
    plan stop
    SYNC_FAILS=versions run
    is "the name was written although the flush failed: that counts" "$(current) $(runs) $(messages)" "graveshift-41 41 0"
    is "with its marks" "$(info VERSION)" graveshift-41
    no_order "after it"
}

test_disk_full() {
    new_server
    if ! mount -t tmpfs -o size=1200k tmpfs "$S" 2>/dev/null; then skip "a small disk needs root"; return; fi
    local small=$S
    mkdir -p "$S/data/database-copies" "$S/update"
    cp "$SCRIPTS/start.sh" "$S/"
    version 40; version 41
    echo graveshift-40 >"$S/versions/current.txt"
    printf '[database]\npg_database = "ss14"\n' >"$S/server_config.toml"
    echo "https://discord.com/api/webhooks/1/$NAME" >"$S/update/webhook"
    order 41 no
    plan stop stop stop
    head -c 5000000 /dev/zero >"$S/data/replay" 2>/dev/null
    run
    is "update on a full disk: not installed" "$(current) $(runs)" "graveshift-40 40"
    yes "told" told "disk is full"
    is "no half marks" "$(ls "$S/update" | grep -c new)" 0
    rm "$S/data/replay"
    order 41 no
    plan stop
    run
    head -c 5000000 /dev/zero >"$S/data/replay" 2>/dev/null
    plan 'proven; exit 0' 'exit 0' 'stop'
    run; run; run
    is "a healthy version stays healthy on a full disk" "$(runs) $(messages)" "41 41 41 1"
    always
    umount -l "$small"
}

# --- Killed at every step ----------------------------------------------------------------------------------------------------------

# killed WHEN PREPARE CHECK: kills the script before or after its n-th file operation, for every n, and starts it again.
killed() {
    local n=0 before=$FAILED where
    while ((++n < 200)); do
        "$2"
        KILL_AT=$n KILL_WHEN=$1 run
        [[ -e $TEST/killed ]] || break
        where="$1 step $n ($(sed "s|$S/||g" "$TEST/killed" | cut -c 1-80))"
        yes "$where: the name is one of the two" grep -qxE 'graveshift-(40|41)' "$S/versions/current.txt"
        run_later
        "$3" "$where"
        ((FAILED > before + 5)) && break
    done
    ((n > 8)) && passed || failed "only $n steps"
    printf '  %s: killed %s each of %s steps\n' "$NAME" "$1" "$((n - 1))"
}

ready_to_install() { new_server; order 41 yes; plan stop stop; }
ready_without_copy() { new_server; order 41 no; plan stop stop; }
is_installed() {
    is "$1" "$(current) $(tail -n 1 "$S/runs") $(info VERSION) $(info PREVIOUS) $(info CHANGED) $(last VERSION) $(messages)" \
        "graveshift-41 graveshift-41 graveshift-41 graveshift-40 ${CHANGED:-yes} graveshift-41 0"
    # Cut off between the copy and the switch: the next start makes one more.
    [[ ${CHANGED:-yes} == no ]] || is "$1: a good copy" "$(($(copies) <= 2)) $(sha <"$S/$(info COPY)")" "1 $(info COPY_SHA256)"
    no_order "$1"
    no "$1: no result of a failure" test -e "$S/update/result"
    yes "$1: tries left" test -e "$S/update/trial/try2" -a -e "$S/update/trial/not-proven"
}

test_killed_install_before() { killed before ready_to_install is_installed; }
test_killed_install_after() { killed after ready_to_install is_installed; }
test_killed_install_no_copy() { CHANGED=no; killed after ready_without_copy is_installed; unset CHANGED; }

ready_to_refuse() { new_server; order 41 yes 20270103-201500 SHA256=abc; plan stop stop; }
is_refused() {
    is "$1" "$(current) $(tail -n 1 "$S/runs")" "graveshift-40 graveshift-40"
    no_order "$1"
}
test_killed_refusal() { killed before ready_to_refuse is_refused; killed after ready_to_refuse is_refused; }

second_during_trial() { on_trial yes; version 42; order 42 no; plan stop stop; }
test_killed_second_order() {
    local n=0
    while ((++n < 200)); do
        second_during_trial
        KILL_AT=$n KILL_WHEN=after run
        [[ -e $TEST/killed ]] || break
        run_later
        is "step $n" "$(current) $(info VERSION) $(info PREVIOUS) $(info COPY)" \
            "graveshift-42 graveshift-42 graveshift-40 data/database-copies/20270103-201500_before_graveshift-41.sql.gz"
        no_order "step $n"
    done
    printf '  %s: killed after each of %s steps\n' "$NAME" "$((n - 1))"
}

back_without_copy() { on_trial no; : >"$S/update/go-back"; plan stop stop; }
is_back() {
    is "$1" "$(current) $(tail -n 1 "$S/runs") $(result RESULT) $(result VERSION)" "graveshift-40 graveshift-40 taken-back graveshift-41"
    no "$1: request used up" test -e "$S/update/go-back"
    yes "$1: blocked" grep '^graveshift-41 taken-back' "$S/data/updates/blocked"
}
test_killed_going_back() { killed before back_without_copy is_back; killed after back_without_copy is_back; }

test_killed_then_go_back() { # the installation is cut off, and the next thing the owner does is to ask for going back
    local n=0 switched=0
    while ((++n < 200)); do
        ready_without_copy
        KILL_AT=$n KILL_WHEN=after run
        [[ -e $TEST/killed ]] || break
        [[ $(current) == graveshift-41 ]] || continue
        : >"$S/update/go-back"
        run_later
        is "step $n" "$(current) $(tail -n 1 "$S/runs") $(result RESULT)" "graveshift-40 graveshift-40 taken-back"
        no_order "step $n"
        ((++switched))
    done
    is "there were such steps" "$((switched > 3))" 1
}

test_killed_trial() {
    local n=0 when=before
    while ((++n < 200)); do
        on_trial no
        plan 'exit 1' 'exit 1' 'exit 1' 'exit 1'
        [[ $when == before ]] && when=after || when=before
        KILL_AT=$n KILL_WHEN=$when run
        [[ -e $TEST/killed ]] || break
        run_later
        run_later
        is "$when step $n: two runs at most, then off" "$(($(wc -l <"$S/runs") <= 2)) $(cd "$S/update/trial" && ls | grep -c try)" "1 0"
        yes "$when step $n: told" test "$(messages)" -ge 1 -a "$(messages)" -le 2
        yes "$when step $n: blocked" grep '^graveshift-41 failed' "$S/data/updates/blocked"
    done
    printf '  %s: killed at %s steps\n' "$NAME" "$((n - 1))"
}

test_killed_renewal() {
    local n=0 new day
    on_trial yes
    new=$S/versions/graveshift-41/start.sh
    sed -i 's/^SCRIPT_VERSION=.*/SCRIPT_VERSION=99/' "$new"
    rm "$S/update/trial/not-proven"
    for day in 1 2 3 4; do echo x >"$S/data/database-copies/2026010$day-000000_before_graveshift-3$day.sql.gz"; done
    cp -a "$S" "$TEST/before"
    while ((++n < 200)); do
        rm -r "${S:?}"
        cp -a "$TEST/before" "$S"
        plan stop stop
        KILL_AT=$n KILL_WHEN=after run
        [[ -e $TEST/killed ]] || break
        yes "step $n: the start script is whole" cmp -s "$S/start.sh" "$(grep -q '^SCRIPT_VERSION=99' "$S/start.sh" && echo "$new" || echo "$SCRIPTS/start.sh")"
        run_later
        yes "step $n: then the new one" cmp "$S/start.sh" "$new"
        is "step $n: the copy of the update, nothing else that old" "$(copies) $(last PROVEN)" "1 yes"
        yes "step $n: the way back" test -e "$S/$(info COPY)"
    done
    printf '  %s: killed after each of %s steps\n' "$NAME" "$((n - 1))"
}

test_killed_egg() {
    local n=0
    new_server
    egg_release 45
    echo mine >"$S/data/file"
    printf '#!/bin/bash\n' >"$S/Robust.Server"; chmod +x "$S/Robust.Server"
    cp -a "$S" "$TEST/before"
    while ((++n < 200)); do
        rm -r "${S:?}"
        cp -a "$TEST/before" "$S"
        KILL_AT=$n KILL_WHEN=after egg graveshift-45
        [[ -e $TEST/killed ]] || break
        is "step $n: the old start command finds something" "$(test -x "$S/Robust.Server" && echo yes)" yes
        yes "step $n: a whole version is in use" test -e "$S/$(sed 's|^|versions/|' "$S/versions/current.txt")/.verified"
        cp "$HERE/fake-game.sh" "$S/versions/$(current)/Robust.Server"
        plan stop
        run
        is "step $n: the server still starts" "$(runs | wc -w) $(messages)" "1 0"
        is "step $n: config and data" "$(cmp "$S/server_config.toml" "$TEST/before/server_config.toml" && cat "$S/data/file")" mine
        egg graveshift-45
        is "step $n: Reinstall again repairs it" "$RESULT $(current) $(cat "$S/versions/graveshift-45/.verified") $(find "$S" -maxdepth 1 -name '.g*')" "0 graveshift-45 $SUM "
    done
    printf '  %s: killed after each of %s steps\n' "$NAME" "$((n - 1))"
}

# --- Going back --------------------------------------------------------------------------------------------------------------------

test_back_refused() {
    local case
    while IFS= read -r case; do
        on_trial yes
        : >"$S/update/go-back.txt"
        plan stop stop
        (cd "$S" && eval "$case")
        run
        is "<$case>: nothing changes" "$(runs) $(messages)" " 0"
        yes "<$case>: how to go on" said "delete update/go-back"
        run
        yes "<$case>: the panel's own second start" said "by itself"
        always
    done <<'LINES'
rm -r versions/graveshift-40
rm versions/graveshift-40/.verified
rm data/database-copies/*
echo x >>data/database-copies/20270103-201500_before_graveshift-41.sql.gz
sed -i s/^PREVIOUS=.*/PREVIOUS=..\\/x/ update/trial/info
sed -i s/^COPY=.*/COPY=\\/etc\\/passwd/ update/trial/info
rm update/trial/info
rm update/trial/db
LINES
    rm "$S/update/go-back.txt"
    run_later
    is "without the request the server starts as before" "$(current) $(runs)" "graveshift-41 41"
}

test_back_and_stays() {
    on_trial no
    : >"$S/update/go-back"
    plan 'exit 0' 'exit 0' 'stop'
    run; run; run
    is "nothing is installed by itself afterwards" "$(current) $(runs)" "graveshift-40 40 40 40"
    no "staff on Discord are not stopped: the database is the same" test -e "$S/data/clerk-stopped"
    is "summary" "$(last VERSION) $(last PROVEN)" "graveshift-40 yes"
    : >"$S/update/go-back"
    plan stop
    run
    is "a second request does nothing" "$(current) $(runs)" "graveshift-40 40"
}

# --- Stop while the script itself is busy ------------------------------------------------------------------------------------------

# stopped PREPARE CHECK WHEN FIRST: Stop before or after every third step of the script (or every STRIDE), beginning with step FIRST.
# The programs that only read count too. After it no game may start and nobody may be told anything. Then somebody presses Start.
stopped() {
    local n=$4 before=$FAILED where
    while ((n < 2000)); do
        "$1"
        : >"$TEST/discord"
        KILL_SIGNAL=INT KILL_AT=$n KILL_WHEN=$3 run
        [[ -e $TEST/killed && ! -e $TEST/killed-late ]] || break
        where="Stop $3 step $n ($(sed "s|$S/||g" "$TEST/killed" | head -n 1 | cut -c 1-80))"
        is "$where: no game, no message, no mark" "$(runs)$(cat "$TEST/discord")$(ls "$S/update/off" 2>/dev/null)" ""
        run
        "$2" "$where"
        ((n += ${STRIDE:-3}))
        ((FAILED > before + 5)) && break
    done
    ((n > 20)) && passed || failed "only $n steps"
    printf '  %s: Stop %s steps %s, %s and so on up to %s\n' "$NAME" "$3" "$4" "$(($4 + ${STRIDE:-3}))" "$n"
}

is_wholly_installed() { is_installed "$1"; is "$1: the rest" "$(info DATABASE | wc -c) $(last PREVIOUS) $(last DATABASE_FROM)" "65 graveshift-40 graveshift-41"; }
for n in 1 2 3 4 5 6; do # in pieces, so that none takes long
    eval "test_stopped_install_before_$n() { STRIDE=6 stopped ready_to_install is_wholly_installed before $n; }
        test_stopped_install_after_$n() { STRIDE=6 stopped ready_to_install is_wholly_installed after $n; }"
done

second_with_copy() { on_trial yes; version 42; order 42 no; plan stop stop; }
is_second() {
    is "$1" "$(current) $(tail -n 1 "$S/runs") $(info VERSION) $(info PREVIOUS) $(info COPY) $(last VERSION) $(last DATABASE_FROM) $(messages)" \
        "graveshift-42 graveshift-42 graveshift-42 graveshift-40 data/database-copies/20270103-201500_before_graveshift-41.sql.gz graveshift-42 graveshift-41 0"
    no_order "$1"
}
test_stopped_second_1() { stopped second_with_copy is_second before 1; stopped second_with_copy is_second after 1; }
test_stopped_second_2() { stopped second_with_copy is_second before 2; stopped second_with_copy is_second after 2; }
test_stopped_second_3() { stopped second_with_copy is_second before 3; stopped second_with_copy is_second after 3; }

is_wholly_back() { is_back "$1"; is "$1: the rest" "$(last VERSION) $(last PREVIOUS) $(last PROVEN) $(messages)" "graveshift-40 none yes 0"; }
test_stopped_back_1() { stopped back_without_copy is_wholly_back before 1; stopped back_without_copy is_wholly_back after 1; }
test_stopped_back_2() { stopped back_without_copy is_wholly_back before 2; stopped back_without_copy is_wholly_back after 2; }
test_stopped_back_3() { stopped back_without_copy is_wholly_back before 3; stopped back_without_copy is_wholly_back after 3; }

one_try_left() { on_trial no; rm "$S/update/trial/try1"; plan stop stop; }
still_one_try() { is "$1: the try was given back, nothing is blocked" "$(runs) $(messages) $(cat "$S/data/updates/blocked" 2>/dev/null)" "41 0 "; }
test_stopped_trial() { local n; for n in 1 2 3; do stopped one_try_left still_one_try before "$n"; stopped one_try_left still_one_try after "$n"; done; }

normal_after_trial() { on_trial yes; rm "$S/update/trial/not-proven"; plan stop stop; }
summary_is_whole() {
    is "$1" "$(runs) $(messages) $(last VERSION) $(last PREVIOUS) $(last COPY) $(last DATABASE_FROM) $(last PROVEN)" \
        "41 0 graveshift-41 graveshift-40 data/database-copies/20270103-201500_before_graveshift-41.sql.gz graveshift-41 yes"
}
test_stopped_normal() { local n; for n in 1 2 3; do stopped normal_after_trial summary_is_whole before "$n"; stopped normal_after_trial summary_is_whole after "$n"; done; }

real_stopped() { # FIRST: Stop before every 67th step (or every STRIDE) of going back with a real database
    local n=$1
    real_update || return
    cp -a "$S" "$TEST/after-update"
    while ((n < 2000)); do
        rm -rf "${S:?}"; cp -a "$TEST/after-update" "$S"
        sql postgres "drop database if exists \"$BACK\"" >/dev/null
        : >"$S/update/go-back"
        plan stop stop
        KILL_SIGNAL=INT KILL_AT=$n KILL_WHEN=before run
        [[ -e $TEST/killed && ! -e $TEST/killed-late ]] || break
        is "step $n: no game" "$(runs)" ""
        run
        is "step $n" "$(current) $(tail -n 1 "$S/runs") $(state "$BACK") $(result RESULT) $(grep -c "$BACK" "$S/server_config.toml") $(messages)" \
            "graveshift-40 graveshift-40 6|2|3000|1 taken-back 1 0"
        is "step $n: the list is whole" "$(grep -cE '^back .*(Dismissed later|lifted later)|^lost .*(New one|banned after)' "$S"/data/database-copies/*going-back.txt)" 4
        ((n += ${STRIDE:-67}))
    done
    printf '  %s: %s steps\n' "$NAME" "$n"
}
for n in 1 8 15 22 29 36 43 50 57 64; do eval "test_real_stopped_back_$n() { real_stopped $n; }"; done

test_impatient_restart() { # Stop while a version is still starting; it does not end in time, so the panel kills everything
    local n try
    for try in 'both' 'the last'; do
        on_trial
        [[ $try == both ]] || rm "$S/update/trial/try1"
        for n in 1 2 3; do
            plan "trap '' INT; : >started; while :; do /bin/sleep 0.1; done"
            rm -f "$S/started"
            { run & } 2>/dev/null
            for _ in {1..200}; do [[ -e $S/started ]] && break; sleep 0.05; done
            sleep 0.2
            kill -s INT -- "-$(cat "$TEST/group")"
            sleep 0.3
            kill -s KILL -- "-$(cat "$TEST/group")"
            wait %+ 2>/dev/null
        done
        plan stop
        run
        is "$try tries left: Stop is never a failure" "$(runs) $(messages)" "41 0"
    done
    plan 'exit 1' 'exit 1'
    run
    is "and gives no try as a present" "$(runs) $(messages)" "41 1"
}

# --- What people do in the panel ---------------------------------------------------------------------------------------------------

test_folder_instead_of_file() { # the panel has a button for folders right beside the one for files
    on_trial
    mkdir "$S/update/try-again"
    plan 'exit 1' 'exit 1' 'exit 1' 'exit 1' 'exit 1'
    run
    is "try-again: two tries, not more" "$(runs) $(messages)" "41 41 1"
    on_trial
    mkdir -p "$S/update/go-back/New folder"
    plan stop stop
    run
    is "go-back: used up" "$(current) $(ls -d "$S"/update/go-back* 2>/dev/null)" "graveshift-40 "
    version 42
    order 42 no
    run
    is "a later update works" "$(current)" graveshift-42
}

test_try_again_fails_too() {
    on_trial
    plan 'up; exit 1' 'up; exit 1' 'up; exit 1' 'up; exit 1'
    run
    : >"$S/update/try-again"
    run_later
    is "the same failure within an hour is told once more" "$(runs) $(messages)" "41 41 41 41 2"
}

test_panel_variables() { # the panel puts every variable of the egg into the environment
    new_server
    order 41 yes
    plan stop
    DB_NAME=wrong OTHER_DATABASE=wrong COPY=wrong CUR=wrong STOPPED=1 PGDATABASE=wrong PGHOSTADDR=127.0.0.9 PGSERVICE=wrong PGOPTIONS='-c x=1' PGSSLROOTCERT=/wrong run
    rm "$S/environment"                                                     # the game gets what the panel has set, that is right
    is "the right database is copied" "$(current) $(grep '^SERVER' "$S/dump-arguments")" "graveshift-41 SERVER ss14user@db.internal:5439/ss14"
    is "nothing of the panel's reaches PostgreSQL" "$(paste -s -d ' ' "$S/dump-variables")" "PGCONNECT_TIMEOUT PGDATABASE PGHOST PGPASSWORD PGPORT PGSSLMODE PGUSER"
}

test_presets() {
    local from to
    new_server
    from=$S/versions/graveshift-40/Resources/ConfigPresets to=$S/versions/graveshift-41/Resources/ConfigPresets
    mkdir -p "$from/My Own"
    echo a >"$from/My Own/one two.toml"
    echo secret >"$TEST/elsewhere"
    ln -s "$TEST/elsewhere" "$from/link.toml"
    order 41 no
    plan stop
    run
    is "in a subfolder; links do not come along" "$(cd "$to" && find . -type f -o -type l | sort | paste -s -d ' ')" "./My Own/one two.toml ./ours.toml"
}

test_cut_off_again_and_again() {
    on_trial
    plan 'up; power_cut' 'up; power_cut' 'up; power_cut' 'up; power_cut' 'up; power_cut' 'up; power_cut' 'up; power_cut' stop
    run; run; run; run; run
    is "4 times: nothing" "$(messages)" 0
    run; run; run
    is "5 times in a row: one message, and it still runs" "$(wc -l <"$S/runs") $(messages)" "8 1"
    yes "it says so" told "too little memory"
}

# --- Copies ------------------------------------------------------------------------------------------------------------------------

test_copy_never_replaces_another() { # an old order came back with a restored backup of the panel, and the copy from then is still there
    local good mode
    for mode in works refuse; do
        on_trial yes
        good=$(info COPY_SHA256)
        echo graveshift-40 >"$S/versions/current.txt"
        rm -r "$S/update/trial"
        order 41 yes
        sed -i 's/20260101000000_One/20270101000000_New/' "$S/versions/graveshift-40/Tools/postgres/$MAJOR/pg_dump"
        echo "$mode" >"$S/dump-mode"
        plan stop
        run
        is "$mode: result" "$(current) $(copies)" "$([[ $mode == works ]] && echo graveshift-41 2 || echo graveshift-40 1)"
        is "$mode: the good copy is untouched" "$(sha <"$S/data/database-copies/20270103-201500_before_graveshift-41.sql.gz")" "$good"
    done
}

old_copy() { echo x >"$S/data/database-copies/$(date -d "-$1 days" +%Y%m%d)-000000_before_graveshift-$2.sql.gz"; }

test_copies_by_age() {
    new_server
    old_copy 300 30; old_copy 200 31; old_copy 100 32
    plan stop stop stop
    run
    is "after a Reinstall: only the newest" "$(copies) $(ls "$S/data/database-copies" | grep -c graveshift-32)" "1 1"
    on_trial no
    old_copy 300 30; old_copy 100 31; old_copy 10 32
    : >"$S/update/go-back"
    plan stop stop
    run
    is "after going back" "$(copies)" 1
    old_copy 100 31
    touch -d '-95 days' "$S/data/database-copies/20260101-000000_going-back.txt" "$S/update/db-error.log"
    touch "$S/data/database-copies/20260102-000000_going-back.txt"
    run
    is "lists with players' data go too" "$(cd "$S/data/database-copies" && ls | grep -c 'going-back') $(copies) $(ls "$S/update/db-error.log" 2>/dev/null)" "1 1 "
}

# --- Going back, special cases -----------------------------------------------------------------------------------------------------

test_real_back_after_hand_edit() { # the owner wrote the old name into current.txt himself, and only then asks for going back
    real_update || return
    echo graveshift-40 >"$S/versions/current.txt"
    plan 'echo newer-database >update/refused; exit 0' stop
    run
    : >"$S/update/go-back"
    run_later
    is "the database is restored" "$(current) $(state "$BACK") $(grep -c "$BACK" "$S/server_config.toml") $(last DATABASE_FROM)" "graveshift-40 6|2|3000|1 1 graveshift-40"
    is "the password from the update is gone" "$(ls "$S"/update/trial/db "$S"/update/db 2>/dev/null)" ""
    sql "$BACK" "insert into \"__EFMigrationsHistory\" values ('later', '10')" >/dev/null
    : >"$S/update/go-back"
    plan stop
    run
    is "a second request does nothing" "$(current) $(runs) $(ls "$S"/update/go-back 2>/dev/null)" "graveshift-40 40 "
    yes "and says so" said "was already taken back"
    echo graveshift-41 >"$S/versions/current.txt"
    : >"$S/update/go-back"
    plan stop
    run
    is "a second time from the new version: not possible" "$(current) $(runs)" "graveshift-41 "
    yes "with the reason" said "works only once"
}

test_real_back_cannot_switch() {
    real_update || return
    mkdir "$S/versions/current.txt.tmp"
    : >"$S/update/go-back"
    plan stop stop
    run
    is "current.txt cannot be written: really not changed" "$(current) $(runs) $(grep -c "\"$LIVE\"" "$S/server_config.toml")" "graveshift-41  1"
    yes "it says so" said "The server was not changed"
    rmdir "$S/versions/current.txt.tmp"
    mkdir "$S/server_config.toml.tmp"
    run_later
    is "the config cannot be written: really not changed" "$(current) $(runs) $(grep -c "\"$LIVE\"" "$S/server_config.toml")" "graveshift-41  1"
    rm -r "$S/server_config.toml.tmp"
    # A power cut between the two, and then the database is away.
    echo graveshift-40 >"$S/versions/current.txt"
    sed -i.good 's/^PORT=.*/PORT=1/' "$S/update/trial/db"
    run_later
    yes "half done: the request must stay" said "Going back is not finished yet"
    mv "$S/update/trial/db.good" "$S/update/trial/db"
    run_later
    is "then it goes on" "$(current) $(state "$BACK") $(runs)" "graveshift-40 6|2|3000|1 40"
}

real_killed_after() { real_killed after "$1"; }
test_real_killed_back_3() { real_killed_after 1; }
test_real_killed_back_4() { real_killed_after 2; }

# A PostgreSQL of its own, which wants a password and can encrypt.
strict_postgres() {
    local programs user=postgres
    programs=$(ls -d /usr/lib/postgresql/*/bin 2>/dev/null | tail -n 1)
    if [[ ! -x $programs/initdb ]] || ! id "$user" >/dev/null 2>&1 || ((EUID != 0)); then skip "needs initdb, the user postgres and root"; return 1; fi
    STRICT=$(mktemp -d /tmp/update-tests-postgres.XXXXXX)
    printf '%s\n' "$PASSWORD" >"$STRICT/password"
    openssl req -x509 -newkey rsa:2048 -nodes -days 2 -subj /CN=localhost -addext subjectAltName=DNS:localhost -keyout "$STRICT/key" -out "$STRICT/certificate" 2>/dev/null
    chown -R "$user" "$STRICT"; chmod 600 "$STRICT/key"
    STRICT_PORT=$((20000 + RANDOM % 20000))
    setpriv --reuid="$user" --regid="$user" --clear-groups "$programs/initdb" -D "$STRICT/data" -U "$user" -A scram-sha-256 --pwfile="$STRICT/password" -E UTF8 >/dev/null 2>&1 &&
        setpriv --reuid="$user" --regid="$user" --clear-groups "$programs/pg_ctl" -D "$STRICT/data" -s -w -l "$STRICT/log" \
            -o "-p $STRICT_PORT -c listen_addresses=localhost -c unix_socket_directories= -c ssl=on -c ssl_key_file=$STRICT/key -c ssl_cert_file=$STRICT/certificate" start && return 0
    failed "a PostgreSQL with password and encryption did not start"
    return 1
}

test_real_password_and_encryption() {
    local save="$PG_HOST:$PG_PORT:$PG_USER:$PG_PASSWORD"
    strict_postgres || return
    PG_HOST=localhost PG_PORT=$STRICT_PORT PG_USER=postgres PG_PASSWORD=$PASSWORD
    if real_postgres; then
        real_order 41 yes
        printf '%s\n' SSLMODE=verify-full "SSLROOTCERT=$STRICT/certificate" >>"$S/update/db"
        plan stop
        run
        is "password with special signs, checked encryption" "$(current) $(copies)" "graveshift-41 1"
        sql "$LIVE" "insert into \"__EFMigrationsHistory\" values ('20270101000000_New', '10')" >/dev/null
        : >"$S/update/go-back"
        plan stop
        run
        is "going back" "$(current) $(state "${LIVE}_20270103_201500")" "graveshift-40 6|2|3000|1"
        always

        new_server; real_programs 40
        real_order 41 yes
        sed -i 's/^PASSWORD=.*/PASSWORD=wrong/' "$S/update/db"
        plan stop stop
        run
        is "wrong password" "$(current) $(result WHY)" "graveshift-40 copy"
        real_order 41 yes
        printf '%s\n' SSLMODE=verify-full "SSLROOTCERT=$TEST_ROOT/certificate.pem" >>"$S/update/db"
        run
        is "somebody else's certificate" "$(current) $(result WHY)" "graveshift-40 copy"
    fi
    IFS=: read -r PG_HOST PG_PORT PG_USER PG_PASSWORD <<<"$save"
    stop_strict_postgres
}

stop_strict_postgres() {
    [[ $STRICT ]] || return
    [[ -e $STRICT/data/postmaster.pid ]] && kill -s QUIT "$(head -n 1 "$STRICT/data/postmaster.pid")" 2>/dev/null
    sleep 0.5
    rm -rf "${STRICT:?}"
    STRICT=''
}

# --- With a real PostgreSQL --------------------------------------------------------------------------------------------------------

real_postgres() { # a server whose database is real, on trial after an update with a real copy. Returns 1 if there is none
    USED_POSTGRES=1
    LIVE=${PREFIX}_$((++DATABASES))
    if ! command -v pg_dump >/dev/null || ! MAJOR=$(sql postgres "select current_setting('server_version_num')::int / 10000"); then
        USED_POSTGRES='' MAJOR=16
        skip "no PostgreSQL"
        return 1
    fi
    if [[ $TEST_PROGRAMS && ! -x $TEST_PROGRAMS/$MAJOR/pg_dump ]]; then failed "no programs for PostgreSQL $MAJOR in $TEST_PROGRAMS"; return 1; fi
    sql postgres "create database \"$LIVE\"" >/dev/null
    sql "$LIVE" "
        create table \"__EFMigrationsHistory\" (\"MigrationId\" text primary key, \"ProductVersion\" text);
        insert into \"__EFMigrationsHistory\" values ('20260101000000_One', '10'), ('20260102000000_Two', '10');
        create table admin (user_id uuid primary key, title text);
        insert into admin values ('00000000-0000-0000-0000-000000000001', 'Dismissed later');
        create table ban (ban_id serial primary key, reason text, address inet, data jsonb, hwid bytea);
        insert into ban (reason, address) values ('lifted later', '10.0.0.1');
        create table rmc_linked_accounts (player_id uuid primary key, discord_id numeric(20,0));
        create table admin_log (id int primary key, message text);
        insert into admin_log select n, md5(n::text) || E'\n\\\\.\nCREATE TABLE x\n-- PostgreSQL database dump complete' from generate_series(1, 3000) n;
        create table uploads (path text primary key);
        insert into uploads values ('CREATE TABLE x'), ('-- PostgreSQL database dump complete'), ('COPY x FROM stdin;');
        create function tell_ban() returns trigger language plpgsql as \$\$ begin perform pg_notify('ban', new.ban_id::text); return new; end \$\$;
        create trigger on_ban after insert on ban for each row execute function tell_ban();" >/dev/null
    new_server
    real_programs 40; real_programs 41
    sed -i "s/\"ss14\"/\"$LIVE\"/" "$S/server_config.toml"
}

real_programs() {
    local name program library='unset LD_LIBRARY_PATH' folder=$S/versions/graveshift-$1/Tools/postgres/$MAJOR
    mkdir -p "$folder"
    # Those of a release stay in the server's folder, with the library that start.sh names.
    [[ $TEST_PROGRAMS ]] && cp "$TEST_PROGRAMS/$MAJOR/libpq.so.5" "$folder/" && library=:
    for name in pg_dump psql; do
        program=$(command -v "$name")
        if [[ $TEST_PROGRAMS ]]; then program=$folder/$name.shipped; cp "$TEST_PROGRAMS/$MAJOR/$name" "$program"; fi
        # shorter waiting for a locked table; the rest as in the script
        printf '#!/bin/bash\n%s\nfor a; do [[ $a == --lock-wait-timeout=60s ]] && a=--lock-wait-timeout=1s; set -- "$@" "$a"; shift; done\nexec %q "$@"\n' \
            "$library" "$program" >"$folder/$name"
        chmod +x "$folder/$name"
        if [[ $TEST_PROGRAMS ]]; then LD_LIBRARY_PATH=$folder "$program" --version >>"$TEST/programs"; fi
    done
}

real_order() { order "$@"; connection "$LIVE" "${ROLE:-$PG_USER}" "${ROLE:+secret}${ROLE:-$PG_PASSWORD}"; }

real_update() { # the update, then everything that is different afterwards
    real_postgres || return 1
    real_order 41 yes
    plan stop
    run
    sql "$LIVE" "insert into \"__EFMigrationsHistory\" values ('20270101000000_New', '10'); create table new_table (a int);
        delete from admin; insert into admin values ('00000000-0000-0000-0000-000000000002', 'New one');
        delete from ban; insert into ban (reason) values ('banned after the update');" >/dev/null
    BACK=${LIVE}_20270103_201500
}

state() { # tables, steps, a number from the log table
    sql "$1" "select (select count(*) from pg_tables where schemaname = 'public'), (select count(*) from \"__EFMigrationsHistory\"),
        (select count(*) from admin_log), (select count(*) from pg_trigger where tgname = 'on_ban')"
}

test_real_copy() {
    real_postgres || return
    real_order 41 yes
    is "trial copy" "$(PATH=$HERE/stand-ins:$PATH bash "$S/start.sh" try-copy | sed -E 's/COPY [0-9]{4,} [0-9]+/right/')" right
    is "the trial leaves nothing" "$(copies)" 0
    plan stop
    run
    is "installed with a copy" "$(current) $(copies)" "graveshift-41 1"
    [[ $TEST_PROGRAMS ]] && is "with programs of the same version" "$(sort -u "$TEST/programs" | grep -c "(PostgreSQL) $MAJOR\\.")" 2
    is "the copy comes from this version" "$(zcat "$S/$(info COPY)" | grep -c "^-- Dumped from database version $MAJOR\\.")" 1
    is "the copy is complete" "$(zcat "$S/$(info COPY)" | grep -c '^-- PostgreSQL database dump complete$')" 2

    new_server; real_programs 40
    real_order 41 yes
    plan stop
    PGPASSWORD=$PG_PASSWORD psql -h "$PG_HOST" -p "$PG_PORT" -U "$PG_USER" -d "$LIVE" -X -q -c 'begin; lock table admin; select pg_sleep(8)' >/dev/null 2>&1 &
    sleep 0.7
    run
    is "a locked table" "$(current) $(result WHY) $(copies)" "graveshift-40 copy 0"
    no_order "a locked table"
    sql postgres "select pg_terminate_backend(pid) from pg_stat_activity where datname = '$LIVE'" >/dev/null
    real_order 41 yes 20270103-201501
    sed -i 's/^USER=.*/USER=nobody_here/' "$S/update/db"
    run
    is "wrong user" "$(current) $(result WHY)" "graveshift-40 copy"
    real_order 41 yes 20270103-201502
    sed -i 's/^PORT=.*/PORT=1/' "$S/update/db"
    run
    is "database not reachable" "$(current) $(result WHY)" "graveshift-40 copy"
}

test_real_back() {
    real_update || return
    : >"$S/update/go-back"
    plan stop stop
    run
    is "back" "$(current) $(runs) $(result RESULT)" "graveshift-40 40 taken-back"
    is "the new database is like before the update" "$(state "$BACK")" "6|2|3000|1"
    is "its counters too" "$(sql "$BACK" 'insert into ban (reason) values (1) returning ban_id')" 2
    is "the one that was in use is not touched" "$(state "$LIVE")" "7|3|3000|1"
    is "the config" "$(grep pg_database "$S/server_config.toml")" "  pg_database = \"$BACK\" # the live one"
    is "the config from before" "$(grep pg_database "$S/server_config.toml.before-going-back")" "  pg_database = \"$LIVE\" # the live one"
    local list=$S/data/database-copies/20270103-201500_going-back.txt
    is "list of changes" "$(grep -cE '^back .*(Dismissed later|lifted later)|^lost .*(New one|banned after)' "$list") $(stat -c %a "$list")" "4 600"
    yes "staff actions on Discord are stopped" test -e "$S/data/clerk-stopped"
    is "the connection with the password is gone" "$(ls "$S/update/trial/db" "$S/update/db" 2>/dev/null)" ""
    is "nothing older than the version now in use" "$(last DATABASE_FROM)" graveshift-40
    run
    is "the next start is a normal one" "$(current) $(runs)" "graveshift-40 40 40"
}

test_real_back_cut() {
    local percent
    real_update || return
    plan stop
    for percent in 1 60 99; do
        # first the file itself is cut, then it breaks off while it is being loaded
        cp "$S/$(info COPY)" "$TEST/whole"
        head -c "$(($(stat -c %s "$TEST/whole") * percent / 100))" "$TEST/whole" >"$S/$(info COPY)"
        sed -i.good "s/^COPY_SHA256=.*/COPY_SHA256=$(sha <"$S/$(info COPY)")/" "$S/update/trial/info"
        : >"$S/update/go-back"
        run_later
        is "file cut at $percent %, right checksum" "$(current) $(runs) $(sql postgres "select count(*) from pg_database where datname = '$BACK'")" "graveshift-41  0"
        mv "$S/update/trial/info.good" "$S/update/trial/info"
        cp "$TEST/whole" "$S/$(info COPY)"

        rm -f "$TEST/readings"
        LOAD_CUT=$percent run_later
        is "breaks off at $percent %: old state" "$(current) $(runs) $(grep -c "$BACK" "$S/server_config.toml")" "graveshift-41  0"
        is "breaks off at $percent %: no tables" "$(sql "$BACK" "select count(*) from pg_tables where schemaname = 'public'")" 0
        sql postgres "drop database \"$BACK\"" >/dev/null
    done
    rm -f "$TEST/readings"
    LOAD_CUT=tables run_later
    is "breaks off between two commands: no tables" "$(current) $(sql "$BACK" "select count(*) from pg_tables where schemaname = 'public'")" "graveshift-41 0"
    rm -f "$TEST/readings"
    LOAD_CUT=90 LOAD_KILL=1 run_later
    is "killed while loading" "$RESULT $(current)" "137 graveshift-41"
    sleep 0.5
    is "killed while loading: no tables" "$(sql "$BACK" "select count(*) from pg_tables where schemaname = 'public'")" 0
    sed -i.good "s/^COPY_SHA256=.*/COPY_SHA256=$(echo x | sha)/" "$S/update/trial/info"
    run_later
    is "wrong checksum" "$(current) $(runs)" "graveshift-41 "
    yes "it says so" said "The copy is damaged"
    mv "$S/update/trial/info.good" "$S/update/trial/info"
    run_later
    is "after all that it still works" "$(current) $(state "$BACK")" "graveshift-40 6|2|3000|1"
}

test_real_back_problems() {
    real_postgres || return
    ROLE=${PREFIX}_role
    sql postgres "create role $ROLE login nosuperuser nocreatedb password 'secret$ROLE'" >/dev/null
    sql "$LIVE" "alter database \"$LIVE\" owner to $ROLE; alter schema public owner to $ROLE; grant all on all tables in schema public to $ROLE;
        grant all on all sequences in schema public to $ROLE" >/dev/null
    real_order 41 yes
    plan stop
    run
    is "copy as a user with few rights" "$(current)" graveshift-41
    BACK=${LIVE}_20270103_201500
    plan stop
    : >"$S/update/go-back"
    run
    is "may not make a database: nothing changes" "$(current) $(runs)" "graveshift-41 "
    local line
    line=$(grep -o 'CREATE DATABASE.*' "$TEST/console" | tail -n 1)
    is "the line for the owner" "$line" "CREATE DATABASE \"$BACK\" OWNER \"$ROLE\" TEMPLATE template0;"
    sed -i.good 's/^PORT=.*/PORT=1/' "$S/update/trial/db"
    run_later
    yes "not reachable is another message" said "The database cannot be reached"
    mv "$S/update/trial/db.good" "$S/update/trial/db"
    sql postgres "$line" >/dev/null
    run_later
    is "after the owner has run it" "$(current) $(state "$BACK")" "graveshift-40 6|2|3000|1"
    unset ROLE

    real_update || return
    : >"$S/update/go-back"
    plan stop
    ROBUST_CVARS="database.pg_database=$LIVE" run
    is "name from the environment: the old version does not start yet" "$(current) $(runs) $(grep -c "$BACK" "$S/server_config.toml")" "graveshift-40  0"
    yes "it says what to change" said "Change it there to $BACK"

    real_update || return
    : >"$S/update/go-back"
    plan stop
    sed -i 's/pg_database = .*/pg_database = "else"/' "$S/server_config.toml"
    run
    is "another name in the config: nothing is switched" "$(current) $(grep -c '"else"' "$S/server_config.toml")" "graveshift-41 1"
    sql "$BACK" 'drop table ban' >/dev/null
    run_later
    yes "a database that is not complete is not used" said "is not complete"
    sed -i "s/\"else\"/\"$LIVE\"/" "$S/server_config.toml"
    is "still the old state" "$(current) $(state "$LIVE")" "graveshift-41 7|3|3000|1"
}

real_killed() { # WHEN FIRST STEP: every other step, to keep it short
    local n=$2 steps=0
    real_update || return
    cp -a "$S" "$TEST/after-update"
    while ((n < 200)); do
        rm -rf "${S:?}"; cp -a "$TEST/after-update" "$S"
        sql postgres "drop database if exists \"$BACK\"" >/dev/null
        : >"$S/update/go-back"
        plan stop stop
        KILL_AT=$n KILL_WHEN=$1 run
        [[ -e $TEST/killed ]] || break
        run_later
        is "$1 step $n" "$(current) $(tail -n 1 "$S/runs") $(state "$BACK") $(result RESULT) $(grep -c "$BACK" "$S/server_config.toml")" \
            "graveshift-40 graveshift-40 6|2|3000|1 taken-back 1"
        yes "$1 step $n: staff stopped, request used up" test -e "$S/data/clerk-stopped" -a ! -e "$S/update/go-back"
        ((n += 2, ++steps))
    done
    printf '  %s: killed %s %s of the steps\n' "$NAME" "$1" "$steps"
}
test_real_killed_back_1() { real_killed before 1; }
test_real_killed_back_2() { real_killed before 2; }

test_real_error_is_private() {
    real_update || return
    # a row in the copy that the database refuses: psql would quote it
    zcat "$S/$(info COPY)" | sed 's/^1\tlifted later/x secret row\tlifted later/' | gzip >"$TEST/bad"
    cp "$TEST/bad" "$S/$(info COPY)"
    sed -i "s/^COPY_SHA256=.*/COPY_SHA256=$(sha <"$TEST/bad")/" "$S/update/trial/info"
    : >"$S/update/go-back"
    plan stop
    run
    is "not loaded" "$(current) $(sql "$BACK" "select count(*) from pg_tables where schemaname = 'public'")" "graveshift-41 0"
    is "in its short form" "$(grep -cE 'CONTEXT|LOCATION|DETAIL' "$S/update/db-error.log")" 0
    is "the error is in the log" "$(grep -c 'invalid input syntax' "$S/update/db-error.log") $(stat -c %a "$S/update/db-error.log")" "1 600"
}

# --- Download ----------------------------------------------------------------------------------------------------------------------

release() { # NUMBER [BROKEN]: a release zip, made like the workflow makes it
    mkdir -p "$TEST/github"
    python3 -I - "$SCRIPTS" "$TEST/github/SS14.Server_linux-x64.zip" "$1" "${2:-}" <<'PY'
import json, os, sys, zipfile
scripts, target, number, broken = sys.argv[1:]
files = {
    "Robust.Server": "#!/bin/bash\n", "Robust.Server.dll": "x", "server_config.toml": "[database]\n", "Resources/Assemblies/Content.Server.dll": "x",
    "Resources/ConfigPresets/ours.toml": "x", "release-info.json": "{}", "build.json": json.dumps({"version": f"graveshift-{number}"}, indent=2),
    "Robust.Server.runtimeconfig.json": json.dumps({"runtimeOptions": {"tfm": "net10.0", "framework": {"name": "Microsoft.NETCore.App", "version": "10.0.0"}}}, indent=2),
    "big": os.urandom(400000).hex(),
}
for name in ("start.sh", "fetch-update.sh"):
    files[name] = open(os.path.join(scripts, name), encoding="utf-8").read()
for name in ("pg_dump", "psql", "libpq.so.5"):
    files[f"Tools/postgres/16/{name}"] = "x"
if broken == "dotnet":
    files["Robust.Server.runtimeconfig.json"] = files["Robust.Server.runtimeconfig.json"].replace("10.0.0", "11.0.0")
elif broken == "version":
    files["build.json"] = files["build.json"].replace(number, "77")
elif broken == "script":
    files["start.sh"] += "if\n"
elif broken == "selftest":
    files["fetch-update.sh"] = "exit 1\n"
elif broken == "missing":
    del files["Resources/Assemblies/Content.Server.dll"]
elif broken == "postgres":
    del files["Tools/postgres/16/psql"]
elif broken == "dots":
    files["Resources/../../../outside"] = "x"
elif broken == "absolute":
    files["/tmp/outside"] = "x"
elif broken == "backslash":
    files["..\\..\\outside"] = "x"
elif broken == "old":
    del files["start.sh"]
with zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED) as z:
    for name, text in files.items():
        z.writestr(name, text)
    if broken in ("link", "link-inside"):
        link = zipfile.ZipInfo("Resources/link")
        link.create_system, link.external_attr = 3, 0o120777 << 16
        z.writestr(link, "/etc" if broken == "link" else "../start.sh")
    if broken == "lies":
        z.writestr("zeros", b"0" * 3000000)
if broken == "lies":                                    # says that the last file has one byte
    data = open(target, "rb").read()
    at = data.rfind(b"PK\1\2") + 24
    with open(target, "wb") as f:
        f.write(data[:at] + (1).to_bytes(4, "little") + data[at + 4:])
PY
    ZIP=$TEST/github/SS14.Server_linux-x64.zip
    SUM=$(sha <"$ZIP") SIZE=$(stat -c %s "$ZIP") UNPACKED=$(unzip -l "$ZIP" | tail -n 1 | awk '{ print $1 }')
}

fetch() { # NUMBER [KEEP...]: like the game starts it. UPPER CASE variables change what is given
    local number=$1
    shift
    {
        (cd / && LC_ALL=C.UTF-8 HOME=$S GRAVESHIFT_HOME=$S PATH=$HERE/stand-ins:$PATH setsid nice -n 19 bash "$SCRIPTS/fetch-update.sh" "graveshift-$number" \
            "${URL:-https://github.com/$NAME/r/releases/download/graveshift-$number/SS14.Server_linux-x64.zip}" \
            "$SIZE" "$SUM" "$UNPACKED" 1 "${LIMIT:-0}" "${RATE:-8192}" "$@") </dev/null >"$TEST/answer" 2>&1
        RESULT=$?
    } 2>/dev/null
    cat "$TEST/answer" >>"$TEST/console"
}

fetch_server() { new_server; rm -rf "$S/versions/graveshift-41"; }
nothing_new() { is "$1: nothing stays behind" "$(cd "$S" && ls versions update | grep -E '\.new|\.part|graveshift-4[1-9]')" ""; }

test_fetch_good() {
    fetch_server
    release 41
    version 38; version 39; version 30; mkdir "$S/versions/my-own" "$S/versions/graveshift-37.new"
    echo old >"$S/update/graveshift-37.zip.part"
    printf '%s\n' 'output = "hacked"' 'url = "https://github.com/fetch_good/SS14.Server_linux-x64.zip"' >"$S/.curlrc"
    fetch 41 graveshift-39 graveshift-40
    is "ready" "$RESULT $(cat "$TEST/answer")" "0 ready"
    is "complete" "$(cat "$S/versions/graveshift-41/.verified")" "$SUM"
    yes "run flags" test -x "$S/versions/graveshift-41/Robust.Server" -a -x "$S/versions/graveshift-41/Tools/postgres/16/pg_dump"
    is "old versions and leftovers go" "$(cd "$S/versions" && ls -d graveshift* my-own | paste -s -d ' ')" "graveshift-39 graveshift-40 graveshift-41 my-own"
    is "no parts" "$(find "$S/update" -name '*.part')" ""
    no "a planted .curlrc does not count" test -e "$S/hacked"
    is "nothing in use has changed" "$(current)" graveshift-40
    : >"$TEST/requests"
    fetch 41
    is "a second time: already there" "$RESULT $(cat "$TEST/answer") $(wc -l <"$TEST/requests")" "0 already there 0"
    order 41 no
    plan stop
    sed -i 's/exit 1$/:/' "$S/versions/graveshift-41/start.sh"
    cp "$HERE/fake-game.sh" "$S/versions/graveshift-41/Robust.Server"
    run
    is "the start script takes it" "$(current) $(runs)" "graveshift-41 41"
}

test_fetch_keeps() {
    fetch_server
    release 42
    version 41; version 39; version 38
    order 41 no
    mkdir "$S/update/trial"
    echo PREVIOUS=graveshift-39 >"$S/update/trial/info"
    fetch 42 graveshift-40
    is "an ordered version and the way back stay, whatever the list says" "$(cd "$S/versions" && ls -d graveshift* | paste -s -d ' ')" "graveshift-39 graveshift-40 graveshift-41 graveshift-42"
    version 38; rm -rf "$S/versions/graveshift-42"
    fetch 42
    yes "no list: nothing is deleted" test -e "$S/versions/graveshift-38"
    rm -rf "$S/versions/graveshift-42"
    : >"$S/update/trial/not-proven"
    fetch 42 graveshift-40
    yes "during a trial nothing is deleted" test -e "$S/versions/graveshift-38"
}

test_fetch_interrupted() {
    fetch_server
    release 41
    echo break-once >"$TEST/github-mode"
    fetch 41
    is "goes on where it stopped" "$RESULT $(grep -c 'bytes=[1-9]' "$TEST/requests")" "0 2"
    rm -rf "$S/versions/graveshift-41"
    echo break >"$TEST/github-mode"
    fetch 41
    is "always interrupted: code 3, the part stays" "$RESULT $(stat -c %s "$S/update/graveshift-41.zip.part")" "3 5000"
    echo no-ranges >"$TEST/github-mode"
    fetch 41
    is "a server without ranges: from the beginning" "$RESULT" 0
    rm -rf "$S/versions/graveshift-41"
    rm "$ZIP"
    fetch 41
    is "not there" "$RESULT" 3
    yes "it says 404" grep -q 404 "$TEST/answer"
}

test_fetch_wrong() {
    local kind code
    fetch_server
    release 41
    SUM=$(echo x | sha) fetch 41
    is "checksum" "$RESULT" 4
    nothing_new checksum
    SIZE=$((SIZE - 1)) fetch 41
    is "larger than signed" "$RESULT" 4
    nothing_new larger
    echo no-length >"$TEST/github-mode"
    SIZE=$((SIZE - 1)) fetch 41
    is "larger, and the server does not say so" "$RESULT" 4
    nothing_new larger
    rm "$TEST/github-mode"
    SIZE=$((SIZE + 1)) fetch 41
    is "smaller than signed" "$((RESULT == 3 || RESULT == 4))" 1
    rm -f "$S"/update/*.part
    UNPACKED=$((UNPACKED + 1)) fetch 41
    is "unpacked size" "$RESULT" 5
    nothing_new "unpacked size"
    LIMIT=500 fetch 41
    is "the panel's limit" "$RESULT" 2
    nothing_new limit
    LIMIT=1100 fetch 41
    is "a limit that is enough" "$RESULT" 0
    rm -rf "$S/versions/graveshift-41"
    while read -r kind code; do
        release 41 "$kind"
        fetch 41
        is "$kind" "$RESULT" "$code"
        nothing_new "$kind"
        no "$kind: nothing outside" find "$S/outside" "$TEST/outside" /tmp/outside "$S/versions/outside"
    done <<'LINES'
dotnet 6
version 5
script 5
selftest 5
missing 5
postgres 5
dots 5
absolute 5
link 5
link-inside 5
backslash 5
lies 5
LINES
    release 41
    for kind in http://github.com/a/r/releases/download/graveshift-41/SS14.Server_linux-x64.zip https://evil.com/a/r/releases/download/graveshift-41/SS14.Server_linux-x64.zip \
        https://github.com/a/r/releases/download/graveshift-40/SS14.Server_linux-x64.zip https://github.com/a/r/releases/download/graveshift-41/SS14.Client.zip; do
        URL=$kind fetch 41
        is "address $kind" "$RESULT" 5
    done
}

test_fetch_other_checksum() {
    fetch_server
    version 41
    release 41
    fetch 41
    is "a folder with another checksum is fetched again" "$RESULT $(cat "$S/versions/graveshift-41/.verified")" "0 $SUM"
    release 40
    fetch 40
    is "but never the one in use" "$RESULT" 5
    yes "it is still there" test -e "$S/versions/graveshift-40/Robust.Server"
}

test_fetch_cancel() {
    local children
    fetch_server
    release 41
    echo slow >"$TEST/github-mode"
    fetch 41 &
    until [[ -s $S/update/graveshift-41.zip.part ]]; do sleep 0.1; done
    fetch 41
    is "only one at a time" "$RESULT" 7
    children=$(pgrep -f "SS14.Server_linux-x64.zip" | wc -l)
    SPEED=10 PATH=$HERE/stand-ins:$PATH bash "$S/start.sh" cancel graveshift-41
    is "there were some" "$((children >= 2))" 1
    is "Cancel ends all children" "$(pgrep -f "$NAME/r/releases" | wc -l)" 0
    nothing_new cancel
    wait %2 2>/dev/null
    version 41
    PATH=$HERE/stand-ins:$PATH bash "$S/start.sh" cancel graveshift-41
    nothing_new "cancel after it was ready"
    PATH=$HERE/stand-ins:$PATH bash "$S/start.sh" cancel graveshift-40
    PATH=$HERE/stand-ins:$PATH bash "$S/start.sh" cancel ../data
    yes "never the one in use" test -e "$S/versions/graveshift-40/Robust.Server" -a -e "$S/data"

    # Still running when the game ends for an update to a version that is ready.
    version 41
    release 42
    fetch 42 &
    until [[ -s $S/update/graveshift-42.zip.part ]]; do sleep 0.1; done
    order 41 no
    plan stop
    SPEED=10 run
    is "a running download is ended by the start script" "$(current) $(pgrep -f "$NAME/r/releases" | wc -l)" "graveshift-41 0"
    wait %3 2>/dev/null
}

test_fetch_killed() {
    local n=0
    fetch_server
    release 41
    cp -a "$S" "$TEST/before"
    while ((++n < 60)); do
        rm -rf "${S:?}"; cp -a "$TEST/before" "$S"
        rm -f "$TEST/step" "$TEST/killed"
        KILL_AT=$n KILL_WHEN=after fetch 41
        [[ -e $TEST/killed ]] || break
        no "killed at step $n: never a folder that is not complete" test -d "$S/versions/graveshift-41" -a ! -e "$S/versions/graveshift-41/.verified"
        fetch 41
        is "killed at step $n: the next one works" "$RESULT $(cat "$S/versions/graveshift-41/.verified")" "0 $SUM"
        nothing=$(find "$S" -name '*.new' -o -name '*.part')
        is "killed at step $n: no leftovers" "$nothing" ""
    done
    printf '  %s: killed after each of %s steps\n' "$NAME" "$((n - 1))"
}

test_fetch_never_unencrypted() { # the server without encryption works, so only curl's own rule stops it
    fetch_server
    release 41
    echo plain-redirect >"$TEST/github-mode"
    yes "the test itself: such a redirect would work" env PATH="$HERE/stand-ins:$PATH" curl -q -fsSL -o /dev/null "https://github.com/$NAME/SS14.Server_linux-x64.zip"
    fetch 41
    is "refused" "$RESULT $(ls "$S/versions" | grep -c 41)" "3 0"
    egg_release 45
    echo plain-redirect >"$TEST/github-mode"
    egg_refuses "install script" graveshift-45
}

test_fetch_options() {
    fetch_server
    release 41
    RATE=77 fetch 41
    yes "ends when nothing comes" grep -q -- '--speed-limit 1000 --speed-time 120' "$TEST/curl-arguments"
    yes "not faster than allowed" grep -q -- '--limit-rate 77K' "$TEST/curl-arguments"
    yes "not larger than signed" grep -q -- "--max-filesize $SIZE " "$TEST/curl-arguments"
    is "flushed before it gets its name" "$(grep -E '^(sync -f|mv -T) versions/graveshift-41.new' "$TEST/steps" | cut -d ' ' -f 1 | paste -s -d ' ')" "sync mv"
    rm -r "$S/versions/graveshift-41"
    RATE=0 fetch 41
    is "0 = no limit" "$RESULT $(tail -n 1 "$TEST/curl-arguments" | grep -c limit-rate)" "0 0"
    rm -r "$S/versions/graveshift-41"
    FREE_MB=1000 fetch 41
    is "too little space on the disk" "$RESULT" 2
    printf '\xef\xbb\xbfgraveshift-40\r\n' >"$S/versions/current.txt"
    FREE_MB=1100 fetch 41
    is "enough space, and a file from a Windows editor" "$RESULT" 0
}

test_fetch_arguments() {
    local kind good
    fetch_server
    release 41
    good=https://github.com/a/r/releases/download/graveshift-41/SS14.Server_linux-x64.zip
    for kind in 08 -1 abc '' 1234567890123 'a[$(touch hacked)]'; do
        SIZE=$kind fetch 41
        is "size <$kind>" "$RESULT" 5
        UNPACKED=$kind fetch 41
        is "unpacked size <$kind>" "$RESULT" 5
    done
    for kind in 41x '41/..' '' 1234567890; do URL=$good fetch "$kind"; is "version <$kind>" "$RESULT" 5; done
    for kind in "${SUM^^}" "${SUM}0" "${SUM:1}"; do SUM=$kind fetch 41; is "checksum <$kind>" "$RESULT" 5; done
    for kind in "x$good" "$good?x" "$good/../x" "https://evil.com/$good"; do URL=$kind fetch 41; is "address <$kind>" "$RESULT" 5; done
    is "nothing was asked for" "$(cat "$TEST/requests" 2>/dev/null)" ""
    SUM=${SUM:0:60}$(tr 0-9a-f 1-9a-f0 <<<"${SUM:60}") fetch 41
    is "only the end of the checksum is wrong" "$RESULT" 4
}

test_fetch_part_of_another_file() {
    fetch_server
    release 41
    head -c 5000 /dev/urandom >"$S/update/graveshift-41.zip.part"
    fetch 41
    is "once from the beginning" "$RESULT $(cat "$S/versions/graveshift-41/.verified")" "0 $SUM"
}

test_fetch_disk_full() {
    fetch_server
    release 41
    local small=$S code
    cp -a "$S" "$TEST/before"
    if ! mount -t tmpfs -o size=400k tmpfs "$S" 2>/dev/null; then skip "a small disk needs root"; return; fi
    cp -a "$TEST/before/." "$S"
    FREE_MB=99999 fetch 41
    code=$RESULT
    is "code, no part, one try" "$code $(find "$S" -name '*.part' | wc -l) $(grep -c zip "$TEST/requests")" "8 0 2"
    umount -l "$small"
}

# --- Install script of the egg -----------------------------------------------------------------------------------------------------

egg_release() { # NUMBER [BROKEN]: with the signed information beside it
    release "$@"
    python3 -I -c '
import json, sys
print(json.dumps({"version": "graveshift-" + sys.argv[1], "repository": sys.argv[2], "size": int(sys.argv[3]), "sha256": sys.argv[4], "unpacked_size": int(sys.argv[5]),
    "changes": ["a text with \"sha256\": \"" + "0" * 64 + "\" in it"]}, indent=2))' \
        "$1" "$NAME/r" "$SIZE" "$SUM" "$UNPACKED" >"$TEST/github/graveshift-update.json"
    [[ -e $TEST_ROOT/sign.pem ]] || openssl ecparam -name prime256v1 -genkey -noout -out "$TEST_ROOT/sign.pem" 2>/dev/null
    sign
}
sign() { openssl dgst -sha256 -sign "$TEST_ROOT/sign.pem" -out "$TEST/github/graveshift-update.json.sig" "$TEST/github/graveshift-update.json"; }

egg() { # TAG
    # Once our real key is in the script, it has several lines.
    awk -v key="$([[ $NO_KEY ]] || openssl ec -in "$TEST_ROOT/sign.pem" -pubout 2>/dev/null)" '
        /^PUBLIC_KEY=/ { print "PUBLIC_KEY=\x27" key "\x27"; old = !/\x27.*\x27$/; next } old { old = !/\x27$/; next } { print }' \
        "$SCRIPTS/egg-install.sh" >"$TEST/egg.sh"
    rm -f "$TEST/step" "$TEST/killed"
    {
        (cd / && LC_ALL=C.UTF-8 HOME=$S SERVER_FOLDER=$S GITHUB_REPO=$NAME/r RELEASE_TAG=$1 PATH=$HERE/stand-ins:${PROGRAMS:-$PATH} exec setsid --wait bash "$TEST/egg.sh") >"$TEST/answer" 2>&1
        RESULT=$?
    } 2>/dev/null
    cat "$TEST/answer" >>"$TEST/console"
}

fingerprint() { (cd "$S" && find . -printf '%p %y %m\n' | sort; find . -type f -exec sha256sum {} + | sort) | sha; }

test_egg_good() {
    new_server
    mkdir -p "$S/logs" "$S/data/updates"
    echo log >"$S/logs/log.txt"; echo mine >"$S/data/file"; cp "$S/server_config.toml" "$TEST/config"
    echo x >"$S/Robust.Server"
    egg_release 45
    egg graveshift-45
    is "installed" "$RESULT $(current) $(cat "$S/versions/graveshift-45/.verified")" "0 graveshift-45 $SUM"
    yes "config, data and logs stay" cmp "$TEST/config" "$S/server_config.toml"
    is "nothing else" "$(cd "$S" && ls -A | paste -s -d ' ') $(cat "$S/logs/log.txt" "$S/data/file" | paste -s -d ' ')" "Robust.Server data logs server_config.toml start.sh versions log mine"
    is "summary" "$(last VERSION) $(last DATABASE_FROM)" "graveshift-45 graveshift-45"
    cp "$HERE/fake-game.sh" "$S/versions/graveshift-45/Robust.Server"
    plan stop
    run
    is "it starts" "$(runs)" 45
    rm -rf "${S:?}"
    NO_KEY=1 egg graveshift-45
    is "into an empty folder, without a key" "$RESULT $(ls "$S" | paste -s -d ' ')" "0 Robust.Server data server_config.toml start.sh versions"
    yes "it says that the signature is not checked" said "NOT checked"
}

egg_refuses() { # NAME TAG
    local before
    before=$(fingerprint)
    egg "$2"
    is "$1: refused, nothing is touched, and the panel does not lock the server" "$RESULT $(fingerprint)" "0 $before"
    yes "$1: it says so" grep -q "NOT INSTALLED" "$TEST/answer"
}

test_egg_refuses() {
    local kind
    new_server
    egg_release 41
    for kind in '' latest 'v1.0' 'graveshift-41/../x' 'graveshift-99999999999'; do egg_refuses "tag <$kind>" "$kind"; done
    for kind in version script missing postgres link link-inside dots absolute backslash lies old; do egg_release 41 "$kind"; egg_refuses "$kind" graveshift-41; done
    egg_release 41
    echo x >>"$TEST/github/graveshift-update.json"
    egg_refuses "signature" graveshift-41
    egg_release 41; rm "$TEST/github/graveshift-update.json.sig"
    egg_refuses "no signature" graveshift-41
    egg_release 41; rm "$TEST/github/graveshift-update.json"
    egg_refuses "no information: from before the updates" graveshift-41
    egg_release 41; sed -i "s/$SUM/$(echo x | sha)/" "$TEST/github/graveshift-update.json"; sign
    egg_refuses "checksum" graveshift-41
    egg_release 41; sed -i "s/\"size\": $SIZE/\"size\": $((SIZE - 1))/" "$TEST/github/graveshift-update.json"; sign
    egg_refuses "size" graveshift-41
    egg_release 41; sed -i 's|/r"|/other"|' "$TEST/github/graveshift-update.json"; sign
    egg_refuses "another repository" graveshift-41
    egg_release 41; sed -i 's/graveshift-41/graveshift-40/' "$TEST/github/graveshift-update.json"; sign
    egg_refuses "information of another version" graveshift-41
    egg_release 41; sed -i 's/"unpacked_size": /&99999999/' "$TEST/github/graveshift-update.json"; sign
    egg_refuses "no space" graveshift-41
    egg_release 41; echo break >"$TEST/github-mode"
    egg_refuses "download breaks off" graveshift-41
    rm "$TEST/github-mode"

    mkdir -p "$S/data/updates"
    printf '%s\n' VERSION=graveshift-43 DATABASE_FROM=graveshift-42 >"$S/data/updates/last"
    egg_refuses "older than the last change of the database" graveshift-41
    yes "it explains going back" grep -q go-back "$TEST/answer"
    : >"$S/data/updates/allow-reinstall"
    egg graveshift-41
    is "allowed once" "$RESULT $(current) $(ls "$S/data/updates")" "0 graveshift-41 last"
    printf '%s\n' VERSION=graveshift-43 DATABASE_FROM=graveshift-40 >"$S/data/updates/last"
    egg graveshift-41
    is "older, but the database is the same" "$RESULT $(last DATABASE_FROM)" "0 graveshift-40"
}

old_install() { # NUMBER: what the install script from before the automatic updates leaves of a release with start.sh in it
    find "$S" -mindepth 1 ! -path "$S/server_config.toml" ! -path "$S/data" ! -path "$S/data/*" -delete
    release "$1"
    unzip -q -n "$ZIP" -d "$S"
    printf '%s\n' '#!/bin/bash' 'cd "${0%/*}" && printf "%s\n" "$@" >arguments && env >environment && echo old >>runs' >"$S/Robust.Server"
    chmod +x "$S/Robust.Server"
}

run_old_command() { # what the panel started before: ./Robust.Server
    {
        (cd "$S" && HOME=$S PATH=$HERE/stand-ins:$PATH exec /usr/bin/timeout -s KILL 50 setsid --wait env --default-signal=INT,TERM ./Robust.Server "$@") \
            </dev/null >>"$TEST/console" 2>&1
        RESULT=$?
    } 2>/dev/null
}

# The owner changes three things in the panel: the install script, the start command and the release. Whatever comes first, the server must start.
test_half_changed() {
    new_server
    old_install 44
    run --cvar a=b
    is "old install script, new start command: runs as before" "$RESULT $(runs) $(paste -s -d ' ' "$S/arguments")" "0 old --cvar a=b"
    yes "it says so" said "runs without automatic updates"
    no "the game doesn't take it for the new layout" grep GRAVESHIFT_START_SCRIPT "$S/environment"
    is "nothing is made" "$(ls -d "$S/versions" "$S/update" 2>/dev/null)" ""

    egg_release 45
    egg_refuses "new install script, still \"latest\"" latest
    egg_release 45 old; rm "$TEST/github/graveshift-update.json"
    egg_refuses "new install script, a release from before" graveshift-45
    run_old_command
    is "then the server still starts" "$RESULT $(runs)" "0 old old"

    egg_release 45
    egg graveshift-45
    cp "$HERE/fake-game.sh" "$S/versions/graveshift-45/Robust.Server"
    plan stop stop
    run_old_command --cvar a=b
    is "new install script, old start command" "$RESULT $(runs) $(tail -n 2 "$S/arguments" | paste -s -d ' ')" "0 45 --cvar a=b"
    yes "through the start script" grep GRAVESHIFT_START_SCRIPT "$S/environment"
    run
    is "and with the new one" "$RESULT $(runs)" "0 45 45"

    # A Reinstall that was cut off while it deleted the old files, and later somebody deletes current.txt.
    echo x >"$S/Robust.Server.dll"
    plan stop
    run
    is "a file of the old version is left over" "$RESULT $(runs)" "0 45"
    rm "$S/versions/current.txt"
    : >"$TEST/console"
    run_old_command
    is "and current.txt is gone: it stays off instead of starting itself without end" "$RESULT $(runs)" "0 45"
    yes "it says why" said "current.txt does not name an installed version"
    no "it is not taken for an old installation" said "runs without automatic updates"

    old_install 46
    run
    is "back to the old install script" "$RESULT $(runs)" "0 old"
    find "$S" -mindepth 1 -delete
    egg latest
    is "nothing to start in an empty folder: that is a failure" "$RESULT" 1
}

test_egg_without_openssl() {
    local program
    new_server
    egg_release 45
    mkdir "$TEST/programs"
    for program in /usr/bin/* /bin/*; do [[ ${program##*/} == openssl ]] || ln -sf "$program" "$TEST/programs/"; done
    PROGRAMS=$TEST/programs egg_refuses "nobody can check the signature" graveshift-45
    mkdir -p "$S/data/updates"
    : >"$S/data/updates/allow-unsigned"
    PROGRAMS=$TEST/programs egg graveshift-45
    is "allowed once" "$RESULT $(current) $(ls "$S/data/updates")" "0 graveshift-45 last"
    PROGRAMS=$TEST/programs egg_refuses "not a second time" graveshift-45
}

test_egg_links() { # it runs as root, so it must not write through a link
    new_server
    egg_release 45
    mkdir "$TEST/outside-folder"
    echo keep >"$TEST/outside-folder/last"
    cp "$TEST/outside-folder/last" "$TEST/outside-folder/current.txt"
    mkdir -p "$S/data"
    ln -s "$TEST/outside-folder" "$S/data/updates"
    egg_refuses "a link" graveshift-45
    rm "$S/data/updates"
    mkdir "$S/data/updates"
    ln -s "$TEST/outside-folder/last" "$S/data/updates/last"
    rm -r "$S/versions" "$S/start.sh"
    ln -s "$TEST/outside-folder" "$S/versions"
    ln -s "$TEST/outside-folder/last" "$S/start.sh"
    egg graveshift-45
    is "installed" "$RESULT $(current)" "0 graveshift-45"
    is "nothing outside has changed" "$(cat "$TEST/outside-folder/"* | paste -s -d ' ') $(ls "$TEST/outside-folder" | wc -l)" "keep keep 2"
}

# --- Style -------------------------------------------------------------------------------------------------------------------------

test_style() {
    local file
    new_server
    for file in "$SCRIPTS"/*.sh "$HERE"/*.sh "$HERE"/stand-ins/*; do
        yes "bash -n ${file##*/}" bash -n "$file"
        is "header of ${file##*/}" "$(sed -n 2p "$file")" "# SPDX-License-Identifier: AGPL-3.0-or-later"
        no "line ends of ${file##*/}" grep -q $'\r' "$file"
    done
    no "the panel's words are not in the scripts" grep -E 'Server Version' "$SCRIPTS"/*.sh
    if command -v shellcheck >/dev/null; then
        yes "shellcheck" shellcheck "$SCRIPTS"/*.sh "$HERE"/*.sh "$HERE"/stand-ins/*
    else
        skip "no shellcheck"
    fi
}

# --- Start -------------------------------------------------------------------------------------------------------------------------

if [[ $1 == list ]]; then compgen -A function | sed -n 's/^test_//p'; exit; fi
start_server
for NAME in $(compgen -A function | sed -n 's/^test_//p'); do
    # shellcheck disable=SC2053
    [[ $NAME == ${1:-*} ]] || continue
    before=$FAILED began=$SECONDS
    "test_$NAME"
    always
    if ((FAILED > before)); then
        echo "failed  $NAME"
        [[ $TEST_VERBOSE ]] && tail -n 30 "$TEST/console" | sed 's/^/    | /'
    else
        echo "passed  $NAME ($((SECONDS - began)) s)"
    fi
done
echo "$PASSED checks passed, $FAILED failed, $SKIPPED skipped"
((FAILED == 0 && PASSED > 0))
