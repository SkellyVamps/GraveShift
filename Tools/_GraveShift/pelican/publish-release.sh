#!/bin/bash
# SPDX-License-Identifier: AGPL-3.0-or-later
#
# GraveShift: the last step of the release workflow. Publishes the checked files in the folder "release", then looks where the tag is.
#
#   publish-release.sh signed|unsigned
#
# Needs TAG, COMMIT, BRANCH, REPOSITORY, GH_TOKEN, GH_REPO, GITHUB_STEP_SUMMARY. TAG_COMMIT: where the tag shall go; empty = the default branch.
# gh makes a draft, uploads the files and only then publishes it. If anything goes wrong, it deletes the draft.
set -euo pipefail

files=(release/SS14.Server_linux-x64.zip)
[[ -e release/SS14.Client.zip ]] && files+=(release/SS14.Client.zip)
case $1 in
    signed)
        [[ -s release/graveshift-update.json && -s release/graveshift-update.json.sig ]] || { echo "::error::The signature is missing. Nothing was published."; exit 1; }
        files+=(release/graveshift-update.json release/graveshift-update.json.sig)
        text="Signed. Automatic updates can install it once staff have approved it on Discord."
        done="is signed and published."
        ;;
    unsigned)
        [[ ! -e release/graveshift-update.json && ! -e release/graveshift-update.json.sig ]] || { echo "::error::These files belong to a signed release. Nothing was published."; exit 1; }
        text="Without a signature: automatic updates can't install this release. Install it with Reinstall in the panel."
        done="is published, without a signature. Automatic updates can't install it."
        ;;
    *) exit 2 ;;
esac
printf '%s\n' "Built from $COMMIT on $BRANCH." "" "$text" >notes.md

target=()
[[ ${TAG_COMMIT:-} ]] && target=(--target "$TAG_COMMIT")
tries=1
until gh release create "$TAG" "${target[@]}" --title "GraveShift build ${TAG#*-}" --notes-file notes.md --latest "${files[@]}" 2>gh-error; do
    cat gh-error
    if grep -qi 'already exists' gh-error; then
        echo "::error::GitHub says that $TAG is already there. Look at the list of releases: an earlier try may have worked after all."
        exit 1
    elif [[ ${target[*]} ]] && grep -qiE 'HTTP 403|workflow' gh-error && ! grep -qi 'rate limit' gh-error; then
        # Only then the tag may go somewhere else. After a failed upload it must not: a tag can't be moved any more later.
        echo "GitHub doesn't allow a tag on this commit, so it goes to the default branch."
        target=()
    elif ((tries++ < 3)); then
        sleep "${WAIT:-20}"
    else
        echo "::error::GitHub did not take the release. Nothing was published. Try \"Re-run failed jobs\" later."
        exit 1
    fi
done

on=$(gh api "repos/$REPOSITORY/git/ref/tags/$TAG" --jq .object.sha) || on="(GitHub did not say)"
{
    echo "**$TAG** $done"
    echo
    echo "Built from \`$COMMIT\`. The tag is on \`$on\`."
} >>"$GITHUB_STEP_SUMMARY"
if [[ ${target[*]} && $on != "$TAG_COMMIT" ]]; then
    echo "::warning::$TAG is published, but its tag is on $on instead of $TAG_COMMIT. Somebody may have changed it. The files are right."
fi
