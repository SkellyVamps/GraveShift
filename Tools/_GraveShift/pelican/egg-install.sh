#!/bin/bash
# SPDX-License-Identifier: AGPL-3.0-or-later
#
# GraveShift: install script for the egg. Installs the release named in the field "Release" into the layout of the automatic updates.
# Everything is checked first. Until that has worked, the server that is there is not touched.
# Kept: server_config.toml, data, logs. Everything else in the folder is deleted.
#
# shellcheck disable=SC2015    # "a && b || c" is meant that way here: c for whatever failed
set -o pipefail

# The key with which our releases are signed, as text (-----BEGIN PUBLIC KEY----- ...). Empty: only size and checksum are checked.
# A copy of release-key.pub, put here by: make_release_info.py set-key FILE. As long as it is empty, the release workflow only makes
# releases without graveshift-update.json, which this script refuses.
PUBLIC_KEY='-----BEGIN PUBLIC KEY-----
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEC5GZeht3h6ydTE/iplGcB7fzwLcC
tqfrzgy4zXpKEBdgj4CJaCeStcWhVkLQmip0WrftYGsphQ0JRZ3+O18uLg==
-----END PUBLIC KEY-----'

ZIP=SS14.Server_linux-x64.zip
VERSION='graveshift-[0-9]{1,9}'
LAST=data/updates/last
WORK=.graveshift-install

refuse() {
    printf '\nNOT INSTALLED: %s\n' "$1"
    shift
    printf '%s\n' "$@" "The server is as it was before."
    # Code 0 if there is something to start: after any other code the panel locks the server until a Reinstall works.
    [[ -e Robust.Server || -e versions/current.txt ]]
    exit
}

get() { curl -q -fsSL --proto '=https' --proto-redir '=https' --connect-timeout 30 --retry 3 --max-filesize "$2" -o "$WORK/$1" --url "$ADDRESS/$1"; }

# replace FILE TARGET: in one step. A folder or a link with that name goes.
replace() {
    if [[ -d $2 || -L $2 ]]; then rm -rf "${2:?}"; fi
    sync "$1" && mv -fT "$1" "$2"
}

# So that the start command from before the automatic updates still works, if nobody has changed it yet.
old_start_command() {
    # shellcheck disable=SC2016    # this is the text of a script
    printf '%s\n' '#!/bin/bash' '# The right start command is: bash start.sh' 'exec bash "${0%/*}/start.sh" "$@"' >"$WORK/text" &&
        chmod +x "$WORK/text" && replace "$WORK/text" Robust.Server
}

put() { printf '%s\n' "${@:2}" >"$WORK/text" && replace "$WORK/text" "$1"; }

# signed KEY PATTERN: a value from graveshift-update.json. It must be there exactly once.
signed() {
    local found
    found=$(tr -d '\r\n' <"$WORK/graveshift-update.json" | grep -oE "\"$1\": *\"?$2[\",} ]" | sed -E "s/^\"$1\": *\"?//; s/[\",} ]$//")
    [[ $found && $found != *$'\n'* ]] && printf '%s' "$found"
}

last() { sed -n "s/^$1=//p" "$LAST" 2>/dev/null | tr -d '\r' | tail -n 1 | grep -xE "$VERSION"; }

check_signature() {
    if [[ ! $PUBLIC_KEY || -e data/updates/allow-unsigned ]]; then
        echo "The signature is NOT checked, only size and checksum."
        return
    fi
    command -v openssl >/dev/null ||
        refuse "The program openssl is missing here, so nobody can tell who made this release." \
            "Tell the developers. Only in an emergency: make an empty file with the name allow-unsigned" \
            "in the folder data/updates, then press Reinstall again. It counts once."
    get graveshift-update.json.sig 10000 || refuse "The release has no signature."
    openssl dgst -sha256 -verify <(printf '%s\n' "$PUBLIC_KEY") -signature "$WORK/graveshift-update.json.sig" "$WORK/graveshift-update.json" >/dev/null 2>&1 ||
        refuse "The signature of the release is wrong. It was not made by us." "Don't try again. Tell the developers."
}

