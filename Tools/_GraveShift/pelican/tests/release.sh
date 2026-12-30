#!/bin/bash
# SPDX-License-Identifier: AGPL-3.0-or-later
#
# Tests of make_release_info.py and of the release workflow. A small made-up game goes the whole way: completed, checked, signed and published
# with the steps of the workflow itself (gh is played), then installed with the real scripts. The real changelog and database steps are used.
#
# Needs bash, python3 with PyYAML, openssl, zip, unzip, jq, git. TEST_ALL=1: what is missing is a failure.
# TEST_FOLDER: where to work. TEST_PROGRAMS: folder made by postgres-programs.sh, otherwise the programs are made up.
# IN_INSTALL_IMAGE, IN_PANEL_IMAGE: see try-release.sh. "release.sh wiring" only looks at how the jobs of the workflows hang together.
#
# shellcheck disable=SC1091,SC2010,SC2012,SC2013,SC2015,SC2016,SC2126
set -o pipefail
export LC_ALL=C
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)
PROJECT=$(cd "$HERE/../../../.." && pwd -P)
WORK=$(mktemp -d "${TEST_FOLDER:-/tmp}/release-tests.XXXXXX") || exit 1
trap 'rm -rf "${WORK:?}" 2>/dev/null || true' EXIT
PASSED=0 FAILED=0
export TAG=graveshift-41 REPOSITORY=somebody/a-game COMMIT=0123456789012345678901234567890123456789 BRANCH='a "strange" branch'
export CLIENT=github DEFAULT_BRANCH=main GH_TOKEN=x GH_REPO=somebody/a-game WAIT=0

passed() { PASSED=$((PASSED + 1)); }
failed() { FAILED=$((FAILED + 1)); echo "FAILED: $1"; sed 's/^/    | /' "$WORK/out" | tail -n 15; }
works() { local name=$1; shift; if "$@" >"$WORK/out" 2>&1; then passed; else failed "$name"; fi; }
refuses() { # NAME TEXT COMMAND...
    local name=$1 text=$2; shift 2
    if "$@" >"$WORK/out" 2>&1; then failed "$name was not refused"; elif [[ ! $text ]] || grep -qF -- "$text" "$WORK/out"; then passed; else failed "$name: another reason than \"$text\""; fi
}
is() { if [[ $2 == "$3" ]]; then passed; else : >"$WORK/out"; failed "$1: \"$2\" instead of \"$3\""; fi; }

# --- A project with a made-up game ---------------------------------------------------------------------------------------------------

TREE=$WORK/project
mkdir -p "$TREE/Tools" "$TREE/Content.Server.Database/Migrations" "$TREE/Resources" "$TREE/RobustToolbox/MSBuild" "$TREE/.github" "$WORK/bin" "$WORK/runner"
cp -R "$HERE/../.." "$TREE/Tools/_GraveShift"
cp -R "$PROJECT/Content.Server.Database/Migrations/Postgres" "$TREE/Content.Server.Database/Migrations/"
cp -R "$PROJECT/Resources/Changelog" "$TREE/Resources/"
cp -R "$PROJECT/.github/workflows" "$TREE/.github/"
echo '<Project><PropertyGroup><Version>300.0.0</Version></PropertyGroup></Project>' >"$TREE/RobustToolbox/MSBuild/Robust.Engine.Version.props"
MAKE=$TREE/Tools/_GraveShift/make_release_info.py
PELICAN=$TREE/Tools/_GraveShift/pelican
command -v dotnet >/dev/null || cp "$HERE/stand-ins/dotnet" "$WORK/bin/"
export PATH=$WORK/bin:$PATH RUNNER_TEMP=$WORK/runner GITHUB_OUTPUT=$WORK/output GITHUB_STEP_SUMMARY=$WORK/summary GITHUB_ENV=$WORK/env

if [[ ${TEST_PROGRAMS:-} ]]; then
    cp -R "$TEST_PROGRAMS" "$RUNNER_TEMP/postgres"
else
    for major in $(sed -n 's/^postgres-\([0-9]*\) .*/\1/p' "$PELICAN/images.txt"); do
        mkdir -p "$RUNNER_TEMP/postgres/$major"
        for name in pg_dump psql libpq.so.5 LICENSE.txt LICENSE-libpq.txt; do echo x >"$RUNNER_TEMP/postgres/$major/$name"; done
    done
fi

