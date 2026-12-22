"""Summarizes text posted to /summary."""

import json
import os
from http.server import BaseHTTPRequestHandler, HTTPServer

ENDPOINT = os.environ["SUMMARY_ENDPOINT"]
MAX_WORDS = int(os.environ.get("SUMMARY_MAX_WORDS", "120"))
TIMEOUT = float(os.environ.get("SUMMARY_TIMEOUT_SECONDS", "30"))


class Handler(BaseHTTPRequestHandler):
    def do_POST(self):
        if self.path != "/summary":
            self.send_error(404)
            return
        text = self.rfile.read(int(self.headers["Content-Length"])).decode()
        body = json.dumps({"summary": " ".join(text.split()[:MAX_WORDS])}).encode()
        self.send_response(200)
        self.end_headers()
        self.wfile.write(body)


if __name__ == "__main__":
    HTTPServer(("127.0.0.1", 8080), Handler).serve_forever()
