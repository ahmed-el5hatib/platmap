"""Platmap scanner, read-only, parallel. Same tree and JSON shape as scan.py."""
import json, os, sys, time
from concurrent.futures import ThreadPoolExecutor

SKIP = {"/proc", "/sys", "/dev", "/run", "/tmp/.X11-unix"}

def entry(name, path):
    return {"name": name, "path": path, "size": 0, "children": []}

def walk(path, node):
    files = 0
    try:
        with os.scandir(path) as it:
            entries = list(it)
    except (PermissionError, OSError):
        node["denied"] = True
        return 0
    for e in entries:
        if e.path in SKIP:
            continue
        try:
            if e.is_symlink():
                continue
            if e.is_dir(follow_symlinks=False):
                child = entry(e.name, e.path)
                node["children"].append(child)
                files += walk(e.path, child)
                node["size"] += child["size"]
            elif e.is_file(follow_symlinks=False):
                st = e.stat(follow_symlinks=False)
                files += 1
                node["size"] += st.st_size
        except OSError:
            continue
    return files

def scan(root):
    t0 = time.time()
    root = os.path.abspath(root)
    node = entry(os.path.basename(root) or root, root)
    subs = []
    with os.scandir(root) as it:
        for e in it:
            if e.path in SKIP or e.is_symlink():
                continue
            try:
                if e.is_dir(follow_symlinks=False):
                    subs.append(e)
                elif e.is_file(follow_symlinks=False):
                    node["size"] += e.stat(follow_symlinks=False).st_size
            except OSError:
                pass
    children = [entry(e.name, e.path) for e in subs]
    with ThreadPoolExecutor(max_workers=16) as pool:
        counts = list(pool.map(lambda c: walk(c["path"], c), children))
    for c in children:
        node["children"].append(c)
        node["size"] += c["size"]
    node["children"].sort(key=lambda c: -c["size"])
    return node, {"files": sum(counts), "seconds": round(time.time() - t0, 2)}

if __name__ == "__main__":
    root = sys.argv[1] if len(sys.argv) > 1 else "/"
    tree, stats = scan(root)
    print(f"{root}: {tree['size']/1e9:.2f} GB in {stats['files']:,} files, {stats['seconds']}s")
    for c in tree["children"][:8]:
        print(f"  {c['size']/1e9:8.2f} GB  {c['name']}")
    if "--out" in sys.argv:
        with open(sys.argv[sys.argv.index("--out") + 1], "w") as fh:
            json.dump({"root": root, "tree": tree, "stats": stats}, fh)
