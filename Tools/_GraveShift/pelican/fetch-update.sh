#!/bin/bash
# SPDX-License-Identifier: AGPL-3.0-or-later
#
# GraveShift: downloads a release and unpacks it beside the running one. Nothing in use is touched, so it can be killed at any point
# and be started again. The game starts it in the background:
#
#   setsid nice -n 19 bash versions/<running>/fetch-update.sh VERSION ADDRESS BYTES SHA256 UNPACKED_BYTES COPY_MB LIMIT_MB KB_PER_SECOND KEEP...
#
# GRAVESHIFT_HOME is the server folder. BYTES, SHA256 and UNPACKED_BYTES are the signed values. LIMIT_MB and KB_PER_SECOND: 0 = no limit.
# KEEP: the versions that must stay. Without any, no version is deleted. "start.sh cancel VERSION" ends it.
#
# Codes: 0 ready, 2 too little space, 3 download, 4 size or checksum, 5 contents, 6 needs another .NET, 7 already running, 8 disk.
# Only 3 and 7 are worth another try later.
#
# shellcheck disable=SC2015    # "a && b || c" is meant that way here: c for whatever failed

RESERVE_MB=1024                 # for logs and replays until the round ends
VERSION='graveshift-[0-9]{1,9}'
NEW='' PART=''

# Nothing useless stays behind. Only a download that broke off keeps its part.
fail() {
    [[ $NEW ]] && rm -rf "${NEW:?}"
    [[ $PART && $1 != 3 ]] && rm -f "$PART"
    echo "$2"
    exit "$1"
}

in_use() { sed -n "s/^$1=//p" "$2" 2>/dev/null | tail -n 1; }

# download ADDRESS FILE BYTES KB_PER_SECOND: goes on where it stopped.
download() {
    local try status code fresh='' slow=()
    (($4 > 0)) && slow=(--limit-rate "$4K")
    for try in 1 2 3 4 5; do
        ((try > 1)) && sleep 10
        # -q comes first: otherwise a .curlrc in the server folder would count.
        status=$(curl -q -fsSL --proto '=https' --proto-redir '=https' --max-filesize "$3" "${slow[@]}" --connect-timeout 30 \
            --speed-limit 1000 --speed-time 120 -C - -o "$2" -w '%{http_code}' --url "$1" 2>/dev/null)
        code=$?
        ((code == 0)) && return 0
        ((code == 23)) && fail 8 "the disk is full or cannot be written"
        ((code == 63)) && fail 4 "the file is larger than it should be"
        # The server does not go on with a part: once from the beginning.
        if ((code == 33)) || [[ $status == 416 ]]; then
            rm -f "$2"
            [[ $fresh ]] && break
            fresh=1
        fi
    done
    fail 3 "the download failed (curl $code, HTTP ${status:-none})"
}

right_file() { [[ $(stat -c %s "$PART") == "$1" && $(sha256sum <"$PART" | cut -c 1-64) == "$2" ]]; }

check_zip() {
    local names
    names=$(unzip -Z1 "$1" 2>/dev/null) || fail 5 "the zip cannot be read"
    grep -Eq '^/|(^|/)\.\.(/|$)|[\]' <<<"$names" && fail 5 "the zip has a path that leads outside"
    grep -q '^l' < <(unzip -Z "$1") && fail 5 "the zip has a link in it"
    [[ $(unzip -l "$1" | tail -n 1 | awk '{ print $1 }') == "$2" ]] || fail 5 "the unpacked size is wrong"
}

