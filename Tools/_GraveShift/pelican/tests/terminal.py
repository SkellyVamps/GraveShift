# SPDX-License-Identifier: AGPL-3.0-or-later
"""Runs a command in a terminal of its own, like the panel does: terminal.py LOG "text to wait for" "keys to send" ... -- COMMAND...

Keys: \\x03 is Stop. Ends with the code of the command, or with 99 after 40 seconds.
"""
import os
import pty
import select
import signal
import sys
import time

split = sys.argv.index("--")
log, steps, command = sys.argv[1], sys.argv[2:split], sys.argv[split + 1:]
pairs = [(steps[i].encode(), steps[i + 1].encode().decode("unicode_escape").encode()) for i in range(0, len(steps), 2)]

pid, terminal = pty.fork()
if pid == 0:
    signal.signal(signal.SIGINT, signal.SIG_DFL)
    os.execvp(command[0], command)

seen, end = b"", time.time() + 40
with open(log, "ab") as out:
    while time.time() < end:
        if select.select([terminal], [], [], 0.2)[0]:
            try:
                data = os.read(terminal, 65536)
            except OSError:
                break
            if not data:
                break
            out.write(data)
            seen += data
        while pairs and pairs[0][0] in seen:
            seen = seen.split(pairs[0][0], 1)[1]
            os.write(terminal, pairs.pop(0)[1])
    else:
        os.killpg(pid, signal.SIGKILL)
        os.waitpid(pid, 0)
        sys.exit(99)
sys.exit(os.waitstatus_to_exitcode(os.waitpid(pid, 0)[1]) % 256)
