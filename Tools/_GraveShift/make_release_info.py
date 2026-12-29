#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-or-later
"""Completes the files of a GraveShift release. Used by .github/workflows/graveshift-release.yml.

  make_release_info.py key                   is there a key in the project? Prints "yes" or "no", fails if its copies differ
  make_release_info.py set-key FILE          puts a public key into the project, both copies at once. "-" takes it out again
  make_release_info.py before ...            may this release be made now? Asks GitHub. At the start, and again right before publishing
  make_release_info.py facts ...             notes what has to be in the release, from the project alone. In a job that doesn't build anything
  make_release_info.py build ...             after packaging: completes the server zip and writes graveshift-update.json
  make_release_info.py check ...             after building and before publishing: is everything as it has to be?

Building runs a lot of code from outside. So "check" believes nothing that comes from there if it can know better: it calculates everything
again and compares it with "facts". What it can't know is whether the game itself was built honestly.

As long as there is no key in the project, "build" adds only build.json, as it always was, and "check" allows nothing of the automatic updates.
With a key the server zip gets start.sh, fetch-update.sh, Tools/postgres/<major>/ and release-info.json, and beside the zip lies

  graveshift-update.json    everything in release-info.json, and repository, size, sha256 and unpacked_size of the server zip

    format                  1
    version, number         "graveshift-41", 41
    commit, branch          what it was built from
    dotnet                  ["Microsoft.NETCore.App 10.0"]
    start_script            SCRIPT_VERSION in start.sh; start_script_sha256: its checksum
    postgres                [16, 17]: for which PostgreSQL pg_dump and psql are in it
    migrations              all database steps for PostgreSQL, in order: [{"id": "20200929113117_Init", "checksum": "0123456789abcdef"}].
                            The checksum: first 16 digits of the SHA-256 of <id>.cs, with line feeds only
    changelog               the last 60 entries of GraveShift.yml, oldest first: id, time, author, changes (type, message)

With --client github the client is not in the server zip, since players get it from GitHub. With --client server it is only there, and the
release has no SS14.Client.zip, because nothing signed would say which one is right.

egg-install.sh reads this file without a JSON parser: the names version, repository, size, sha256 and unpacked_size may be in it only once.
The key is release-key.pub. egg-install.sh has a copy, because it is pasted into the panel. A second key may follow in release-key.pub, for changing it.
"""
import argparse
import hashlib
import json
import os
import re
import stat
import subprocess
import sys
import tempfile
import time
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SCRIPTS = ROOT / "Tools/_GraveShift/pelican"
KEY = SCRIPTS / "release-key.pub"
EGG = SCRIPTS / "egg-install.sh"
MIGRATIONS = ROOT / "Content.Server.Database/Migrations/Postgres"
CHANGELOG = ROOT / "Resources/Changelog/GraveShift.yml"
ENGINE = ROOT / "RobustToolbox/MSBuild/Robust.Engine.Version.props"

SERVER_ZIP = "SS14.Server_linux-x64.zip"
CLIENT_ZIP = "SS14.Client.zip"
UPDATE = "graveshift-update.json"
SIGNATURE = UPDATE + ".sig"
CHANGELOG_ENTRIES = 60
LIMIT = 900_000             # the game reads at most 1 MB
PROGRAMS = ("pg_dump", "psql", "libpq.so.5")
LICENCES = ("LICENSE.txt", "LICENSE-libpq.txt")
# What fetch-update.sh and egg-install.sh want to find.
REQUIRED = ("Robust.Server", "Robust.Server.dll", "Robust.Server.runtimeconfig.json", "Resources/Assemblies/Content.Server.dll", "server_config.toml",
            "build.json", "release-info.json", "start.sh", "fetch-update.sh")
PEM = re.compile(r"-----BEGIN PUBLIC KEY-----\n[A-Za-z0-9+/=\n]+\n-----END PUBLIC KEY-----")
ENGINE_VERSION = re.compile(r"[0-9]+(\.[0-9]+){1,3}")
EGG_KEY = re.compile(r"^PUBLIC_KEY='([^']*)'$", re.M)


