#!/bin/bash
# SPDX-License-Identifier: AGPL-3.0-or-later
#
# GraveShift: gets container images from images.txt, for the release workflow. Not a program: read it in with ". fetch-image.sh".

# image NAME: the line NAME of images.txt without its name.
image() { awk -v name="$1" '$1 == name { print $2 }' "$(dirname "${BASH_SOURCE[0]}")/images.txt"; }

# fetch_image ADDRESS: afterwards IMAGE is the name under which it is there. The images of Docker have a second address with a copy of them.
# The checksum in the name makes sure that it is the same.
fetch_image() {
    local source copy=public.ecr.aws/docker/library/
    [[ $1 == *@sha256:* ]] || return 1
    [[ $1 == */* ]] && copy=''
    for source in '' "$copy" '' "$copy"; do
        IMAGE=$source$1
        docker pull --quiet --platform linux/amd64 "$IMAGE" && return 0
        sleep 5
    done
    return 1
}
