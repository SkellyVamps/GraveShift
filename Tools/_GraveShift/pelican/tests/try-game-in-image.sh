#!/bin/bash
# SPDX-License-Identifier: AGPL-3.0-or-later
#
# try-game.sh in the image of the live server, held as tightly as Pelican holds it, with the PostgreSQL of the owner's version from images.txt.
#
#   try-game-in-image.sh FOLDER graveshift-41 owner/repository
#
# Needs Docker. The two containers share a network that leads nowhere, not even to this machine.
set -euo pipefail
FILES=$(cd "$1" && pwd -P) TAG=$2 REPOSITORY=$3
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)
POSTGRES_VERSION=17
IMAGE=''
# shellcheck source=/dev/null
. "$HERE/../fetch-image.sh"
NAME=try-game-$$
WORK=$(mktemp -d "${TEST_FOLDER:-/tmp}/try-game-in-image.XXXXXX")
trap 'docker rm --force --volumes "$NAME" "$NAME-database" >/dev/null 2>&1 || true; rm -rf "${WORK:?}" 2>/dev/null || true' EXIT
trap 'exit 1' INT TERM

fetch_image "$(image panel)"
panel=$IMAGE
fetch_image "$(image "postgres-$POSTGRES_VERSION")"

# Without the argument for initdb the image lets everybody in from 127.0.0.1, and a wrong password would not be noticed.
POSTGRES_PASSWORD=$(openssl rand -hex 16) password=$(openssl rand -hex 16)
export POSTGRES_PASSWORD
docker run --detach --name "$NAME-database" --network none --env POSTGRES_PASSWORD --env POSTGRES_INITDB_ARGS=--auth-host=scram-sha-256 "$IMAGE" >/dev/null
for ((second = 0; second < 60; second++)); do
    docker exec "$NAME-database" pg_isready --quiet --host 127.0.0.1 2>/dev/null && break
    sleep 1
done
docker exec --interactive "$NAME-database" psql --username postgres --quiet --set ON_ERROR_STOP=1 <<<"create role game login createdb password '$password'" ||
    { echo "PostgreSQL does not start."; docker logs --tail 30 "$NAME-database"; exit 1; }

export TEST_POSTGRES=127.0.0.1:5432:game:$password
docker run --rm --name "$NAME" --network "container:$NAME-database" --user "$(id -u):$(id -g)" --read-only --tmpfs /tmp:rw,exec,nosuid,size=100m \
    --memory 6144m --cap-drop ALL --security-opt no-new-privileges --env TEST_POSTGRES --env TEST_FOLDER=/home/container --env DOTNET_ROOT=/usr/share/ \
    --volume "$WORK:/home/container" --volume "$FILES:/release:ro" --volume "$HERE/..:/scripts:ro" \
    --entrypoint /usr/bin/tini "$panel" -g -- bash /scripts/tests/try-game.sh /release "$TAG" "$REPOSITORY"
