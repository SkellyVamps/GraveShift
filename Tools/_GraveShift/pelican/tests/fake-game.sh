#!/bin/bash
# SPDX-License-Identifier: AGPL-3.0-or-later
# Stands in for the game. The n-th start runs line n of the file "plan"; after the last line somebody presses Stop.
cd "$GRAVESHIFT_HOME" || exit 1
PATH=/usr/bin:/bin                                                          # nothing in here counts as a step of the script
T=update/trial
basename "$(dirname "$0")" >>runs
printf '%s\n' "$@" >arguments 2>/dev/null
env >environment 2>/dev/null
trap '{ echo SIGINT >>signals; } 2>/dev/null; exit 0' INT

up() { rm -f "$T/not-started"; }                                            # the first frame
proven() { up; rm -f "$T/not-proven"; }                                     # 10 minutes and one round
leave() { echo "update $1" >update/leaving; exit 0; }                       # shuts down for the update
stop() { kill -INT 0; /bin/sleep 5; }                                       # what the panel does: SIGINT to all
hang() { trap '' INT; while :; do /bin/sleep 0.1; done; }
power_cut() { kill -KILL 0; }

line=$(sed -n "$(wc -l <runs)p" plan)
eval "${line:-stop}"