def stop(text):
    sys.exit(f"NOT READY FOR A RELEASE: {text}")


def sha256(path):
    with open(path, "rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


# --- The public key -------------------------------------------------------------------------------------------------------------------

def read_keys(text, where):
    """All keys in a text. Anything that is not a key in the right format is an error, never "no key"."""
    text = text.replace("\r\n", "\n").strip()
    keys = PEM.findall(text)
    if "\n".join(keys) != text or len(keys) > 2:
        stop(f"{where} must be empty or have one or two public keys in it (-----BEGIN PUBLIC KEY----- ...), and nothing else")
    for key in keys:
        shown = subprocess.run(["openssl", "pkey", "-pubin", "-noout", "-text"], input=key + "\n", capture_output=True, text=True, check=False)
        if shown.returncode or "prime256v1" not in shown.stdout:
            stop(f"{where}: a key is broken or not of the right kind (ECDSA P-256)")
    return keys


def has_key():
    """False: no key anywhere. True: a key, the same everywhere."""
    if not KEY.is_file():
        stop(f"{KEY.name} is missing. Without a key it must be there and be empty")
    keys = read_keys(KEY.read_text(encoding="utf-8"), KEY.name)
    found = EGG_KEY.findall(EGG.read_text(encoding="utf-8"))
    if len(found) != 1:
        stop(f"{EGG.name} must have exactly one line PUBLIC_KEY='...'")
    if found[0].strip() != (keys[0] if keys else ""):
        stop(f"the key in {EGG.name} is not the (first) one in {KEY.name}. Put it in with: make_release_info.py set-key FILE")
    return bool(keys)


def set_key(source):
    keys = [] if source == "-" else read_keys(Path(source).read_text(encoding="utf-8-sig"), source)
    if source != "-" and not keys:
        stop(f"{source} is empty")
    KEY.write_text("".join(key + "\n" for key in keys), encoding="utf-8", newline="\n")
    text, count = EGG_KEY.subn(lambda _: f"PUBLIC_KEY='{keys[0] if keys else ''}'", EGG.read_text(encoding="utf-8"))
    if count != 1:
        stop(f"{EGG.name} must have exactly one line PUBLIC_KEY='...'")
    EGG.write_text(text, encoding="utf-8", newline="\n")


# --- Asking GitHub --------------------------------------------------------------------------------------------------------------------

def github(*words, missing=None):
    """What gh api says. "Not there" gives back the value of missing; every other failure stops, after three tries."""
    for attempt in range(3):
        answer = subprocess.run(["gh", "api", *words], capture_output=True, text=True, check=False)
        if not answer.returncode:
            return answer.stdout
        if "HTTP 404" in answer.stderr and missing is not None:
            return missing
        time.sleep(5 * attempt)
    stop(f"GitHub does not answer: {answer.stderr.strip()[-300:]}")


def signed_information(tag, repository, folder):
    """graveshift-update.json of a published release, if its signature is right and it belongs there. Otherwise None."""
    result = subprocess.run(["gh", "release", "download", tag, "--dir", folder, "--pattern", UPDATE, "--pattern", SIGNATURE], check=False)
    if result.returncode:
        stop(f"the files of {tag} can't be downloaded")
    file = Path(folder) / UPDATE
    for number, key in enumerate(read_keys(KEY.read_text(encoding="utf-8"), KEY.name)):
        public = Path(folder) / f"{number}.pub"
        public.write_text(key + "\n", encoding="ascii")
        verified = subprocess.run(["openssl", "dgst", "-sha256", "-verify", public, "-signature", Path(folder) / SIGNATURE, file],
                                  stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, check=False)
        if not verified.returncode:
            info = json.loads(file.read_text(encoding="ascii"))
            return info if (info["version"], info["repository"]) == (tag, repository) else None
    return None


def before(args):
    signed = has_key()
    ours = int(args.tag.split("-")[1])
    releases = {}
    for page in json.loads(github("--paginate", "--slurp", f"repos/{args.repository}/releases?per_page=100")):
        for release in page:
            found = re.fullmatch(r"graveshift-([1-9][0-9]{0,8})", release["tag_name"])
            if found and not release["draft"]:
                releases[int(found[1])] = {asset["name"] for asset in release["assets"]}
    if ours in releases:
        stop(f"{args.tag} is already published. Start a new run")
    if github(f"repos/{args.repository}/git/ref/tags/{args.tag}", missing=""):
        stop(f"there is already a tag {args.tag}, although there is no such release. Somebody made it by hand. Look at it, delete it, then start again")

    if not signed:
        if releases and max(releases) > ours:
            stop(f"graveshift-{max(releases)} is already published, so {args.tag} is not a newer version. Start a new run")
        if args.without_signature:
            print("Without a signature on purpose.")
            return
        with_signature = [number for number, files in releases.items() if SIGNATURE in files]
        hint = ("this branch has no public key, so this would be a release without a signature. Was the wrong branch chosen under \"Use workflow from\"? "
                "Only if the key was taken out on purpose: start again and tick \"without_signature\"")
        if with_signature:
            stop(f"graveshift-{max(with_signature)} is signed, but {hint}")
        if github("-H", "Accept: application/vnd.github.raw+json",
                  f"repos/{args.repository}/contents/{KEY.relative_to(ROOT).as_posix()}?ref={args.default_branch}", missing="").strip():
            stop(f"there is a public key on {args.default_branch}, but {hint}")
        return

    # Anybody with write access can publish something with a high number. Only a release with our signature counts.
    for number in sorted((number for number, files in releases.items() if {UPDATE, SIGNATURE} <= files), reverse=True):
        with tempfile.TemporaryDirectory() as folder:
            info = signed_information(f"graveshift-{number}", args.repository, folder)
        if not info:
            print(f"::warning::graveshift-{number} has a signature that is not from the key in the project, so it doesn't count here. "
                  "If the key was not changed, look at it.")
            continue
        if number > ours:
            stop(f"graveshift-{number} is already published, so {args.tag} is not a newer version. Start a new run")
        print(f"The signed release before is graveshift-{number}.")
        if args.previous:
            Path(args.previous).write_text(json.dumps(info), encoding="ascii")
        return
    print("There is no signed release yet.")


# --- What is in the release -----------------------------------------------------------------------------------------------------------

def read_migrations():
    result = {}
    for file in MIGRATIONS.glob("*.cs"):
        for name in re.findall(r'^\s*\[Migration\("([^"]+)"\)\]', file.read_text(encoding="utf-8-sig"), re.M):
            source = MIGRATIONS / f"{name}.cs"
            if name in result or not re.fullmatch(r"[0-9]{14}_[A-Za-z0-9_-]+", name) or not source.is_file():
                stop(f"the database step {name} in {file.name} is there twice, has a strange name or no file of its own")
            result[name] = hashlib.sha256(source.read_bytes().replace(b"\r\n", b"\n")).hexdigest()[:16]
    # Every file must have been understood, or a release could hide a step.
    for file in MIGRATIONS.glob("*.cs"):
        if re.match("[0-9]", file.name) and file.name.removesuffix(".cs").removesuffix(".Designer") not in result:
            stop(f"{file.name} is not known as a database step")
    if not result:
        stop("no database steps were found")
    return [{"id": name, "checksum": result[name]} for name in sorted(result)]


def read_changelog():
    import yaml     # only needed with a key, so that a release without one needs no extra package
    entries = yaml.safe_load(CHANGELOG.read_text(encoding="utf-8-sig"))["Entries"]
    entries.sort(key=lambda entry: entry["id"])
    return [{
        "id": entry["id"],
        "time": str(entry["time"]),
        "author": str(entry["author"]),
        "changes": [{"type": str(change["type"]), "message": str(change["message"])} for change in entry["changes"]],
    } for entry in entries[-CHANGELOG_ENTRIES:]]


def postgres_majors():
    return sorted(int(major) for major in re.findall(r"^postgres-([0-9]+) ", (SCRIPTS / "images.txt").read_text(encoding="utf-8"), re.M))


def script_version(text):
    found = re.findall(r"^SCRIPT_VERSION=([0-9]{1,6})$", text, re.M)
    if len(found) != 1:
        stop("start.sh must have exactly one line SCRIPT_VERSION=<number>")
    return int(found[0])


def compare_with_previous(info, file):
    """Servers take a new start.sh only if its number is higher."""
    previous = json.loads(Path(file).read_text(encoding="utf-8"))
    if previous["start_script_sha256"] != info["start_script_sha256"] and previous["start_script"] >= info["start_script"]:
        stop(f"start.sh has changed since {previous['version']}, but SCRIPT_VERSION is still {info['start_script']}. Raise it, or servers keep their old script")


def release_info(args, dotnet):
    start = (SCRIPTS / "start.sh").read_bytes()
    return {
        "format": 1,
        "version": args.tag,
        "number": int(args.tag.split("-")[1]),
        "commit": args.commit,
        "branch": args.branch,
        "dotnet": dotnet,
        "start_script": script_version(start.decode()),
        "start_script_sha256": hashlib.sha256(start).hexdigest(),
        "postgres": postgres_majors(),
        "migrations": read_migrations(),
        "changelog": read_changelog(),
    }


def runtimes(config):
    """Which .NET the server needs. Only the finished files know it."""
    options = json.loads(config)["runtimeOptions"]
    return [f"{item['name']} {'.'.join(item['version'].split('.')[:2])}" for item in options.get("frameworks") or [options["framework"]]]


def digest_of_info(info):
    return hashlib.sha256(json.dumps(info | {"dotnet": None}, sort_keys=True).encode()).hexdigest()


def digest_of_programs(checksums):
    return hashlib.sha256(json.dumps(checksums, sort_keys=True).encode()).hexdigest()


def facts(args):
    if not has_key():
        stop("without a key there is nothing to note")
    if not ENGINE_VERSION.fullmatch(args.engine):
        stop("wrong version of the engine")
    info = release_info(args, None)
    if args.previous and Path(args.previous).is_file():
        compare_with_previous(info, args.previous)
    programs = {f"{major}/{name}": sha256(Path(args.postgres) / str(major) / name) for major in postgres_majors() for name in PROGRAMS + LICENCES}
    print(json.dumps({"info": digest_of_info(info), "engine": args.engine, "programs": digest_of_programs(programs)}, separators=(",", ":")))


# --- The zip --------------------------------------------------------------------------------------------------------------------------

def add(archive, name, data, executable=False):
    entry = zipfile.ZipInfo(name, time.gmtime()[:6])
    entry.compress_type = zipfile.ZIP_DEFLATED
    entry.create_system = 3
    entry.external_attr = (stat.S_IFREG | (0o755 if executable else 0o644)) << 16
    archive.writestr(entry, data)


def build_json(args, folder, engine):
    """The server tells the launcher which client belongs to it. Without "download" the server hands out the client by itself."""
    source = f"https://github.com/{args.repository}"
    info = {"engine_version": engine, "fork_id": "graveshift", "version": args.tag}
    if args.client == "github":
        info["download"] = f"{source}/releases/download/{args.tag}/{CLIENT_ZIP}"
        info["hash"] = sha256(folder / CLIENT_ZIP).upper()
    return json.dumps(info | {"built_on_source_url": source, "built_on_commit_id": args.commit, "built_on_branch_name": args.branch}, indent=2)


def update_json(args, server, unpacked, info):
    # In this order, and "info" has none of these names: "check" has compared it.
    facts_of_zip = {"repository": args.repository, "size": server.stat().st_size, "sha256": sha256(server), "unpacked_size": unpacked}
    return json.dumps(facts_of_zip | info, indent=1) + "\n"


def look_into(path):
    """The same rules as in fetch-update.sh and egg-install.sh.
    Returns the unpacked size, release-info.json, the .NET versions and the checksums of the PostgreSQL programs."""
    with zipfile.ZipFile(path) as archive:
        entries = {}
        for entry in archive.infolist():
            name = entry.filename
            if name in entries:
                stop(f"{name} is in the server zip twice")
            if name.startswith("/") or "\\" in name or ".." in name.split("/"):
                stop(f"{name} in the server zip leads outside")
            if stat.S_IFMT(entry.external_attr >> 16) not in (0, stat.S_IFREG, stat.S_IFDIR):
                stop(f"{name} in the server zip is a link or something else that is not a file")
            entries[name] = entry
        majors = postgres_majors()
        if not majors:
            stop("no PostgreSQL version is in images.txt")
        wanted = REQUIRED + tuple(f"Tools/postgres/{major}/{name}" for major in majors for name in PROGRAMS + LICENCES)
        for name in wanted:
            if name not in entries or not entries[name].file_size:
                stop(f"{name} is missing in the server zip")
        found = {name.split("/")[2] for name in entries if name.startswith("Tools/postgres/")}
        if found != {str(major) for major in majors}:
            stop(f"other PostgreSQL versions in the server zip than in images.txt: {sorted(found)}")
        for name in ("start.sh", "fetch-update.sh"):
            if archive.read(name) != (SCRIPTS / name).read_bytes():
                stop(f"{name} in the server zip is not the one of the project")
        programs = {name.removeprefix("Tools/postgres/"): hashlib.sha256(archive.read(name)).hexdigest()
                    for name in entries if name.startswith("Tools/postgres/") and not name.endswith("/")}
        return (sum(entry.file_size for entry in entries.values()), archive.read("release-info.json").decode("ascii"),
                runtimes(archive.read("Robust.Server.runtimeconfig.json")), programs)


def build(args):
    folder = Path(args.folder)
    server = folder / SERVER_ZIP
    signed = has_key()
    with zipfile.ZipFile(server) as archive:
        names = set(archive.namelist())
        runtime = archive.read("Robust.Server.runtimeconfig.json") if signed else None
    for name in ("build.json", "release-info.json", "start.sh", "fetch-update.sh"):
        if name in names:
            stop(f"the server zip already has a {name}")
    engine = re.search(r"<Version>([^<]+)</Version>", ENGINE.read_text(encoding="utf-8")).group(1)
    launcher = build_json(args, folder, engine)

    if not signed:
        if args.client == "github":
            with zipfile.ZipFile(server, "a", compression=zipfile.ZIP_DEFLATED) as archive:
                add(archive, "build.json", launcher)
        print("No key in the project: a normal release, without automatic updates.")
        return

    # Players get the client from GitHub then, so in the server zip it would only be 1 GB for nothing.
    if args.client == "github" and "Content.Client.zip" in names:
        subprocess.run(["zip", "-q", "-d", server, "Content.Client.zip"], check=True)
    if args.client == "server":
        (folder / CLIENT_ZIP).unlink()
    info = release_info(args, runtimes(runtime))
    with zipfile.ZipFile(server, "a", compression=zipfile.ZIP_DEFLATED) as archive:
        add(archive, "build.json", launcher)
        add(archive, "release-info.json", json.dumps(info, indent=1))
        add(archive, "start.sh", (SCRIPTS / "start.sh").read_bytes(), True)
        add(archive, "fetch-update.sh", (SCRIPTS / "fetch-update.sh").read_bytes(), True)
        for major in postgres_majors():
            for name in PROGRAMS + LICENCES:
                add(archive, f"Tools/postgres/{major}/{name}", (Path(args.postgres) / str(major) / name).read_bytes(), name in PROGRAMS[:2])
    unpacked = look_into(server)[0]
    text = update_json(args, server, unpacked, info)
    if len(text) > LIMIT:
        stop(f"{UPDATE} has {len(text)} bytes, more than the game reads")
    (folder / UPDATE).write_text(text, encoding="ascii", newline="\n")
    print(f"{args.tag}: {server.stat().st_size >> 20} MB, unpacked {unpacked >> 20} MB, {len(info['migrations'])} database steps, "
          f"{len(info['changelog'])} changelog entries, start.sh {info['start_script']}, PostgreSQL {info['postgres']}")


def check(args):
    folder = Path(args.folder)
    server = folder / SERVER_ZIP
    signed = has_key()
    names = {file.name for file in folder.iterdir()}
    wanted = {SERVER_ZIP} | ({UPDATE} if signed else set()) | ({CLIENT_ZIP} if not signed or args.client == "github" else set())
    if names != wanted:
        stop(f"the release has the files {sorted(names)} instead of {sorted(wanted)}")
    if signed:
        try:
            noted = json.loads(args.facts)
            noted = {name: noted[name] for name in ("info", "engine", "programs")}
        except (ValueError, KeyError, TypeError):
            stop("nobody has noted what has to be in this release")

    # build.json, letter by letter. Without a key only the version of the engine is believed.
    with zipfile.ZipFile(server) as archive:
        launcher = archive.read("build.json").decode() if "build.json" in archive.namelist() else None
    if signed or args.client == "github":
        if launcher is None:
            stop("build.json is missing in the server zip")
        engine = noted["engine"] if signed else str(json.loads(launcher).get("engine_version"))
        if not ENGINE_VERSION.fullmatch(engine):
            stop("build.json names a strange version of the engine")
        if launcher != build_json(args, folder, engine):
            stop("build.json in the server zip is not right: it names another version, commit, repository, branch, engine or client zip")
    elif launcher is not None:
        stop("there is a build.json in the server zip, although the server hands out the client by itself")

    if signed:
        unpacked, text, dotnet, programs = look_into(server)
        info = json.loads(text)
        # The first comparison finds names that are there twice, the last one everything that the project knows better.
        if text != json.dumps(info, indent=1) or info.get("dotnet") != dotnet or digest_of_info(info) != noted["info"]:
            stop("release-info.json in the server zip is not what the project says")
        if digest_of_programs(programs) != noted["programs"]:
            stop("the PostgreSQL programs in the server zip are not those from the images in images.txt")
        if (folder / UPDATE).read_bytes() != update_json(args, server, unpacked, info).encode("ascii"):
            stop(f"{UPDATE} does not belong to this server zip")
    print("All files belong together.")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    commands.add_parser("key")
    commands.add_parser("set-key").add_argument("file")
    options = {
        "before": ("--tag", "--repository", "--default-branch"),
        "facts": ("--tag", "--repository", "--commit", "--branch", "--engine", "--postgres"),
        "build": ("--folder", "--tag", "--repository", "--commit", "--branch", "--client"),
        "check": ("--folder", "--tag", "--repository", "--commit", "--branch", "--client"),
    }
    for name, needed in options.items():
        command = commands.add_parser(name)
        for option in needed:
            command.add_argument(option, required=True, choices=("github", "server") if option == "--client" else None)
    commands.choices["before"].add_argument("--without-signature", action="store_true", help="the key was taken out of the project on purpose")
    commands.choices["before"].add_argument("--previous", help=f"where to put {UPDATE} of the signed release before")
    commands.choices["facts"].add_argument("--previous", help="that file; may be missing")
    commands.choices["build"].add_argument("--postgres", help="folder made by postgres-programs.sh")
    commands.choices["check"].add_argument("--facts", default="", help='what "facts" has printed; needed with a key')
    args = parser.parse_args()
    if args.command in options:
        if not re.fullmatch(r"graveshift-[1-9][0-9]{0,8}", args.tag) or not re.fullmatch(r"[0-9a-f]{40}", getattr(args, "commit", "0" * 40)) \
                or not re.fullmatch(r"[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+", args.repository):
            stop("wrong tag, commit or repository")
    if args.command == "key":
        print("yes" if has_key() else "no")
    elif args.command == "set-key":
        set_key(args.file)
    else:
        {"before": before, "facts": facts, "build": build, "check": check}[args.command](args)


if __name__ == "__main__":
    main()
