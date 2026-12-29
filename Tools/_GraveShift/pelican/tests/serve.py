# SPDX-License-Identifier: AGPL-3.0-or-later
"""Plays Discord and GitHub for run.sh, on localhost with TLS. The first part of an address names the folder of the test.

POST /api/webhooks/1/<test>  -> written to <folder>/<test>/discord, one line each. Answers what <test>/discord-status says (204).
GET  /<test>/...             -> <folder>/<test>/github/<last part>. <test>/github-mode changes how: see do_GET().
The same on a second port without encryption, for addresses that begin with http.
"""
import os
import ssl
import sys
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

folder, certificate, port_file = sys.argv[1:4]


def read(path, default):
    try:
        with open(path, encoding="utf-8") as f:
            return f.read().strip() or default
    except FileNotFoundError:
        return default


class Handler(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.0"

    def log_message(self, *_):
        pass

    def answer(self, status, headers=(), body=b""):
        self.send_response(status)
        for name, value in headers:
            self.send_header(name, value)
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def do_POST(self):
        test = os.path.join(folder, os.path.basename(self.path))
        body = self.rfile.read(int(self.headers["Content-Length"])).decode()
        status = read(os.path.join(test, "discord-status"), "204")
        if status == "silent":
            time.sleep(3)
            return
        if status.startswith("2"):
            with open(os.path.join(test, "discord"), "a", encoding="utf-8") as f:
                f.write(self.headers["Host"] + " " + body + "\n")
        else:
            with open(os.path.join(test, "discord-refused"), "a", encoding="utf-8") as f:
                f.write(body + "\n")
        self.answer(int(status))

    def do_GET(self):
        parts = self.path.strip("/").split("/")
        test = os.path.join(folder, parts[0])
        with open(os.path.join(test, "requests"), "a", encoding="utf-8") as f:
            f.write(f"{self.headers['Host']} {self.headers.get('Range', '-')} {parts[-1]}\n")
        mode = read(os.path.join(test, "github-mode"), "")
        if self.headers["Host"].startswith("github.com") and mode != "direct":
            scheme = "http" if mode == "plain-redirect" else "https"
            self.answer(302, [("Location", f"{scheme}://release-assets.githubusercontent.com{self.path}")])
            return
        try:
            with open(os.path.join(test, "github", parts[-1]), "rb") as f:
                data = f.read()
        except FileNotFoundError:
            self.answer(404)
            return
        start = 0
        if self.headers.get("Range") and mode != "no-ranges":
            start = int(self.headers["Range"].split("=")[1].split("-")[0])
            self.send_response(206)
            self.send_header("Content-Range", f"bytes {start}-{len(data) - 1}/{len(data)}")
        else:
            self.send_response(200)
        if mode != "no-length":
            self.send_header("Content-Length", str(len(data) - start))
        self.end_headers()
        if mode == "break-once":                    # half of it, then the line is dead. The next request works
            os.unlink(os.path.join(test, "github-mode"))
            self.wfile.write(data[start:start + (len(data) - start) // 2])
        elif mode == "break":
            self.wfile.write(data[start:start + 1000])
        elif mode == "slow":
            self.wfile.write(data[start:start + 200000])
            self.wfile.flush()
            time.sleep(20)
        else:
            self.wfile.write(data[start:])


plain = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
plain.daemon_threads = True
threading.Thread(target=plain.serve_forever, daemon=True).start()
with open(port_file + "-plain", "w", encoding="utf-8") as f:
    f.write(str(plain.server_port))

server = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
server.daemon_threads = True
context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
context.load_cert_chain(certificate)
server.socket = context.wrap_socket(server.socket, server_side=True, do_handshake_on_connect=False)
with open(port_file + ".tmp", "w", encoding="utf-8") as f:
    f.write(str(server.server_port))
os.rename(port_file + ".tmp", port_file)
server.serve_forever()
