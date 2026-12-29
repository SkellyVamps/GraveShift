#!/bin/bash
# SPDX-License-Identifier: AGPL-3.0-or-later
#
# GraveShift: takes pg_dump, psql, their library and the licences out of the PostgreSQL images in images.txt, for the release workflow.
#
#   postgres-programs.sh FOLDER     makes FOLDER/<major>/{pg_dump,psql,libpq.so.5,LICENSE.txt,LICENSE-libpq.txt}
#
# Nothing in the images is run. They are deleted again, because the disk of the workflow is small.
set -euo pipefail
IMAGES=$(dirname "${BASH_SOURCE[0]}")/images.txt
FOLDER=${1:?a folder}

# The second address is a copy of the same images. The checksum in the name makes sure that it is the same.
fetch() {
    local source
    for source in '' public.ecr.aws/docker/library/ '' public.ecr.aws/docker/library/; do
        IMAGE=$source$1
        docker pull --quiet --platform linux/amd64 "$IMAGE" && return 0
        sleep 5
    done
    return 1
}

while read -r name image; do
    [[ $name =~ ^postgres-([0-9]+)$ ]] || continue
    major=${BASH_REMATCH[1]}
    [[ $image =~ ^postgres:$major-trixie@sha256:[0-9a-f]{64}$ ]] || { echo "Wrong line in images.txt: $name $image"; exit 1; }
    fetch "$image"
    container=$(docker create --platform linux/amd64 "$IMAGE")
    mkdir -p "$FOLDER/$major"
    # -L: some of these are links
    docker cp -L "$container:/usr/lib/postgresql/$major/bin/pg_dump" "$FOLDER/$major/pg_dump"
    docker cp -L "$container:/usr/lib/postgresql/$major/bin/psql" "$FOLDER/$major/psql"
    docker cp -L "$container:/usr/lib/x86_64-linux-gnu/libpq.so.5" "$FOLDER/$major/libpq.so.5"
    docker cp -L "$container:/usr/share/doc/postgresql-client-$major/copyright" "$FOLDER/$major/LICENSE.txt"
    docker cp -L "$container:/usr/share/doc/libpq5/copyright" "$FOLDER/$major/LICENSE-libpq.txt"
    docker rm "$container" >/dev/null
    docker image rm "$IMAGE" >/dev/null || true
    echo "PostgreSQL $major: $(du -sk "$FOLDER/$major" | cut -f 1) KB"
done <"$IMAGES"