check_database() {
    local since
    since=$(last DATABASE_FROM) || return
    ((10#${TAG#*-} < 10#${since#*-})) || return
    [[ -e data/updates/allow-reinstall ]] && return
    refuse "$since has changed the database. $TAG is older and must not run on it." \
        "To take the last update back: make an empty file with the name go-back in the folder update, then press Start." \
        "If you have already loaded an older copy of the database yourself: make an empty file with the name" \
        "allow-reinstall in the folder data/updates, then press Reinstall again."
}

check_zip() { # BYTES SHA256
    [[ $(stat -c %s "$WORK/$ZIP") == "$1" && $(sha256sum <"$WORK/$ZIP" | cut -c 1-64) == "$2" ]] || refuse "Size or checksum of the download is wrong."
    unzip -Z1 "$WORK/$ZIP" 2>/dev/null >"$WORK/names" || refuse "The zip cannot be read."
    grep -Eq '^/|(^|/)\.\.(/|$)|[\]' "$WORK/names" && refuse "The zip has a path in it that leads outside."
    grep -q '^l' < <(unzip -Z "$WORK/$ZIP") && refuse "The release has a link in it."
    return 0
}

check_files() { # FOLDER UNPACKED-BYTES
    local new=$1 file tools
    [[ $(find "$new" -type f -printf '%s\n' | awk '{ sum += $1 } END { printf "%.0f", sum }') == "$2" ]] || refuse "The unpacked size is wrong."
    for file in Robust.Server Robust.Server.dll Resources/Assemblies/Content.Server.dll release-info.json build.json server_config.toml \
        start.sh fetch-update.sh; do
        [[ -s $new/$file ]] || refuse "$file is missing in this release." "Releases from before the automatic updates can't be installed with this egg."
    done
    [[ $(find "$new" ! -type f ! -type d | head -c 1) ]] && refuse "The release has a link in it."
    grep -Eq "\"version\": *\"$TAG\"" "$new/build.json" || refuse "The zip is another version."
    for tools in "$new"/Tools/postgres/*/; do
        [[ -s $tools/pg_dump && -s $tools/psql && -s $tools/libpq.so.5 ]] && chmod +x "$tools/pg_dump" "$tools/psql" ||
            refuse "The programs of PostgreSQL are missing in this release."
    done
    chmod +x "$new/Robust.Server"
    bash -n "$new/start.sh" 2>/dev/null && bash -n "$new/fetch-update.sh" 2>/dev/null || refuse "A script in this release is broken."
}

# The new version goes in first, the old files go last: cut off in between, the old one or the new one can be started.
switch() {
    local since
    # Whoever goes up may get a changed database, so nothing older than this may be installed over it later.
    since=$(last DATABASE_FROM)
    if [[ $since && $(last VERSION) ]] && ((10#${TAG#*-} >= 10#${since#*-} && 10#${TAG#*-} <= 10#$(last VERSION | cut -d - -f 2))); then :; else since=$TAG; fi

    # A link or a file with this name goes. The orders in update belong to the old version.
    if [[ ! -d versions || -L versions ]]; then rm -rf versions; fi
    rm -rf update
    mkdir -p versions data/updates || return
    if [[ -e versions/$TAG ]]; then mv -T "versions/$TAG" "$WORK/old" || return; fi
    mv -T "$WORK/new" "versions/$TAG" &&
        put "$LAST" "VERSION=$TAG" "PREVIOUS=none" "COPY=none" "DATABASE_FROM=$since" "PROVEN=yes" &&
        cp "versions/$TAG/start.sh" "$WORK/start.sh" && replace "$WORK/start.sh" start.sh &&
        put versions/current.txt "$TAG" && old_start_command || return

    find . -mindepth 1 -maxdepth 1 ! -name server_config.toml ! -name data ! -name logs ! -name versions ! -name start.sh ! -name Robust.Server \
        ! -name "$WORK" -exec rm -rf {} +
    find versions -mindepth 1 -maxdepth 1 ! -name "$TAG" ! -name current.txt -exec rm -rf {} +
    rm -rf data/updates/allow-reinstall data/updates/allow-unsigned
}

main() {
    local repository=${GITHUB_REPO:-SkellyVamps/GraveShift} bytes sha unpacked free folder
    TAG=${RELEASE_TAG:-}
    mkdir -p "${SERVER_FOLDER:=/mnt/server}" && cd "$SERVER_FOLDER" || exit 1
    trap 'rm -rf "${WORK:?}"' EXIT
    trap 'exit 1' INT TERM
    rm -rf "${WORK:?}"

    [[ $TAG =~ ^$VERSION$ ]] ||
        refuse "Put the full name of a release into the field Release, for example graveshift-41." "\"latest\" is not possible any more."
    for folder in data data/updates; do
        [[ -L $folder ]] && refuse "$folder is a link to another place. Replace it with a real folder."
    done
    ADDRESS=https://github.com/$repository/releases/download/$TAG
    check_database
    mkdir -p "$WORK/new" || refuse "The disk cannot be written."

    get graveshift-update.json 5000000 ||
        refuse "$TAG was not found, or it is from before the automatic updates." "Look at the name in the list of releases on GitHub."
    check_signature
    [[ $(signed version "$VERSION") == "$TAG" && $(signed repository '[A-Za-z0-9_./-]+') == "$repository" ]] || refuse "The information belongs to another release."
    bytes=$(signed size '[1-9][0-9]{0,11}') && sha=$(signed sha256 '[0-9a-f]{64}') && unpacked=$(signed unpacked_size '[1-9][0-9]{0,11}') ||
        refuse "The information about the release cannot be read."
    free=$(df --output=avail -m . | tail -n 1)
    ((free > (bytes + unpacked) / 1048576 + 100)) || refuse "There is not enough disk space."

    echo "Downloading $TAG ($((bytes / 1048576)) MB)"
    get "$ZIP" "$bytes" || refuse "The download failed."
    check_zip "$bytes" "$sha"
    unzip -q -o "$WORK/$ZIP" -d "$WORK/new" >/dev/null 2>&1 || refuse "The zip cannot be unpacked."
    check_files "$WORK/new" "$unpacked"
    echo "$sha" >"$WORK/new/.verified" && sync -f "$WORK/new" || refuse "The disk cannot be written."
    [[ -f server_config.toml ]] || cp "$WORK/new/server_config.toml" server_config.toml || refuse "The disk cannot be written."

    # Everything is right. No error code here either: a locked server has no page Files, where somebody could make room.
    switch || { echo "The disk cannot be written. $TAG is NOT completely installed. Make room, then press Reinstall again."; exit; }
    echo "Installed $TAG. The start command of the server must be: bash start.sh"
}

main; exit $?
