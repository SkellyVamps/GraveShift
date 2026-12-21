#!/usr/bin/env python3
# SPDX-FileCopyrightText: 2023 Pieter-Jan Briers <pieterjan.briers+git@gmail.com>
# SPDX-FileCopyrightText: 2023 SlamBamActionman <83650252+SlamBamActionman@users.noreply.github.com>
# SPDX-FileCopyrightText: 2024 Aiden <aiden@djkraz.com>
# SPDX-FileCopyrightText: 2024 Myra <vasilis@pikachu.systems>
# SPDX-FileCopyrightText: 2024 metalgearsloth <31366439+metalgearsloth@users.noreply.github.com>
# SPDX-FileCopyrightText: 2025 Aiden <28298836+Aidenkrz@users.noreply.github.com>
#
# SPDX-License-Identifier: AGPL-3.0-or-later

"""
Sends updates to a Discord webhook for new changelog entries since the last GitHub Actions publish run.

Automatically figures out the last run and changelog contents with the GitHub API.
"""

import itertools
import os
import sys
import time
import urllib.parse
from pathlib import Path
from typing import Any, Iterable

import requests
import yaml

import actions_changelog_github

DEBUG = os.environ.get("SS14_CHANGELOG_DEBUG", "").lower() in {"1", "true", "yes"}
DRY_RUN = os.environ.get("DRY_RUN", "").lower() in {"1", "true", "yes"}
DEBUG_CHANGELOG_FILE_OLD = Path("Resources/Changelog/Old.yml")
DEBUG_DISCORD_DUMP_FILE = Path("Resources/Changelog/DiscordDebug.md")

# https://discord.com/developers/docs/resources/webhook
DISCORD_SPLIT_LIMIT = 2000
DISCORD_WEBHOOK_URL = os.environ.get("DISCORD_WEBHOOK_URL")
DISCORD_MAX_RETRIES = 10
TRUNCATION_SUFFIX = " [...]"

CHANGELOG_FILE = "Resources/Changelog/GoobChangelog.yml"
PUBLISHED_TAG = os.environ.get("CHANGELOG_PUBLISHED_TAG", "changelog-published")

TYPES_TO_EMOJI = {"Fix": "🐛", "Add": "🆕", "Remove": "❌", "Tweak": "⚒️"}

EXPERIMENTAL_LABEL = "Intent: Experimental"
EXPERIMENTAL_EMOJI = "🧪"

ChangelogEntry = dict[str, Any]


def main():
    if not DEBUG and not DRY_RUN and not DISCORD_WEBHOOK_URL:
        print("No discord webhook URL found, skipping discord send")
        return

    if DEBUG:
        # to debug this script locally, you can use
        # a separate local file as the old changelog
        last_changelog_stream = DEBUG_CHANGELOG_FILE_OLD.read_text(encoding="utf-8-sig")
    else:
        # when running this normally in a GitHub actions workflow,
        # it will get the old changelog from the GitHub API
        last_changelog_stream = get_last_changelog()

    last_changelog = yaml.safe_load(last_changelog_stream)
    with open(CHANGELOG_FILE, "r", encoding="utf-8-sig") as f:
        cur_changelog = yaml.safe_load(f)

    diff = diff_changelog(last_changelog, cur_changelog)
    message_lines = changelog_entries_to_message_lines(diff)

    if DEBUG:
        dump_debug_markdown(message_lines)
        return

    if DRY_RUN:
        log_message_lines_dry_run(message_lines)
        return

    send_message_lines(message_lines)


def get_last_publish_sha_on_branch(
    sess: requests.Session, github_repository: str, github_run: str
) -> str:
    """
    Goob: like actions_changelog_github.get_last_publish_sha, but only considers
    successful runs on the same branch as the current run.
    """
    workflow_run = actions_changelog_github.get_current_run(
        sess, github_repository, github_run
    )
    for run in actions_changelog_github.get_past_runs(sess, workflow_run):
        if run.get("head_branch") != workflow_run.get("head_branch"):
            continue
        if run["created_at"] > workflow_run["created_at"]:
            continue
        if run.get("conclusion") != "success":
            continue

        head_commit = run.get("head_commit")
        last_sha = head_commit.get("id") if head_commit else None
        if not last_sha:
            raise RuntimeError(f"Workflow run {run.get('id')} has no head_commit id")

        print(f"Last successful publish job was {run.get('id')}: {last_sha}")
        return last_sha

    raise RuntimeError("Could not find a previous successful publish run")


