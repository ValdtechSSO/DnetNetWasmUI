#!/usr/bin/env python3
"""Static file server for published NetWasm apps: correct MIME types, index.html fallback for deep links.

    serve_static.py <publish dir> [port] [base path]

With a base path such as /netwasm/ the files are served under it, as on datalnet.com/netwasm/: index.html gets that
<base href> (the publish's ShowcaseBasePath does the same), /netwasm redirects to /netwasm/ and other paths are 404.
"""
import http.server, os, re, sys, mimetypes, functools

mimetypes.add_type("text/javascript", ".mjs")
mimetypes.add_type("text/javascript", ".js")
mimetypes.add_type("application/wasm", ".wasm")
mimetypes.add_type("application/json", ".json")
mimetypes.add_type("text/css", ".css")

class Handler(http.server.SimpleHTTPRequestHandler):
    base = "/"

    def send_head(self):
        if self.base != "/":
            path, _, query = self.path.partition("?")
            if path == self.base[:-1]:
                self.send_response(301)
                self.send_header("Location", self.base + ("?" + query if query else ""))
                self.send_header("Content-Length", "0")
                self.end_headers()
                return None
            if not path.startswith(self.base):
                self.send_error(404)
                return None
            self.path = self.path[len(self.base) - 1:]
        path = self.translate_path(self.path)
        if os.path.isdir(path) or (not os.path.exists(path) and "." not in os.path.basename(self.path.split("?")[0])):
            self.path = "/index.html"
        if self.base != "/" and self.path.split("?")[0] == "/index.html":
            return self.send_index()
        return super().send_head()

    def send_index(self):
        with open(os.path.join(self.directory, "index.html"), encoding="utf-8") as f:
            html = re.sub(r'<base href="[^"]*" />', f'<base href="{self.base}" />', f.read(), count=1)
        body = html.encode("utf-8")
        self.send_response(200)
        self.send_header("Content-Type", "text/html; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        return _Body(body)

    def end_headers(self):
        self.send_header("Cache-Control", "no-store")
        super().end_headers()
    def log_message(self, fmt, *args):
        if os.environ.get("SERVE_QUIET") != "1":
            super().log_message(fmt, *args)

class _Body:
    """The file-like object send_head returns: do_GET copies it, do_HEAD only closes it."""
    def __init__(self, data):
        self.data = data
    def read(self, size=-1):
        data, self.data = self.data, b""
        return data
    def close(self):
        pass

def create_server(root, port, base="/"):
    if not (base.startswith("/") and base.endswith("/")):
        sys.exit(f"The base path must start and end with '/': {base}")
    http.server.ThreadingHTTPServer.allow_reuse_address = True
    # The page preloads ~15 modules at once; the default backlog of 5 resets some of those connections.
    http.server.ThreadingHTTPServer.request_queue_size = 128
    return http.server.ThreadingHTTPServer(("127.0.0.1", port), functools.partial(type("BaseHandler", (Handler,), {"base": base}), directory=root))

if __name__ == "__main__":
    root, port = sys.argv[1], int(sys.argv[2]) if len(sys.argv) > 2 else 8780
    base = sys.argv[3] if len(sys.argv) > 3 else "/"
    srv = create_server(root, port, base)
    print(f"serving {root} on http://127.0.0.1:{port}{base}", flush=True)
    srv.serve_forever()
