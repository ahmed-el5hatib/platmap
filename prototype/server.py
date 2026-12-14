"""Platmap local server: serves the map UI and a read-only scan API.

Run:  python3 server.py [root] [--port 8765]
The scan is read-only and cached to a JSON file; nothing here writes to the tree.
"""
import json, os, sys, threading, time
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import urlparse, parse_qs

HERE = os.path.dirname(os.path.abspath(__file__))
UI = os.path.join(HERE, "ui")
sys.path.insert(0, HERE)
from scan import scan  # noqa: E402
from dupes import find_duplicates  # noqa: E402

CLI = os.path.join(HERE, "csharp", "Platmap.Cli", "bin", "Release", "net8.0", "Platmap.Cli.dll")
CACHE = "/tmp/platmap-cache.json"
DUPES = "/tmp/platmap-dupes.json"
STATE = {"tree": None, "stats": None, "root": "/", "started": 0.0, "running": False,
         "index": None, "dupes": None, "dupesRunning": False, "dupesMsg": "", "dupesRoot": None}
LOCK = threading.Lock()


def run_scan(root):
    with LOCK:
        STATE["running"] = True
    t0 = time.time()
    tree, stats = scan(root, min_bytes=0)
    try:
        with open(CACHE, "w") as fh:
            json.dump({"root": root, "tree": tree, "stats": stats}, fh)
    except OSError:
        pass
    with LOCK:
        STATE.update(tree=tree, stats=stats, root=root, started=t0, running=False)


def build_index(node, out=None):
    """path -> (subtree size, number of direct children). Used by the folder view."""
    if out is None:
        out = {}
    out[node["path"]] = (node["size"], len(node.get("children", [])))
    for c in node.get("children", []):
        build_index(c, out)
    return out


def path_index():
    with LOCK:
        if STATE["index"] is None and STATE["tree"] is not None:
            STATE["index"] = build_index(STATE["tree"])
        return STATE["index"] or {}


def listing(path):
    """Live read of one folder. Sizes for subfolders come from the scan index."""
    idx = path_index()
    entries = []
    try:
        with os.scandir(path) as it:
            for e in it:
                try:
                    st = e.stat(follow_symlinks=False)
                    if e.is_symlink():
                        kind, size, items = "link", st.st_size, 0
                    elif e.is_dir(follow_symlinks=False):
                        kind = "dir"
                        size, items = idx.get(e.path, (0, 0))
                    else:
                        kind, size, items = "file", st.st_size, 0
                except OSError:
                    continue
                entries.append({"name": e.name, "path": e.path, "kind": kind,
                                "size": size, "items": items, "mtime": st.st_mtime})
    except PermissionError:
        return None
    except OSError:
        return None
    entries.sort(key=lambda x: (x["kind"] != "dir", -x["size"]))
    return entries


def run_cli(*args, timeout=180):
    """The safety-critical path lives in the C# core. The interface never reimplements it."""
    import subprocess
    dotnet = os.path.expanduser("~/.dotnet/dotnet")
    if not os.path.exists(dotnet):
        dotnet = "dotnet"
    cmd = [dotnet, CLI] + [str(a) for a in args]
    try:
        proc = subprocess.run(cmd, capture_output=True, text=True, timeout=timeout)
    except FileNotFoundError:
        return {"error": "the core is not built; run dotnet build csharp/Platmap.Cli"}
    except subprocess.TimeoutExpired:
        return {"error": "the core timed out"}
    out = proc.stdout.strip()
    try:
        return json.loads(out) if out else {"error": proc.stderr.strip() or "no output"}
    except ValueError:
        return {"error": proc.stderr.strip() or out[:400]}


def run_dupes(root):
    with LOCK:
        STATE.update(dupesRunning=True, dupesMsg="starting", dupesRoot=root)
    def progress(msg):
        with LOCK:
            STATE["dupesMsg"] = msg
    try:
        res = find_duplicates(root, progress=progress)
    except Exception as exc:  # keep the server alive
        with LOCK:
            STATE.update(dupesRunning=False, dupesMsg="failed: %s" % exc)
        return
    try:
        with open(DUPES, "w") as fh:
            json.dump(res, fh)
    except OSError:
        pass
    with LOCK:
        STATE.update(dupes=res, dupesRunning=False, dupesMsg="done", dupesRoot=root)