def get_last_changelog() -> str:
    github_repository, github_run, github_token = (
        actions_changelog_github.get_required_github_env()
    )

    session = actions_changelog_github.make_github_session(github_token)

    # If a previous workflow step already computed the last successful publish's
    # SHA, reuse it instead of querying the GitHub Actions API for the same info.
    last_sha = os.environ.get("LAST_PUBLISH_SHA")
    if last_sha:
        print(f"Using last publish SHA from environment: {last_sha}")
        return get_last_changelog_by_sha(session, last_sha, github_repository)

    # Goob: prefer the changelog at the "published" tag when it exists.
    tag_changelog = get_last_changelog_by_sha(
        session, f"tags/{PUBLISHED_TAG}", github_repository, allow_missing=True
    )
    if tag_changelog is not None:
        print(f"Using last published changelog from tag {PUBLISHED_TAG}")
        return tag_changelog

    print(f"Tag {PUBLISHED_TAG} not found, falling back to the last successful publish run")
    last_sha = get_last_publish_sha_on_branch(session, github_repository, github_run)
    return get_last_changelog_by_sha(session, last_sha, github_repository)


def get_last_changelog_by_sha(
    sess: requests.Session, sha: str, github_repository: str, allow_missing: bool = False
) -> str | None:
    """
    Use GitHub API to get the previous version of the changelog YAML (Actions builds are fetched with a shallow clone)
    """
    params = {
        "ref": sha,
    }
    headers = {"Accept": "application/vnd.github.raw"}

    resp = sess.get(
        f"{actions_changelog_github.GITHUB_API_URL}/repos/{github_repository}/contents/{CHANGELOG_FILE}",
        headers=headers,
        params=params,
    )
    if allow_missing and resp.status_code == 404:
        return None

    resp.raise_for_status()
    return resp.text


def diff_changelog(
    old: dict[str, Any], cur: dict[str, Any]
) -> Iterable[ChangelogEntry]:
    """
    Find all new entries not present in the previous publish.
    """
    old_entry_ids = {e["id"] for e in old["Entries"]}
    return (e for e in cur["Entries"] if e["id"] not in old_entry_ids)


def get_discord_body(content: str):
    return {
        "content": content,
        # Do not allow any mentions.
        "allowed_mentions": {"parse": []},
        # SUPPRESS_EMBEDS
        "flags": 1 << 2,
    }


def send_discord_webhook(lines: list[str]):
    content = "".join(lines)
    body = get_discord_body(content)

    for _ in range(DISCORD_MAX_RETRIES):
        response = requests.post(DISCORD_WEBHOOK_URL, json=body)
        if response.status_code != 429:
            response.raise_for_status()
            return

        retry_after = float(response.json().get("retry_after", 1))
        print(f"Rate limited by discord, retrying in {retry_after}s")
        time.sleep(retry_after + 0.5)

    response.raise_for_status()


def truncate_to_limit(text: str, limit: int) -> str:
    if len(text) <= limit:
        return text

    if limit <= len(TRUNCATION_SUFFIX):
        return TRUNCATION_SUFFIX[:limit]

    return text[: limit - len(TRUNCATION_SUFFIX)].rstrip() + TRUNCATION_SUFFIX


def create_change_line(emoji: str, message: str, url: str | None) -> str:
    if url is None:
        prefix = f"{emoji} - "
        suffix = "\n"
    else:
        pr_number = urllib.parse.urlparse(url).path.rstrip("/").split("/")[-1]
        prefix = f"{emoji} - "
        suffix = f" ([#{pr_number}]({url}))\n"

    available_message_length = DISCORD_SPLIT_LIMIT - len(prefix) - len(suffix)
    if available_message_length < 1:
        raise ValueError(f"Rendered changelog line has no room for a message: {url}")

    message = truncate_to_limit(message, available_message_length)
    return f"{prefix}{message}{suffix}"


