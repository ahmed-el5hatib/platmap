"""Platmap scanner, read-only.

Walks a directory tree and builds the size tree the map draws. Never writes,
never follows a symlink or junction, counts every unreadable folder instead of
treating it as zero, and reports progress while it runs.

Usage: python3 scan.py <root> [--out tree.json] [--min-bytes N]
"""
import argparse, json, os, sys, time

SKIP={"/proc","/sys","/dev","/run","/tmp/.X11-unix"}

def scan(root, min_bytes=0, progress_every=20000):
    root = os.path.abspath(root)
    started = time.time()
    denied, files, total = [], 0, 0
    node = {"name": os.path.basename(root) or root, "path": root, "size": 0, "children": []}

    def walk(path, entry):
        nonlocal files, total
        try:
            with os.scandir(path) as it:
                entries = list(it)
        except PermissionError:
            denied.append(path)
            entry["denied"] = True
            return
        except OSError as exc:
            denied.append(f"{path} ({exc.__class__.__name__})")
            entry["denied"] = True
            return
        for e in entries:
            try:
                if e.path in SKIP:
                    continue
                if e.is_symlink() or (hasattr(e, "is_junction") and e.is_junction()):
                    continue
                if e.is_dir(follow_symlinks=False):
                    child = {"name": e.name, "path": e.path, "size": 0, "children": []}
                    entry["children"].append(child)
                    walk(e.path, child)
                    entry["size"] += child["size"]
                elif e.is_file(follow_symlinks=False):
                    st = e.stat(follow_symlinks=False)
                    files += 1
                    total += st.st_size
                    if st.st_size >= min_bytes:
                        entry["children"].append({"name": e.name, "path": e.path, "size": st.st_size, "children": []})
                    entry["size"] += st.st_size
                    if files % progress_every == 0:
                        print(f"  {files:,} files, {total/1e9:.2f} GB, {time.time()-started:.1f}s", file=sys.stderr)
            except OSError:
                continue

    walk(root, node)
    node["children"].sort(key=lambda c: -c["size"])
    for c in node["children"]:
        c["children"].sort(key=lambda g: -g["size"])
    return node, {"files": files, "bytes": total, "denied": denied, "seconds": round(time.time()-started, 2)}

def human(n):
    for unit in ("B", "KB", "MB", "GB", "TB"):
        if n < 1024 or unit == "TB":
            return f"{n:.1f} {unit}"
        n /= 1024

if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("root")
    ap.add_argument("--out", default="")
    ap.add_argument("--min-bytes", type=int, default=0)
    a = ap.parse_args()
    tree, stats = scan(a.root, a.min_bytes)
    print(f"{tree['path']}: {human(tree['size'])} in {stats['files']:,} files, {len(stats['denied'])} folders unreadable, {stats['seconds']}s")
    for c in tree["children"][:10]:
        print(f"  {human(c['size']):>10}  {c['name']}")
    if stats["denied"][:3]:
        print("  unreadable:", *stats["denied"][:3], sep="\n    ")
    if a.out:
        with open(a.out, "w", encoding="utf-8") as fh:
            json.dump({"tree": tree, "stats": stats}, fh)
        print("wrote", a.out)