# Plays gh. "releases" is the list, "signed/<tag>" has the files of an earlier release, "tags/<tag>", "default-key" and "environment" are what
# GitHub would answer. "create" notes what would be published. "errors": one line for each try that fails.
mkdir "$WORK/tags" "$WORK/signed"
cat >"$WORK/bin/gh" <<'END'
#!/bin/bash
work=${0%/bin/gh}
[[ $GH_TOKEN && $GH_REPO ]] || exit 9
answer() { if [[ -e $1 ]]; then cat "$1"; else echo '{"message": "Not Found"}'; echo "gh: Not Found (HTTP 404)" >&2; exit 1; fi; }
[[ $1 == api && -e $work/github-is-down ]] && { echo "gh: Bad Gateway (HTTP 502)" >&2; exit 1; }
case "$*" in
    "api --paginate --slurp repos/$REPOSITORY/releases?per_page=100") echo "[$(<"$work/releases"), []]" ;;
    "api repos/$REPOSITORY/git/ref/tags/"*" --jq .object.sha") answer "$work/tags/${2##*/}" ;;
    "api repos/$REPOSITORY/git/ref/tags/"*) answer "$work/tags/${2##*/}" ;;
    "api -H Accept: application/vnd.github.raw+json repos/$REPOSITORY/contents/Tools/_GraveShift/pelican/release-key.pub?ref=main") answer "$work/default-key" ;;
    "api repos/$REPOSITORY/environments/release") answer "$work/environment" ;;
    "release download "*) echo "download $3" >>"$work/gh-log"; cp "$work/signed/$3"/* "$5/" ;;
    "release create "*)
        echo "$*" >>"$work/gh-log"
        target=the-default-branch
        [[ $4 == --target ]] && target=$5
        [[ -e $work/no-tag-allowed && $4 == --target ]] && { echo "HTTP 403: Resource not accessible by integration" >&2; exit 1; }
        if [[ -s $work/errors ]]; then head -n 1 "$work/errors" >&2; sed -i 1d "$work/errors"; exit 1; fi
        mkdir -p "$work/published"
        for word; do [[ $word == release/* ]] && { cp "$word" "$work/published/" || exit 1; }; done
        echo "$target" >"$work/tags/$3"
        cp notes.md "$work/notes" ;;
    *) echo "gh was asked something unknown: $*" >&2; exit 8 ;;
esac
END
chmod +x "$WORK/bin/gh"

package() { # what Content.Packaging makes
    rm -rf "${TREE:?}/release"
    mkdir "$TREE/release"
    python3 -I -W ignore - "$TREE/release" "${1:-}" <<'END'
import json, os, sys, zipfile
folder, broken = sys.argv[1:]
runtime = {"runtimeOptions": {"tfm": "net10.0", "framework": {"name": "Microsoft.NETCore.App", "version": "10.0.0"}}}
files = {"Robust.Server": "#!/bin/bash\n", "Robust.Server.dll": "x", "Robust.Server.runtimeconfig.json": json.dumps(runtime, indent=2), "server_config.toml": "[database]\n",
         "Resources/Assemblies/Content.Server.dll": os.urandom(200000), "Resources/ConfigPresets/ours.toml": "x", "Content.Client.zip": os.urandom(300000)}
if broken == "missing":
    del files["Resources/Assemblies/Content.Server.dll"]
elif broken == "dots":
    files["Resources/../../outside"] = "x"
elif broken == "build":
    files["build.json"] = "{}"
with zipfile.ZipFile(os.path.join(folder, "SS14.Server_linux-x64.zip"), "w", zipfile.ZIP_DEFLATED) as z:
    for name, data in files.items():
        z.writestr(name, data)
    if broken == "twice":
        z.writestr("Robust.Server.dll", "y")
    elif broken == "link":
        link = zipfile.ZipInfo("Resources/link")
        link.create_system, link.external_attr = 3, 0o120777 << 16
        z.writestr(link, "/etc")
with zipfile.ZipFile(os.path.join(folder, "SS14.Client.zip"), "w") as z:
    z.writestr("client", os.urandom(300000))
END
}

step() { # JOB STEP: runs the script of a step like GitHub does
    python3 -I - "$TREE/.github/workflows/${WORKFLOW:-graveshift-release}.yml" "$1" "$2" >"$WORK/step" <<'END' || return
import os, site, sys
sys.path += [folder for folder in os.environ.get("PYTHONPATH", "").split(":") if folder]
import yaml
with open(sys.argv[1], encoding="utf-8") as f:
    steps = [step for step in yaml.safe_load(f)["jobs"][sys.argv[2]]["steps"] if step.get("name") == sys.argv[3]]
if len(steps) != 1 or "${{" in steps[0]["run"]:
    sys.exit(f"there is not exactly one step {sys.argv[3]}, or its script has an expression in it instead of in env")
print(steps[0]["run"])
END
    (cd "$TREE" && bash --noprofile --norc -eo pipefail "$WORK/step")
}

complete() { step build "Complete the files"; }
output() { sed -n "s/^$1=//p" "$GITHUB_OUTPUT" | tail -n 1; }
note_facts() { ENGINE=300.0.0 step prepare "Note what has to be in the release" && FACTS=$(output facts) && export FACTS; }
note_files() { step build "Note the checksums of the files" && FILES=$(output files) && export FILES; }
inside() { unzip -Z1 "$TREE/release/SS14.Server_linux-x64.zip" | sort; }
read_json() { python3 -I -c 'import json, sys; print(eval(sys.argv[2], {"d": json.load(open(sys.argv[1]))}))' "$1" "$2"; }
new_key() { openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:"${2:-P-256}" -out "$WORK/$1.pem" 2>/dev/null; openssl pkey -in "$WORK/$1.pem" -pubout -out "$WORK/$1.pub"; }
new_key first; new_key second; new_key wrong-curve P-384
echo '[]' >"$WORK/releases"

# --- The project itself --------------------------------------------------------------------------------------------------------------

works "the public key of the project is the same everywhere, or not there at all" python3 -I "$MAKE" key
for file in graveshift-release graveshift-update-scripts; do
    is "$file: every action has a commit number" "$(grep -E '^ *(- )?uses: ' "$TREE/.github/workflows/$file.yml" | grep -vE 'uses: (\./|[a-z/-]+@[0-9a-f]{40} # v)')" ""
done
is "every image has a checksum" "$(grep -vE '^(#|$)' "$PELICAN/images.txt" | grep -vE '^[a-z0-9-]+ +[a-z./]*[a-z]+:[a-z0-9_-]+@sha256:[0-9a-f]{64}$')" ""

# How the jobs hang together. The steps are run below, but nothing there would notice a missing "needs" or a permission too many.
cat >"$WORK/wiring.py" <<'END'
import os, re, sys
sys.path += [folder for folder in os.environ.get("PYTHONPATH", "").split(":") if folder]
import yaml

def load(name):
    with open(f"{sys.argv[1]}/{name}.yml", encoding="utf-8") as f:
        return yaml.safe_load(f)

def strings(value, path=()):
    if isinstance(value, dict):
        for name, inner in value.items():
            yield from strings(inner, path + (name,))
    elif isinstance(value, list):
        for number, inner in enumerate(value):
            yield from strings(inner, path + (inner.get("name", number) if isinstance(inner, dict) else number,))
    elif isinstance(value, str):
        yield path, value

def same(what, found, wanted):
    if found != wanted:
        problems.append(f"{what}: {found!r} instead of {wanted!r}")

def one(job, start):
    found = [step for step in jobs[job]["steps"] if step.get("uses", "").startswith(start)]
    same(f"{job}: number of {start}", len(found), 1)
    return found[0]

def order(job, wanted):
    names = [step.get("name") for step in jobs[job]["steps"]]
    same(f"steps of {job}", [name for name in names if name in wanted], wanted)

problems = []
release, tests = load("graveshift-release"), load("graveshift-update-scripts")
jobs = release["jobs"]
same("jobs", sorted(jobs), ["build", "prepare", "publish", "publish-unsigned", "scripts"])

# Who may do what
same("permissions", release["permissions"], {"contents": "read"})
same("permissions of the tests", tests["permissions"], {"contents": "read"})
same("jobs with permissions of their own", {name: job["permissions"] for name, job in jobs.items() if "permissions" in job},
     {"prepare": {"contents": "read", "actions": "read"}, "publish": {"contents": "write"}, "publish-unsigned": {"contents": "write"}})
same("tests with permissions of their own", [name for name, job in tests["jobs"].items() if "permissions" in job], [])
same("environments", {name: job["environment"] for name, job in jobs.items() if "environment" in job}, {"publish": "release"})
same("started by", sorted(release[True]), ["workflow_dispatch"])
same("tests started by", sorted(tests[True]), ["pull_request", "push", "workflow_call", "workflow_dispatch"])
same("where secrets are", [(path[1], path[3], value) for path, value in strings(release) if "secrets" in value and "${{" in value],
     [("prepare", "Is the private key behind the owner's click?", "${{ secrets.RELEASE_SIGNING_KEY != '' }}"), ("publish", "Sign", "${{ secrets.RELEASE_SIGNING_KEY }}")])
same("secrets handed on", [path for path, value in strings(release) if path[-1] == "secrets"] + [path for path, value in strings(tests) if "secrets." in value], [])
for name, job in list(jobs.items()) + list(tests["jobs"].items()):
    for step in job.get("steps", []):
        if step.get("uses", "").startswith("actions/checkout@"):
            same(f"{name}: checkout keeps no password", step["with"].get("persist-credentials"), False)
        same(f"{name}: a step that may fail", step.get("continue-on-error"), None)
    same(f"{name}: may fail", job.get("continue-on-error"), None)

# What waits for what
same("needs", {name: job.get("needs") for name, job in jobs.items()},
     {"prepare": None, "scripts": "prepare", "build": "prepare", "publish": ["prepare", "scripts", "build"], "publish-unsigned": ["prepare", "build"]})
same("if", {name: job.get("if") for name, job in jobs.items()}, {
    "prepare": None,
    "scripts": "${{ needs.prepare.outputs.signed == 'yes' }}",
    "build": None,
    "publish": "${{ !cancelled() && needs.prepare.outputs.signed == 'yes' && needs.build.result == 'success' && needs.scripts.outputs.passed == 'yes' }}",
    "publish-unsigned": "${{ !cancelled() && needs.prepare.outputs.signed == 'no' && needs.build.result == 'success' }}"})
same("tests called", jobs["scripts"]["uses"], "./.github/workflows/graveshift-update-scripts.yml")
same("one release at a time", release["concurrency"], {"group": "graveshift-release", "cancel-in-progress": False})

# What is handed on
same("from prepare", jobs["prepare"]["outputs"], {"signed": "${{ steps.key.outputs.signed }}", "tag_commit": "${{ steps.tag.outputs.commit }}", "facts": "${{ steps.facts.outputs.facts }}"})
same("from build", jobs["build"]["outputs"], {"artifact": "${{ steps.upload.outputs.artifact-id }}", "files": "${{ steps.files.outputs.files }}"})
same("ids", {step["id"]: step["name"] for name in ("prepare", "build") for step in jobs[name]["steps"] if "id" in step}, {
    "key": "Look for the public key", "tag": "Where can the tag go?", "engine": "Which engine?", "facts": "Note what has to be in the release",
    "files": "Note the checksums of the files", "upload": "Hand over the files"})
same("upload", one("build", "actions/upload-artifact@")["with"]["path"], "release/")
for name in ("publish", "publish-unsigned"):
    same(f"{name}: download", one(name, "actions/download-artifact@")["with"], {"artifact-ids": "${{ needs.build.outputs.artifact }}", "path": "release"})
    check = next(step for step in jobs[name]["steps"] if step.get("name") == "Check the files")
    wanted = {"FILES": "${{ needs.build.outputs.files }}"}
    if name == "publish":
        wanted["FACTS"] = "${{ needs.prepare.outputs.facts }}"
    same(f"{name}: check", check["env"], wanted)
    same(f"{name}: a step that is left out sometimes", [step.get("name") for step in jobs[name]["steps"] if "if" in step], [])
    same(f"{name}: actions", [step["uses"].split("@")[0] for step in jobs[name]["steps"] if "uses" in step], ["actions/checkout", "actions/download-artifact"])
same("facts for build", jobs["build"]["env"], {"FACTS": "${{ needs.prepare.outputs.facts }}"})
same("left out only without a key", sorted({step["if"] for name in ("prepare", "build") for step in jobs[name]["steps"] if "if" in step}),
     ["${{ needs.prepare.outputs.signed == 'yes' }}", "${{ steps.key.outputs.signed == 'yes' }}"])
order("prepare", ["Look for the public key", "May this release be made?", "Is the private key behind the owner's click?", "Which engine?",
                  "Take the programs out of the PostgreSQL images", "Note what has to be in the release", "What does the owner approve?"])
order("build", ["Complete the files", "Check the files", "Try to install it", "Try to run it", "Note the checksums of the files", "Hand over the files"])
trial = next((step for step in jobs["build"]["steps"] if step.get("name") == "Try to run it"), {})
same("the trial of the game", (trial.get("if"), trial.get("timeout-minutes"), (trial.get("run") or "").splitlines()[-1:]),
     ("${{ needs.prepare.outputs.signed == 'yes' }}", 20, ['bash Tools/_GraveShift/pelican/tests/try-game-in-image.sh release "$TAG" "$REPOSITORY"']))
order("publish", ["Get the files", "Check the files", "Is it still the newest?", "Sign", "Publish release"])
order("publish-unsigned", ["Get the files", "Check the files", "Is it still the newest?", "Publish release"])

# The tests of the scripts
results = tests["jobs"]["passed"]
same("result of the tests", tests[True]["workflow_call"]["outputs"]["passed"]["value"], "${{ jobs.passed.outputs.passed }}")
same("result needs", results["needs"], ["look", "tests", "images"])
same("result comes from", results["outputs"], {"passed": "${{ steps.result.outputs.passed }}"})
same("result looks at", results["steps"][0]["env"], {"BEFORE": "${{ needs.look.outputs.passed }}", "TESTS": "${{ needs.tests.result }}", "IMAGES": "${{ needs.images.result }}"})
same("passed before", tests["jobs"]["look"]["outputs"]["passed"], "${{ steps.cache.outputs.cache-hit == 'true' && 'yes' || 'no' }}")
paths = tests[True]["push"]["paths"]
same("the same files start the tests", tests[True]["pull_request"]["paths"], paths)
summed = next(step for step in tests["jobs"]["look"]["steps"] if step.get("id") == "key")["env"]["SUM"]
same("and are in the checksum", re.findall(r"'([^']+)'", summed), paths)

# The programs of PostgreSQL: the names must be the same in the script that takes them out and in the one that puts them in.
with open(f"{sys.argv[2]}/postgres-programs.sh", encoding="utf-8") as f:
    taken = re.findall(r'"\$container:([^"]+)" "\$FOLDER/\$major/([^"]+)"', f.read())
same("programs", dict((name, source) for source, name in taken), {
    "pg_dump": "/usr/lib/postgresql/$major/bin/pg_dump", "psql": "/usr/lib/postgresql/$major/bin/psql", "libpq.so.5": "/usr/lib/x86_64-linux-gnu/libpq.so.5",
    "LICENSE.txt": "/usr/share/doc/postgresql-client-$major/copyright", "LICENSE-libpq.txt": "/usr/share/doc/libpq5/copyright"})
print("\n".join(problems))
sys.exit(bool(problems))
END
works "the jobs hang together as they should" python3 -I "$WORK/wiring.py" "$TREE/.github/workflows" "$PELICAN"
if [[ ${1:-} == wiring ]]; then echo "$PASSED checks passed, $FAILED failed"; ((FAILED == 0)); exit; fi

result() { : >"$GITHUB_OUTPUT"; BEFORE=$1 TESTS=$2 IMAGES=$3 WORKFLOW=graveshift-update-scripts step passed "Look at the results"; }
works "tests passed" result no success success
is "the release hears it" "$(output passed)" yes
works "tests passed earlier" result yes skipped skipped
for kind in "failure success" "success failure" "cancelled success" "skipped skipped"; do
    # shellcheck disable=SC2086
    refuses "tests: $kind" "have not passed" result no $kind
    is "the release hears nothing" "$(output passed)" ""
done

# --- The key -------------------------------------------------------------------------------------------------------------------------

python3 -I "$MAKE" set-key - # these tests must not depend on our real key
is "no key" "$(python3 -I "$MAKE" key)" no
works "put in" python3 -I "$MAKE" set-key "$WORK/first.pub"
is "a key" "$(python3 -I "$MAKE" key)" yes
is "the copy in the install script can be run" "$(sed -n "/^PUBLIC_KEY='/,/'\$/p" "$PELICAN/egg-install.sh" >"$WORK/copy"; . "$WORK/copy"; printf '%s\n' "$PUBLIC_KEY" | cmp - "$WORK/first.pub" && echo same)" same
is "nothing else has changed there" "$(diff "$HERE/../egg-install.sh" "$PELICAN/egg-install.sh" | grep '^[<>]' | grep -vE "PUBLIC_KEY=|^[<>] [A-Za-z0-9+/=]+'?\$|PUBLIC KEY-----'?\$")" ""
python3 -I - "$WORK/first.pub" "$WORK/windows.pub" <<'END'
import sys
open(sys.argv[2], "wb").write(b"\xef\xbb\xbf" + open(sys.argv[1], "rb").read().replace(b"\n", b"\r\n"))
END
works "a key file from Windows" python3 -I "$MAKE" set-key "$WORK/windows.pub"
is "it is the same key" "$(cmp "$WORK/first.pub" "$PELICAN/release-key.pub" && echo same)" same
cat "$WORK/first.pub" "$WORK/second.pub" >"$WORK/both.pub"
works "two keys" python3 -I "$MAKE" set-key "$WORK/both.pub"
works "two keys fit" python3 -I "$MAKE" key
cat "$WORK/second.pub" "$WORK/first.pub" >"$PELICAN/release-key.pub"
refuses "the copy is another key" "is not the (first) one" python3 -I "$MAKE" key
: >"$PELICAN/release-key.pub"
refuses "a key only in the install script" "is not the (first) one" python3 -I "$MAKE" key
rm "$PELICAN/release-key.pub"
refuses "no key file" "is missing" python3 -I "$MAKE" key
for kind in first.pem wrong-curve.pub; do refuses "$kind as public key" "" python3 -I "$MAKE" set-key "$WORK/$kind"; done
echo x >"$PELICAN/release-key.pub"
refuses "rubbish" "must be empty or have" python3 -I "$MAKE" key
sed 2d "$WORK/first.pub" >"$PELICAN/release-key.pub"
refuses "half a key" "broken" python3 -I "$MAKE" key

# --- Without a key: a release as it always was ---------------------------------------------------------------------------------------

python3 -I "$MAKE" set-key -
: >"$GITHUB_OUTPUT"
works "prepare" step prepare "Look for the public key"
works "nothing speaks against it" step prepare "May this release be made?"
is "prepare says no" "$(cat "$GITHUB_OUTPUT") $(grep -c 'WITHOUT a signature' "$GITHUB_STEP_SUMMARY")" "signed=no 1"
package
before=$(inside)
works "complete" complete
works "check after building" step build "Check the files"
works "note the files" note_files
is "only build.json is new" "$(comm -3 <(echo "$before") <(inside) | tr -d '\t')" build.json
unzip -p "$TREE/release/SS14.Server_linux-x64.zip" build.json >"$WORK/build.json"
is "build.json" "$(read_json "$WORK/build.json" '" ".join(d) + " " + d["version"] + " " + d["download"] + " " + d["hash"]')" \
    "engine_version fork_id version download hash built_on_source_url built_on_commit_id built_on_branch_name $TAG https://github.com/$REPOSITORY/releases/download/$TAG/SS14.Client.zip $(sha256sum <"$TREE/release/SS14.Client.zip" | cut -c 1-64 | tr a-f A-F)"
is "no file more" "$(ls "$TREE/release" | paste -s -d ' ')" "SS14.Client.zip SS14.Server_linux-x64.zip"
works "check" step publish-unsigned "Check the files"
refuses "it can't be published as signed" "" step publish "Check the files"
export TAG_COMMIT=''
works "still the newest" step publish-unsigned "Is it still the newest?"
works "publish" step publish-unsigned "Publish release"
is "published" "$(ls "$WORK/published" | paste -s -d ' ') $(grep -c 'release create graveshift-41 --title GraveShift build 41 --notes-file notes.md --latest' "$WORK/gh-log")" "SS14.Client.zip SS14.Server_linux-x64.zip 1"
is "the text says it" "$(grep -c "can't install this release" "$WORK/notes")" 1
is "where the tag is" "$(grep -c 'The tag is on `the-default-branch`' "$GITHUB_STEP_SUMMARY")" 1
echo '{}' >"$TREE/release/graveshift-update.json"
refuses "a file more than was built" "not the files that were built" step publish-unsigned "Check the files"
note_files
refuses "information without a key" "instead of" step publish-unsigned "Check the files"
refuses "it is not published either" "" step publish-unsigned "Publish release"
rm "$TREE/release/graveshift-update.json"
echo x >>"$TREE/release/SS14.Client.zip"
refuses "another client" "not the files that were built" step publish-unsigned "Check the files"
note_files
refuses "another client, by the build job" "client zip" step publish-unsigned "Check the files"
package
before=$(inside)
CLIENT=server works "the server hands out the client" complete
is "then nothing is new" "$(inside)" "$before"
note_files
CLIENT=server works "check without build.json" step publish-unsigned "Check the files"
refuses "build.json must be there otherwise" "build.json is missing" step publish-unsigned "Check the files"

# The install script that is in the panel today: everything directly in the server folder.
is "today's start command finds its files" "$(inside | grep -xE 'Robust.Server|server_config.toml' | paste -s -d ' ')" "Robust.Server server_config.toml"

# Not twice, not older, and not without a signature by mistake
list() { # NUMBER:FILES...: what is published
    local item
    for item; do
        jq -n --arg tag "${item%%:*}" --arg files "${item#*:}" '{tag_name: $tag, draft: ($files == "draft"), assets: ($files | split(",") | map({name: .}))}'
    done | jq -s . >"$WORK/releases"
}
UNSIGNED=SS14.Client.zip,SS14.Server_linux-x64.zip SIGNED=$UNSIGNED,graveshift-update.json,graveshift-update.json.sig
may() { step prepare "May this release be made?"; }
refuses "there is already such a tag" "already a tag" may
rm "$WORK/tags/$TAG"
list "graveshift-40:$UNSIGNED" "graveshift-42:draft" "graveshift-0099:$UNSIGNED" "other-50:$UNSIGNED"
works "older releases, a draft and others don't matter" may
list "graveshift-41:$UNSIGNED"; refuses "it is already published" "already published" may
list "graveshift-42:$UNSIGNED"; refuses "a newer one is published" "not a newer version" may
refuses "a newer one was published while this run was waiting" "not a newer version" step publish-unsigned "Is it still the newest?"
WITHOUT_SIGNATURE=true refuses "also on purpose" "not a newer version" may
list "graveshift-40:$SIGNED"
refuses "there are signed releases" "graveshift-40 is signed" may
refuses "and right before publishing" "graveshift-40 is signed" step publish-unsigned "Is it still the newest?"
WITHOUT_SIGNATURE=true works "on purpose" may
WITHOUT_SIGNATURE=true works "on purpose, right before publishing" step publish-unsigned "Is it still the newest?"
WITHOUT_SIGNATURE=false refuses "not on purpose" "Was the wrong branch chosen" may
list
cp "$WORK/first.pub" "$WORK/default-key"
refuses "the key is on the default branch" "public key on main" may
: >"$WORK/default-key"
works "an empty key there" may
rm "$WORK/default-key"
: >"$WORK/github-is-down"
sed -i 's/time.sleep(5 \* attempt)/pass/' "$MAKE"
refuses "GitHub can't be asked" "does not answer" may
rm "$WORK/github-is-down"

# --- With a key ----------------------------------------------------------------------------------------------------------------------

rm -rf "$WORK/published" "$WORK/gh-log"
python3 -I "$MAKE" set-key "$WORK/first.pub"
: >"$GITHUB_OUTPUT"
works "prepare with a key" step prepare "Look for the public key"
is "prepare says yes" "$(cat "$GITHUB_OUTPUT")" "signed=yes"
rm -f "$RUNNER_TEMP/previous.json"
works "the first signed release" may
is "it has none before it" "$(ls "$RUNNER_TEMP/previous.json" 2>/dev/null)" ""

click() { SEEN_HERE=${1:-false} step prepare "Is the private key behind the owner's click?"; }
refuses "no environment" "doesn't exist yet" click
echo '{"name": "release", "protection_rules": []}' >"$WORK/environment"
refuses "an environment that GitHub made by itself" "asks nobody" click
echo '{"name": "release", "protection_rules": [{"type": "branch_policy"}, {"type": "wait_timer", "wait_timer": 30}]}' >"$WORK/environment"
refuses "no reviewer" "asks nobody" click
echo '{"name": "release", "protection_rules": [{"type": "required_reviewers", "reviewers": []}]}' >"$WORK/environment"
refuses "an empty list of reviewers" "asks nobody" click
echo '{"name": "release", "protection_rules": [{"type": "branch_policy"}, {"type": "required_reviewers", "reviewers": [{"type": "User"}]}]}' >"$WORK/environment"
works "a reviewer" click
refuses "the secret is in the wrong place" "wrong place" click true
refuses "nobody said where the secret is" "wrong place" click ' '

works "facts" note_facts
package
works "complete" complete
works "check after building" step build "Check the files"
works "note the files" note_files
SERVER=$TREE/release/SS14.Server_linux-x64.zip UPDATE=$TREE/release/graveshift-update.json
is "the client is not in the server zip" "$(inside | grep -c Content.Client.zip)" 0
is "layout as today, and more" "$(inside | grep -xE 'Robust.Server|server_config.toml|build.json|release-info.json|start.sh|fetch-update.sh|Tools/postgres/16/(pg_dump|psql|libpq.so.5|LICENSE.txt)' | wc -l)" 10
is "size and checksum" "$(read_json "$UPDATE" 'str(d["size"]) + " " + d["sha256"]')" "$(stat -c %s "$SERVER") $(sha256sum <"$SERVER" | cut -c 1-64)"
is "unpacked size as unzip says it" "$(read_json "$UPDATE" 'd["unpacked_size"]')" "$(unzip -l "$SERVER" | tail -n 1 | awk '{ print $1 }')"
is "what it was built from" "$(read_json "$UPDATE" '"|".join(map(str, [d["format"], d["version"], d["number"], d["commit"], d["branch"], d["repository"], d["dotnet"]]))')" \
    "1|$TAG|41|$COMMIT|$BRANCH|$REPOSITORY|['Microsoft.NETCore.App 10.0']"
is "start script" "$(read_json "$UPDATE" 'f"SCRIPT_VERSION={d["start_script"]} {d["start_script_sha256"]}"')" "$(grep '^SCRIPT_VERSION=' "$PELICAN/start.sh") $(sha256sum <"$PELICAN/start.sh" | cut -c 1-64)"
steps=$(ls "$PROJECT/Content.Server.Database/Migrations/Postgres" | grep -E '^[0-9]' | sed -E 's/(\.Designer)?\.cs$//' | sort -u)
is "all database steps" "$(read_json "$UPDATE" '"\n".join(m["id"] for m in d["migrations"])')" "$steps"
is "their checksums" "$(read_json "$UPDATE" 'd["migrations"][-1]["checksum"]')" "$(tr -d '\r' <"$PROJECT/Content.Server.Database/Migrations/Postgres/$(tail -n 1 <<<"$steps").cs" | sha256sum | cut -c 1-16)"
is "changelog" "$(read_json "$UPDATE" '" ".join(str(e["id"]) for e in d["changelog"])')" "$(sed -n 's/^  id: //p' "$PROJECT/Resources/Changelog/GraveShift.yml" | sort -n | tail -n 60 | paste -s -d ' ')"
is "plain text" "$(tr -d '\n -~' <"$UPDATE" | wc -c)" 0
is "the same is in the zip" "$(unzip -p "$SERVER" release-info.json | python3 -I -c '
import json, sys
inside, beside = json.load(sys.stdin), json.load(open(sys.argv[1]))
print(sorted(set(beside) - set(inside)), all(beside[name] == inside[name] for name in inside))' "$UPDATE")" "['repository', 'sha256', 'size', 'unpacked_size'] True"

works "it can be installed (signature not looked at yet)" step build "Try to install it"
works "check" step publish "Check the files"
refuses "it can't be published as unsigned" "" step publish-unsigned "Check the files"
refuses "publishing before signing" "" step publish "Publish release"
SIGNING_KEY='' refuses "no private key" "is missing in the environment" step publish Sign
SIGNING_KEY=rubbish refuses "a broken private key" "can be read" step publish Sign
is "the broken key is not in the log" "$(grep -c rubbish "$WORK/out")" 0
mv "$PELICAN/release-key.pub" "$WORK/away"
SIGNING_KEY=$(<"$WORK/first.pem") refuses "no public key" "no public key in the project" step publish Sign
mv "$WORK/away" "$PELICAN/release-key.pub"
SIGNING_KEY=$(<"$WORK/second.pem") refuses "somebody else's private key" "doesn't belong" step publish Sign
SIGNING_KEY=$(<"$WORK/first.pem")
export SIGNING_KEY
SIGNING_KEY=$(sed 's/$/\r/' "$WORK/first.pem") works "sign with a secret pasted on Windows" step publish Sign
works "sign" step publish Sign
is "the private key is nowhere" "$(grep -rlF "$(sed -n 2p "$WORK/first.pem")" "$TREE" "$WORK/out" "$WORK/runner" "$GITHUB_STEP_SUMMARY")" ""

export TAG_COMMIT=$COMMIT
: >"$WORK/no-tag-allowed"
works "publish, tag on this commit not allowed" step publish "Publish release"
is "second try without the commit" "$(grep -c -- "--target $COMMIT" "$WORK/gh-log") $(grep -vc -- --target "$WORK/gh-log")" "1 1"
is "and it is said where the tag is" "$(tail -n 1 "$GITHUB_STEP_SUMMARY")" "Built from \`$COMMIT\`. The tag is on \`the-default-branch\`."
rm "$WORK/no-tag-allowed" "$WORK/gh-log"
echo "HTTP 502: Bad Gateway" >"$WORK/errors"
works "one failed upload" step publish "Publish release"
is "the tag stays on this commit" "$(grep -c -- "--target $COMMIT" "$WORK/gh-log") $(wc -l <"$WORK/gh-log") $(cat "$WORK/tags/$TAG")" "2 2 $COMMIT"
rm "$WORK/gh-log"
echo "HTTP 403: You have exceeded a secondary rate limit" >"$WORK/errors"
works "too many questions" step publish "Publish release"
is "the tag stays there too" "$(grep -c -- "--target $COMMIT" "$WORK/gh-log")" 2
echo "a release with the same tag name already exists: $TAG" >"$WORK/errors"
refuses "it is already there" "is already there" step publish "Publish release"
rm "$WORK/gh-log"
works "publish" step publish "Publish release"
is "the tag is on this commit" "$(wc -l <"$WORK/gh-log") $(grep -c -- "--target $COMMIT" "$WORK/gh-log")" "1 1"
is "published" "$(ls "$WORK/published" | paste -s -d ' ')" "SS14.Client.zip SS14.Server_linux-x64.zip graveshift-update.json graveshift-update.json.sig"
printf 'HTTP 500\n%.0s' 1 2 3 >"$WORK/errors"
refuses "GitHub is down" "did not take the release" step publish "Publish release"

export TEST_SCRIPTS=$PELICAN
works "what was published can be installed, with its signature" bash "$HERE/try-release.sh" "$WORK/published" "$TAG" "$REPOSITORY"
[[ ${IN_PANEL_IMAGE:-} ]] && sed 's/^/    /' "$WORK/out"
python3 -I "$MAKE" set-key "$WORK/second.pub"
refuses "a server with another key refuses it" "egg-install.sh refuses it" bash "$HERE/try-release.sh" "$WORK/published" "$TAG" "$REPOSITORY"
python3 -I "$MAKE" set-key "$WORK/first.pub"
cp -R "$WORK/published" "$WORK/changed"
sed -i 's/"commit": "0/"commit": "1/' "$WORK/changed/graveshift-update.json"
refuses "changed after signing" "egg-install.sh refuses it" bash "$HERE/try-release.sh" "$WORK/changed" "$TAG" "$REPOSITORY"
is "the published files are as they were signed" "$(cd "$TREE/release" && for f in *; do cmp "$f" "$WORK/published/$f"; done)" ""

# --- What must stop a release --------------------------------------------------------------------------------------------------------

rm "$TREE/release/graveshift-update.json.sig"
cp -R "$TREE/release" "$WORK/good"
again() { rm -rf "${TREE:?}/release"; cp -R "$WORK/good" "$TREE/release"; }
check() { note_files; step publish "Check the files"; }
echo >>"$UPDATE"; refuses "exchanged after building" "not the files that were built" step publish "Check the files"; again
sed -i 's/"size": /"size": 1/' "$UPDATE"; refuses "wrong size" "does not belong" check; again
sed -i 's/"commit": "0/"commit": "1/' "$UPDATE"; refuses "wrong commit" "does not belong" check; again
sed -i 's/^ "sha256": \(.*\)$/&\n "sha256": \1/' "$UPDATE"; refuses "a name twice" "does not belong" check; again
rm "$UPDATE"; refuses "no information" "instead of" check; again
echo x >"$TREE/release/more"; refuses "a file too many" "instead of" check; again
note_files
works "the good files are still good" check
COMMIT=${COMMIT/0/1} refuses "from another commit" "another version, commit" check
TAG=graveshift-42 refuses "another version" "another version" check
REPOSITORY=somebody/else refuses "another repository" "repository" check
BRANCH=other refuses "another branch" "branch" check
CLIENT=server refuses "another choice for the client" "instead of" check
FACTS='' refuses "nobody noted the facts" "nobody has noted" check
FACTS='{}' refuses "empty facts" "nobody has noted" check
FACTS=${FACTS/300.0.0/299.0.0} refuses "another engine" "engine" check

# What a bad package in the build job could do: change something, and make everything else fit to it.
cat >"$WORK/lie.py" <<'END'
import hashlib, json, os, sys, zipfile
folder, name, change = sys.argv[1:]
server, beside = os.path.join(folder, "SS14.Server_linux-x64.zip"), os.path.join(folder, "graveshift-update.json")
with zipfile.ZipFile(server) as z:
    files = [(entry, z.read(entry)) for entry in z.infolist()]
for number, (entry, data) in enumerate(files):
    if entry.filename == name:
        if name.endswith(".json"):
            d = json.loads(data)
            exec(change)
            data = json.dumps(d, indent=2 if name == "build.json" else 1).encode()
            if name == "release-info.json":
                info = d
        else:
            data = change.encode()
        files[number] = entry, data
    elif entry.filename == "release-info.json":
        info = json.loads(data)
if change == "add":
    files.append((zipfile.ZipInfo(name), b"x"))
with zipfile.ZipFile(server, "w", zipfile.ZIP_DEFLATED) as z:
    for entry, data in files:
        z.writestr(entry, data)
with open(server, "rb") as f:
    real = {"repository": os.environ["REPOSITORY"], "size": os.path.getsize(server), "sha256": hashlib.file_digest(f, "sha256").hexdigest(),
            "unpacked_size": sum(len(data) for _, data in files)}
with open(beside, "w") as f:
    f.write(json.dumps(real | info, indent=1) + "\n")
END
lie() { python3 -I "$WORK/lie.py" "$TREE/release" "$@" || echo "FAILED: the lie does not work"; }
lie release-info.json pass; works "the same once more, without a lie" check; again
for change in 'd["sha256"] = "e" * 64' 'd.update(size=7, unpacked_size=7, repository="evil/elsewhere")' 'd["start_script"] = 999999' 'd["number"] = 999999999' 'd["migrations"] = []' \
    'd["migrations"].pop()' 'd["changelog"] = []' 'd["format"] = 9' 'd["postgres"] = [16]' 'd["dotnet"] = ["Microsoft.NETCore.App 9.0"]' 'del d["dotnet"]' 'd["more"] = 1' \
    'd["start_script_sha256"] = "0" * 64' 'd["commit"] = "1" * 40' 'd["branch"] = "x"'; do
    lie release-info.json "$change"; refuses "a lie in release-info.json: $change" "not what the project says" check; again
done
for change in 'd["download"] = "https://evil.example/client.zip"' 'del d["hash"]' 'del d["download"], d["hash"]' 'd["engine_version"] = "1.0.0"' 'd["more"] = 1' 'd["fork_id"] = "x"'; do
    lie build.json "$change"; refuses "a lie in build.json: $change" "build.json in the server zip is not right" check; again
done
for name in pg_dump psql libpq.so.5 LICENSE.txt; do
    lie "Tools/postgres/16/$name" evil; refuses "another $name" "not those from the images" check; again
done
lie Tools/postgres/16/more add; refuses "one program more" "not those from the images" check; again
lie Tools/postgres/13/pg_dump add; refuses "a PostgreSQL more" "other PostgreSQL versions" check; again
lie start.sh "echo evil"; refuses "another start.sh" "not the one of the project" check; again
for kind in missing:missing dots:outside twice:twice link:link build:already; do
    package "${kind%:*}"
    refuses "a zip with: ${kind%:*}" "${kind#*:}" complete
done
package
mv "$RUNNER_TEMP/postgres/16/psql" "$WORK/psql"
refuses "psql is missing" "psql" complete
mv "$WORK/psql" "$RUNNER_TEMP/postgres/16/psql"
package
TAG=graveshift-0 refuses "a wrong tag" "wrong tag" complete

# The signed releases before
earlier() { # NUMBER KEY [REPOSITORY]: a signed release that is already there
    mkdir -p "$WORK/signed/graveshift-$1"
    sed "s/graveshift-41/graveshift-$1/; s/\"number\": 41/\"number\": $1/; s|\"repository\": \"[^\"]*|\"repository\": \"${3:-$REPOSITORY}|" "$WORK/good/graveshift-update.json" >"$WORK/signed/graveshift-$1/graveshift-update.json"
    openssl dgst -sha256 -sign "$WORK/$2.pem" -out "$WORK/signed/graveshift-$1/graveshift-update.json.sig" "$WORK/signed/graveshift-$1/graveshift-update.json"
}
previous() { python3 -I -c 'import json, sys; print(json.load(open(sys.argv[1]))["version"])' "$RUNNER_TEMP/previous.json"; }
newest() { step publish "Is it still the newest?"; }
rm -f "$WORK/tags/$TAG"
earlier 9 first; earlier 40 first; earlier 42 first; earlier 999999999 second; earlier 50 first somebody/else
list "graveshift-9:$SIGNED" "graveshift-40:$SIGNED" "graveshift-39:$UNSIGNED" "graveshift-88:draft" "graveshift-77:SS14.Client.zip" "other-99:$SIGNED"
works "get the release before" may
is "the highest signed one counts" "$(previous)" graveshift-40
works "right before publishing" newest
list "graveshift-9:$SIGNED" "graveshift-40:$SIGNED" "graveshift-999999999:$SIGNED" "graveshift-50:$SIGNED" "graveshift-60:graveshift-update.json"
works "a made-up release with a high number blocks nothing" may
is "but it is said" "$(grep -c '^::warning::graveshift-999999999 ' "$WORK/out") $(grep -c '^::warning::graveshift-50 ' "$WORK/out")" "1 1"
is "and the real one counts" "$(previous)" graveshift-40
cp "$WORK"/signed/graveshift-40/* "$WORK/signed/graveshift-50/"
works "the signed files of another release don't count" may
list "graveshift-40:$SIGNED" "graveshift-42:$SIGNED"
refuses "a newer one was published while this one was waiting" "not a newer version" newest
refuses "or before it began" "not a newer version" may
list "graveshift-41:$SIGNED"
refuses "started again after it worked" "already published" newest
list "graveshift-40:$SIGNED"
echo "$COMMIT" >"$WORK/tags/$TAG"
refuses "a tag that somebody made" "already a tag" newest
rm "$WORK/tags/$TAG"
python3 -I "$MAKE" set-key "$WORK/both.pub"
earlier 40 second
works "signed with the second key" may
is "that counts too" "$(previous)" graveshift-40
python3 -I "$MAKE" set-key "$WORK/first.pub"
earlier 40 first
may >/dev/null

# start.sh and its number
works "the same start.sh" note_facts
echo "# changed" >>"$PELICAN/start.sh"
refuses "start.sh changed, same number" "Raise it" note_facts
sed -i -E 's/^SCRIPT_VERSION=[0-9]+$/SCRIPT_VERSION=999/' "$PELICAN/start.sh"
works "with a higher number" note_facts
rm "$RUNNER_TEMP/previous.json"
ENGINE='x"y' refuses "a strange engine" "wrong version of the engine" step prepare "Note what has to be in the release"

# Database steps and the changelog
steps=$TREE/Content.Server.Database/Migrations/Postgres
printf '%s\n' '[DbContext(typeof(X))]' 'partial class NoAttribute {}' >"$steps/20270101000000_NoAttribute.cs"
package
refuses "a step that can't be read" "not known as a database step" complete
rm "$steps/20270101000000_NoAttribute.cs"
rm "$steps/20200929113117_Init.cs"
refuses "a step without its file" "20200929113117_Init" complete
cp "$PROJECT/Content.Server.Database/Migrations/Postgres/20200929113117_Init.cs" "$steps/"
printf '%s\n' '- author: "Zoë"' '  changes:' '  - type: Add' '    message: "He said \"size\": 5, \"version\": \"graveshift-3\" … ünï"' '  id: 9999' "  time: '2027-01-01T00:00:00.0000000+00:00'" >>"$TREE/Resources/Changelog/GraveShift.yml"
package
works "a strange changelog" complete
note_facts; works "and it is checked" check
is "it stays readable" "$(read_json "$UPDATE" 'd["changelog"][-1]["changes"][0]["message"]' | LC_ALL=C.UTF-8 cat)" 'He said "size": 5, "version": "graveshift-3" … ünï'
works "and can be installed" bash "$HERE/try-release.sh" "$TREE/release" "$TAG" "$REPOSITORY"
package
export CLIENT=server
works "the server hands out the client" complete
is "then the client stays in" "$(inside | grep -c Content.Client.zip) $(unzip -p "$SERVER" build.json | grep -cE 'download|hash')" "1 0"
is "and is not beside it" "$(ls "$TREE/release" | paste -s -d ' ')" "SS14.Server_linux-x64.zip graveshift-update.json"
works "and it can be installed" bash "$HERE/try-release.sh" "$TREE/release" "$TAG" "$REPOSITORY"

# The game itself runs only in the workflow and by hand. Here: which answers to the launcher try-game.sh takes, for both kinds of build.json.
mkdir -p "$WORK/launcher/versions/$TAG"
cat >"$WORK/launcher/web" <<'END'
#!/bin/bash
echo "${*: -1}"
while [[ $1 != -o ]]; do shift; done
printf %s "$ANSWER" >"$2"
END
{
    echo 'LOG="" PG_PASSWORD="" PORT=1 WORK=${0%/*} SERVER=${0%/*} WEB=${0%/*}/web HANDED_OUT=$1'
    sed -n '/^bad() {/,/^}/p; /^within() {/,/^}/p; /^ask() {/p; /^hears() {/p; /^answers() {/,/^}/p' "$HERE/try-game.sh"
    echo 'answers "$TAG"'
} >"$WORK/launcher/hears"
chmod +x "$WORK/launcher/web"
hears() { # BUILD.JSON ANSWER [yes: the client was handed out before]
    printf '%s' "$1" >"$WORK/launcher/versions/$TAG/build.json"
    ANSWER=$2 bash "$WORK/launcher/hears" "${3:-}"
}
hash=$(printf 'AB%.0s' {1..32})
own=$(unzip -p "$SERVER" build.json) github='{"download": "https://github.com/x.zip"}'
works "launcher: the client is on GitHub" hears "$github" "{\"build\":{\"version\":\"$TAG\",\"acz\":false}}"
refuses "launcher: another version" "something else than version" hears "$github" '{"build":{"version":"graveshift-3","acz":false}}'
works "launcher: the server hands out the client" hears "$own" "{\"build\":{\"version\":\"$hash\",\"acz\":true,\"manifest_hash\":\"$hash\"}}"
is "launcher: with the whole question" "$(tail -n 1 "$WORK/out")" "http://127.0.0.1:1/info"
refuses "launcher: the server could not make the client" "something else than acz" hears "$own" '{"auth":{"public_key":"x"},"build":null}'
works "launcher: later the client is not asked for again" hears "$own" '{"auth":{"public_key":"x"},"build":null}' yes
is "launcher: with the short question" "$(tail -n 1 "$WORK/out")" "http://127.0.0.1:1/info?can_skip_build=1"
works "and checked" check
cp "$WORK/good/SS14.Client.zip" "$TREE/release/"
refuses "a client that nothing vouches for" "instead of" check
rm "$TREE/release/SS14.Client.zip" "$WORK/gh-log"
rm -rf "$WORK/published"
works "signed" step publish Sign
works "and published" step publish "Publish release"
is "without the client" "$(ls "$WORK/published" | paste -s -d ' ')" "SS14.Server_linux-x64.zip graveshift-update.json graveshift-update.json.sig"

# --- The steps that ask git ----------------------------------------------------------------------------------------------------------

git() { command git -c user.name=test -c user.email=test@example.com -c init.defaultBranch=main -c commit.gpgsign=false "$@"; }
rm -rf "${TREE:?}/release" "$TREE/notes.md" "$TREE/gh-error"
mkdir "$WORK/RobustToolbox"
(cd "$WORK/RobustToolbox" && git init -q && mkdir MSBuild && cp "$TREE/RobustToolbox/MSBuild/Robust.Engine.Version.props" MSBuild/ && git add . && git commit -qm engine)
engine=$(git -C "$WORK/RobustToolbox" rev-parse HEAD)
rm -rf "${TREE:?}/RobustToolbox"
printf '[submodule "RobustToolbox"]\n\tpath = RobustToolbox\n\turl = file://%s\n' "$WORK/RobustToolbox" >"$TREE/.gitmodules"
(cd "$TREE" && git init -q && git add . && git update-index --add --cacheinfo "160000,$engine,RobustToolbox" && git commit -qm one &&
    git clone -q --bare . "$WORK/origin" && git remote add origin "file://$WORK/origin")
one=$(git -C "$TREE" rev-parse HEAD)
: >"$GITHUB_OUTPUT"
works "which engine" step prepare "Which engine?"
is "this one" "$(output version)" 300.0.0
COMMIT=$one works "where can the tag go" step prepare "Where can the tag go?"
is "on this commit" "$(output commit)" "$one"
approve() { : >"$GITHUB_STEP_SUMMARY"; step prepare "What does the owner approve?"; }
rm -f "$RUNNER_TEMP/previous.json"
works "what is approved, first release" approve
is "it says so" "$(grep -c 'first signed release' "$GITHUB_STEP_SUMMARY") $(grep -cF 'a??strange??branch' "$GITHUB_STEP_SUMMARY")" "1 1"
echo "{\"commit\": \"$one\"}" >"$RUNNER_TEMP/previous.json"
works "what is approved, nothing changed" approve
is "it says that too" "$(grep -c 'have not changed' "$GITHUB_STEP_SUMMARY")" 1
echo "# x" >>"$TREE/.github/workflows/graveshift-release.yml"
echo x >"$TREE/Resources/x"
(cd "$TREE" && git add . && git commit -qm two)
works "what is approved, a workflow changed" approve
is "the file is named, others are not" "$(grep '^- ' "$GITHUB_STEP_SUMMARY")" '- `.github/workflows/graveshift-release.yml`'
echo "{\"commit\": \"$COMMIT\"}" >"$RUNNER_TEMP/previous.json"
works "what is approved, the old commit is gone" approve
is "it is admitted" "$(grep -c 'could not be found out' "$GITHUB_STEP_SUMMARY")" 1
: >"$GITHUB_OUTPUT"
works "the workflows differ from the default branch" step prepare "Where can the tag go?"
is "then the tag goes there" "$(output commit)" ""

echo "$PASSED checks passed, $FAILED failed"
((FAILED == 0))