def slim(node, depth=0, max_depth=6):
    """Trim the tree for the wire: sizes only, deep enough to draw."""
    out = {"name": node["name"], "path": node["path"], "size": node["size"], "denied": node.get("denied", False)}
    kids = sorted(node.get("children", []), key=lambda c: -c["size"])
    if depth < max_depth and kids:
        out["children"] = [slim(k, depth + 1, max_depth) for k in kids[:400]]
    return out


class Handler(SimpleHTTPRequestHandler):
    def __init__(self, *a, **kw):
        super().__init__(*a, directory=UI, **kw)

    def log_message(self, *a):
        pass

    def _json(self, obj, code=200):
        body = json.dumps(obj).encode()
        self.send_response(code)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        u = urlparse(self.path)
        if u.path == "/api/tree":
            with LOCK:
                if STATE["tree"] is None:
                    return self._json({"state": "empty"})
                return self._json({"state": "done", "root": STATE["root"], "stats": STATE["stats"],
                                   "tree": slim(STATE["tree"])})
        if u.path == "/api/list":
            p = parse_qs(u.query).get("path", [""])[0]
            if not p:
                return self._json({"error": "path required"}, 400)
            rows = listing(p)
            if rows is None:
                return self._json({"error": "cannot read folder", "path": p}, 403)
            return self._json({"path": p, "entries": rows, "count": len(rows)})
        if u.path == "/api/cleanup/plan":
            root = parse_qs(u.query).get("root", [STATE["root"]])[0]
            plan = run_cli("plan", root, "/tmp/platmap-plan.json")
            return self._json(plan)
        if u.path == "/api/cleanup/apply":
            q = parse_qs(u.query)
            root = q.get("root", [STATE["root"]])[0]
            result = run_cli("apply", root, "/tmp/platmap-plan.json")
            return self._json(result)
        if u.path == "/api/bin":
            root = parse_qs(u.query).get("root", [STATE["root"]])[0]
            return self._json(run_cli("bin", root))
        if u.path == "/api/bin/restore":
            q = parse_qs(u.query)
            root = q.get("root", [STATE["root"]])[0]
            entry = q.get("id", [""])[0]
            if not entry:
                return self._json({"error": "id required"}, 400)
            return self._json(run_cli("restore", root, entry))
        if u.path == "/api/duplicates":
            q = parse_qs(u.query)
            root = q.get("root", [STATE["root"]])[0]
            refresh = q.get("refresh", ["0"])[0] == "1"
            with LOCK:
                have, running, res, msg = STATE["dupes"], STATE["dupesRunning"], STATE["dupes"], STATE["dupesMsg"]
                same_root = STATE["dupesRoot"] == root
            if refresh and not running:
                threading.Thread(target=run_dupes, args=(root,), daemon=True).start()
                return self._json({"state": "running", "message": "starting"})
            if running:
                return self._json({"state": "running", "message": msg})
            if res is not None and same_root:
                return self._json({"state": "done", **res})
            return self._json({"state": "idle"})
        if u.path == "/api/status":
            with LOCK:
                return self._json({"running": STATE["running"], "root": STATE["root"],
                                   "stats": STATE["stats"]})
        if u.path == "/api/scan":
            root = parse_qs(u.query).get("root", ["/"])[0]
            threading.Thread(target=run_scan, args=(root,), daemon=True).start()
            return self._json({"state": "scanning", "root": root})
        return super().do_GET()


if __name__ == "__main__":
    root = sys.argv[1] if len(sys.argv) > 1 and not sys.argv[1].startswith("-") else "/"
    port = 8765
    if "--port" in sys.argv:
        port = int(sys.argv[sys.argv.index("--port") + 1])
    cached = None
    try:
        with open(CACHE) as fh:
            cached = json.load(fh)
    except (OSError, ValueError):
        cached = None
    if cached and cached.get("root") == root:
        STATE.update(tree=cached["tree"], stats=cached["stats"], root=root, index=None)
        print(f"Platmap on http://127.0.0.1:{port}  cached scan of {root}")
    else:
        threading.Thread(target=run_scan, args=(root,), daemon=True).start()
    try:
        with open(DUPES) as fh:
            d = json.load(fh)
        if d.get("root") == root:
            STATE.update(dupes=d, dupesRoot=root, dupesMsg="done")
    except (OSError, ValueError):
        pass
        print(f"Platmap on http://127.0.0.1:{port}  scanning {root}")
    ThreadingHTTPServer(("127.0.0.1", port), Handler).serve_forever()
