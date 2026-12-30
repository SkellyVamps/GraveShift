#!/bin/bash
# SPDX-License-Identifier: AGPL-3.0-or-later
#
# For try-release.sh and try-game.sh, which read it in with ".". Uses their WORK, SCRIPTS, TAG and REPOSITORY.

# play_github FOLDER: makes programs/curl, which gives out the files of FOLDER as if they were on GitHub, but only for the right address, and notes
# what is sent to Discord in the file told. Makes egg-install.sh too: without a signature in FOLDER it is the one without our key.
play_github() {
    mkdir -p "$WORK/programs"
    cat >"$WORK/programs/curl" <<END
#!/bin/bash
[[ " \$* " == *" --config - "* ]] && discord=1
while ((\$#)); do case \$1 in -o) target=\$2 ;; --url) address=\$2 ;; -d) text=\$2 ;; esac; shift; done
if [[ \$discord ]]; then printf '%s\n' "\$text" >>"$WORK/told"; echo 204; exit; fi
[[ \${address%/*} == "https://github.com/$REPOSITORY/releases/download/$TAG" ]] || exit 6
cp "$1/\${address##*/}" "\$target" 2>/dev/null || exit 22
END
    chmod +x "$WORK/programs/curl"

    cp "$SCRIPTS/egg-install.sh" "$WORK/egg-install.sh"
    if [[ ! -e $1/graveshift-update.json.sig ]] && ! grep -q "^PUBLIC_KEY=''" "$SCRIPTS/egg-install.sh"; then
        sed "/^PUBLIC_KEY='/,/'\$/d; s/^ZIP=/PUBLIC_KEY=''\n&/" "$SCRIPTS/egg-install.sh" >"$WORK/egg-install.sh"
    fi
}
