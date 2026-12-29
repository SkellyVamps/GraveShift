#!/bin/bash
# SPDX-License-Identifier: AGPL-3.0-or-later
# Stands in for pg_dump where no real database is needed. The file "dump-mode" says how it goes wrong.
root=${LD_LIBRARY_PATH%%/versions/*}
printf '%s\n' "$@" "PASSWORD $PGPASSWORD" "SSL $PGSSLMODE $PGSSLROOTCERT" "SERVER $PGUSER@$PGHOST:$PGPORT/$PGDATABASE" >"$root/dump-arguments"
compgen -e PG | sort >"$root/dump-variables"
mode=$(cat "$root/dump-mode" 2>/dev/null)
[[ $mode == refuse ]] && { echo 'pg_dump: error: aborting because of server version mismatch' >&2; exit 1; }
[[ $mode == hang ]] && { trap '' INT; while :; do /bin/sleep 0.1; done; }
[[ $mode == wait ]] && { : >"$root/dumping"; /bin/sleep 20; }
echo 'CREATE TABLE public.admin ();'
echo 'COPY public."__EFMigrationsHistory" ("MigrationId", "ProductVersion") FROM stdin;'
printf '20260101000000_One\t10\n'
[[ $mode == half ]] && exit 0
[[ $mode == late-error ]] && { echo 'ERROR: secret row of a player' >&2; exit 1; }
printf '\\.\n\n--\n-- PostgreSQL database dump complete\n--\n\n'
