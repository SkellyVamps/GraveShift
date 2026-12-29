#!/bin/bash
# SPDX-License-Identifier: AGPL-3.0-or-later
#
# Can a finished release be installed? Runs the real egg-install.sh, fetch-update.sh and start.sh self-test on its files. Nothing is started.
#
#   try-release.sh FOLDER graveshift-41 owner/repository
#
# Without graveshift-update.json.sig in FOLDER everything but the signature is checked (the workflow signs last).
# IN_INSTALL_IMAGE, IN_PANEL_IMAGE: how to run a program in the image for installing and in that of the server, up to and with "env".
# TEST_FOLDER: where to work; it must have the same name in the images. TEST_SCRIPTS: the scripts, if not those of this project.
set -euo pipefail
FILES=$(cd "$1" && pwd -P) TAG=$2 REPOSITORY=$3
SCRIPTS=${TEST_SCRIPTS:-$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)}
read -ra INSTALL <<<"${IN_INSTALL_IMAGE:-env}"
read -ra PANEL <<<"${IN_PANEL_IMAGE:-env}"
WORK=$(mktemp -d "${TEST_FOLDER:-/tmp}/try-release.XXXXXX")
trap 'rm -rf "${WORK:?}" 2>/dev/null || true' EXIT

bad() { echo "THIS RELEASE CANNOT BE INSTALLED: $1"; exit 1; }

# Plays GitHub: gives out the files, but only for the right address.
mkdir -p "$WORK/programs" "$WORK/files"
for file in "$FILES"/*; do ln "$file" "$WORK/files/" 2>/dev/null || cp "$file" "$WORK/files/"; done
cat >"$WORK/programs/curl" <<END
#!/bin/bash
while ((\$#)); do case \$1 in -o) target=\$2 ;; --url) address=\$2 ;; esac; shift; done
[[ \${address%/*} == "https://github.com/$REPOSITORY/releases/download/$TAG" ]] || exit 6
cp "$WORK/files/\${address##*/}" "\$target" 2>/dev/null || exit 22
END
chmod -R a+rX "$WORK"
chmod +x "$WORK/programs/curl"
# shellcheck disable=SC2016
run=(bash -c 'PATH=$0:$PATH; cd /; exec "$@"' "$WORK/programs")

cp "$SCRIPTS/egg-install.sh" "$WORK/egg-install.sh"
if [[ ! -e $FILES/graveshift-update.json.sig ]] && ! grep -q "^PUBLIC_KEY=''" "$SCRIPTS/egg-install.sh"; then
    sed "/^PUBLIC_KEY='/,/'\$/d; s/^ZIP=/PUBLIC_KEY=''\n&/" "$SCRIPTS/egg-install.sh" >"$WORK/egg-install.sh"
fi
echo "--- Reinstall in the panel"
"${INSTALL[@]}" SERVER_FOLDER="$WORK/egg" GITHUB_REPO="$REPOSITORY" RELEASE_TAG="$TAG" "${run[@]}" bash "$WORK/egg-install.sh" 2>/dev/null || bad "egg-install.sh refuses it"
"${INSTALL[@]}" chmod -R a+rwX "$WORK/egg" # in an image everything belongs to root, and what follows here may not be root
[[ $(cat "$WORK/egg/versions/current.txt") == "$TAG" ]] || bad "egg-install.sh did not install it"
"${PANEL[@]}" "${run[@]}" bash "$WORK/egg/start.sh" self-test || bad "start.sh does not work"

echo "--- Automatic update"
value() { python3 -I -c 'import json, sys; print(json.load(open(sys.argv[1]))[sys.argv[2]])' "$FILES/graveshift-update.json" "$1"; }
mkdir -p "$WORK/live/versions/graveshift-0"
touch "$WORK/live/versions/graveshift-0/Robust.Server" "$WORK/live/versions/graveshift-0/.verified"
echo graveshift-0 >"$WORK/live/versions/current.txt"
cp "$WORK/egg/server_config.toml" "$WORK/live/"
rm -rf "${WORK:?}/egg" 2>/dev/null || true # a real release has 1 GB or more, and the disk of the workflow is small
"${PANEL[@]}" GRAVESHIFT_HOME="$WORK/live" "${run[@]}" bash "$SCRIPTS/fetch-update.sh" "$TAG" \
    "https://github.com/$REPOSITORY/releases/download/$TAG/SS14.Server_linux-x64.zip" \
    "$(value size)" "$(value sha256)" "$(value unpacked_size)" 0 0 0 graveshift-0 2>/dev/null || bad "fetch-update.sh refuses it"
"${PANEL[@]}" chmod -R a+rwX "$WORK/live"
[[ $(cat "$WORK/live/versions/$TAG/.verified") == "$(value sha256)" ]] || bad "fetch-update.sh did not install it"

if [[ ${IN_PANEL_IMAGE:-} ]]; then
    echo "--- Programs of PostgreSQL in the image of the server"
    for tools in "$WORK/live/versions/$TAG"/Tools/postgres/*; do
        for program in pg_dump psql; do
            text=$("${PANEL[@]}" LD_LIBRARY_PATH="$tools" "$tools/$program" --version) && [[ $text == *" ${tools##*/}."* ]] || bad "$program ${tools##*/} does not run there"
            echo "$text"
        done
    done
fi
echo "$TAG can be installed."