def changelog_entries_to_message_lines(entries: Iterable[ChangelogEntry]) -> list[str]:
    """Process structured changelog entries into a list of lines making up a formatted message."""
    message_lines = []

    for contributor_name, group in itertools.groupby(entries, lambda x: x["author"]):
        message_lines.append("\n")
        message_lines.append(f"**{contributor_name}** updated:\n")

        for entry in group:
            url = entry.get("url")
            if url and not url.strip():
                url = None

            for change in entry["changes"]:
                emoji = TYPES_TO_EMOJI.get(change["type"], "❓")
                message = change["message"]

                labels = entry.get("labels") or []
                if EXPERIMENTAL_LABEL in labels:
                    emoji = f"{emoji}{EXPERIMENTAL_EMOJI}"

                message_lines.append(create_change_line(emoji, message, url))

    return message_lines


def split_message_lines(message_lines: list[str]) -> list[list[str]]:
    """Join message lines into chunks that are each below Discord's message length limit."""
    chunks = []
    chunk_lines = []
    chunk_length = 0

    for line in message_lines:
        line_length = len(line)
        if line_length > DISCORD_SPLIT_LIMIT:
            raise ValueError(
                f"Changelog line is too long for Discord after truncation: {line_length}"
            )

        new_chunk_length = chunk_length + line_length

        if new_chunk_length > DISCORD_SPLIT_LIMIT:
            if chunk_lines:
                chunks.append(chunk_lines)

            new_chunk_length = line_length
            chunk_lines = []

        chunk_lines.append(line)
        chunk_length = new_chunk_length

    if chunk_lines:
        chunks.append(chunk_lines)

    return chunks


def dump_debug_markdown(message_lines: list[str]):
    chunks = split_message_lines(message_lines)

    with DEBUG_DISCORD_DUMP_FILE.open("w", encoding="utf-8", newline="\n") as f:
        f.write("# Discord Changelog Debug Dump\n\n")
        f.write(
            f"Generated from `{DEBUG_CHANGELOG_FILE_OLD}` to `{CHANGELOG_FILE}`.\n\n"
        )

        if not chunks:
            f.write("_No changelog entries to send._\n")
            return

        for i, chunk_lines in enumerate(chunks, start=1):
            content = "".join(chunk_lines)
            f.write(
                f"<!-- Discord message break: chunk {i}/{len(chunks)}, {len(content)}/{DISCORD_SPLIT_LIMIT} characters -->\n\n"
            )
            f.write(f"## Discord Message {i}\n\n")
            f.write(content.lstrip("\n"))
            f.write("\n")

    print(f"Wrote Discord changelog debug dump to {DEBUG_DISCORD_DUMP_FILE}")


def send_message_lines(message_lines: list[str]):
    """Join a list of message lines into chunks that are each below Discord's message length limit, and send them."""
    chunks = split_message_lines(message_lines)

    for chunk_lines in chunks[:-1]:
        print("Split changelog and sending to discord")
        send_discord_webhook(chunk_lines)

    if chunks:
        print("Sending final changelog to discord")
        send_discord_webhook(chunks[-1])


def log_message_lines_dry_run(message_lines: list[str]):
    """Log the Discord messages that would be sent, without sending them."""
    chunks = split_message_lines(message_lines)

    if not chunks:
        print("[DRY RUN] No changelog entries to publish.")
        return

    print(f"[DRY RUN] Would send {len(chunks)} Discord message(s). Dumping contents:")
    for i, chunk_lines in enumerate(chunks, start=1):
        print(f"[DRY RUN] --- Discord message {i}/{len(chunks)} ---")
        for line in chunk_lines:
            print(line, end="")
        print()


if __name__ == "__main__":
    try:
        main()
    except Exception as e:
        print(f"Failed to publish changelog to Discord: {e}", file=sys.stderr)
        exit(1)