check_version() {
    local file tools need runtimes
    for file in Robust.Server Robust.Server.dll Robust.Server.runtimeconfig.json Resources/Assemblies/Content.Server.dll \
        release-info.json build.json start.sh fetch-update.sh; do
        [[ -s $NEW/$file ]] || fail 5 "$file is missing"
    done
    [[ $(find "$NEW" ! -type f ! -type d | head -c 1) ]] && fail 5 "there is a link in it"
    grep -Eq "\"version\": *\"$1\"" "$NEW/build.json" || fail 5 "it is another version"
    chmod +x "$NEW/Robust.Server" || fail 8 "the disk cannot be written"
    for tools in "$NEW"/Tools/postgres/*/; do
        [[ -s $tools/pg_dump && -s $tools/psql && -s $tools/libpq.so.5 ]] && chmod +x "$tools/pg_dump" "$tools/psql" || fail 5 "PostgreSQL's programs are missing"
    done
    for file in start.sh fetch-update.sh; do
        bash -n "$NEW/$file" 2>/dev/null && bash "$NEW/$file" self-test >/dev/null 2>&1 || fail 5 "$file does not work here"
    done
    runtimes=$(dotnet --list-runtimes 2>/dev/null)
    need=$(tr -d ' \r\n\t' <"$NEW/Robust.Server.runtimeconfig.json" | grep -oE '"name":"[A-Za-z.]+","version":"[0-9]+\.[0-9]+' | sed -E 's/"name":"([^"]+)","version":"/\1 /')
    [[ $need ]] || fail 5 "the .NET version is not given"
    while read -r file; do
        grep -qF "$file." <<<"$runtimes" || fail 6 "it needs $file, which is not here"
    done <<<"$need"
}

main() {
    local version=$1 url=$2 bytes=$3 sha=$4 unpacked=$5 copy=$6 limit=$7 rate=$8
    local current previous ordered have need name keep
    set -o pipefail
    if [[ $version == self-test ]]; then
        for name in awk chmod cp curl cut df dotnet du find flock grep mv rm sed sha256sum sleep stat sync tail tr unzip; do
            command -v "$name" >/dev/null || fail 5 "the program $name is missing"
        done
        echo "works here"
        return
    fi
    for name in "$bytes" "$unpacked" "$copy" "$limit" "$rate"; do [[ $name =~ ^(0|[1-9][0-9]{0,11})$ ]] || fail 5 "wrong arguments"; done
    [[ $version =~ ^$VERSION$ && $sha =~ ^[0-9a-f]{64}$ ]] || fail 5 "wrong arguments"
    [[ $url =~ ^https://github\.com/[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+/releases/download/$version/SS14\.Server_linux-x64\.zip$ ]] || fail 5 "wrong address"
    shift 8
    keep=" $* "

    # The physical path: start.sh finds everything that belongs to a download by the open lock file.
    cd "${GRAVESHIFT_HOME:?}" && cd "$(pwd -P)" && mkdir -p update versions || fail 8 "no folder"
    exec 9>>"$PWD/update/fetch.lock" || fail 8 "the disk cannot be written"
    flock -n 9 || fail 7 "already running"

    current=$(tr -d '\357\273\277[:space:]' <versions/current.txt)
    [[ $current =~ ^$VERSION$ ]] || fail 5 "the running version is unknown"
    previous=$(in_use PREVIOUS update/trial/info)
    ordered=$(in_use VERSION update/ready)
    PART=update/$version.zip.part
    NEW=versions/$version.new

    # Leftovers, and the versions that nobody needs. Never one that the start script could still want.
    rm -rf versions/graveshift-*.new
    for name in update/graveshift-*.zip.part; do
        [[ $name == "$PART" || $keep == *" $(basename "$name" .zip.part) "* ]] || rm -f "$name"
    done
    if [[ $keep =~ graveshift-[0-9] && ! -e update/trial/not-proven ]]; then
        for name in versions/graveshift-*; do
            name=${name#versions/}
            [[ $name =~ ^$VERSION$ && $keep != *" $name "* ]] || continue
            [[ $name == "$version" || $name == "$current" || $name == "$previous" || $name == "$ordered" ]] || rm -rf "versions/${name:?}"
        done
    fi

    if [[ -e versions/$version ]]; then
        [[ $(cat "versions/$version/.verified" 2>/dev/null) == "$sha" ]] && { rm -f "$PART"; echo "already there"; return; }
        [[ $version == "$current" || $version == "$previous" ]] && fail 5 "a different $version is in use"
        rm -rf "versions/${version:?}"
    fi

    have=$(stat -c %s "$PART" 2>/dev/null || echo 0)
    ((have > bytes)) && { rm -f "$PART"; have=0; }
    need=$(((bytes - have + unpacked) / 1048576 + copy * 12 / 10 + RESERVE_MB))
    name=$(df --output=avail -m . | tail -n 1)
    ((name < need)) && fail 2 "needs $need MB, but the disk has only ${name// /} MB left"
    if ((limit > 0)); then
        name=$(du -sm --apparent-size . 2>/dev/null | cut -f 1)
        ((name + need > limit)) && fail 2 "needs $need MB, but $name MB of $limit MB are in use"
    fi

    ((have < bytes)) && download "$url" "$PART" "$bytes" "$rate"
    # A part that was there can have been from another file: once from the beginning.
    if ((have > 0)) && ! right_file "$bytes" "$sha"; then
        : >"$PART"
        download "$url" "$PART" "$bytes" "$rate"
    fi
    right_file "$bytes" "$sha" || fail 4 "size or checksum is wrong"

    check_zip "$PART" "$unpacked"
    unzip -q -o "$PART" -d "$NEW" >/dev/null 2>&1 || fail 8 "it could not be unpacked"
    # What a zip says about its size can be wrong.
    [[ $(find "$NEW" -type f -printf '%s\n' | awk '{ sum += $1 } END { printf "%.0f", sum }') == "$unpacked" ]] || fail 5 "the unpacked size is wrong"
    check_version "$version"

    # The checksum says that it is complete, the final name puts it where it can be found.
    echo "$sha" >"$NEW/.verified" && sync -f "$NEW" && mv -T "$NEW" "versions/$version" && sync versions || fail 8 "the disk cannot be written"
    NEW=''
    rm -f "$PART"
    echo "ready"
}

main "$@"; exit $?
