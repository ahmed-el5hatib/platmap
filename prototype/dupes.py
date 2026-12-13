"""Platmap duplicate finder. Read-only: opens files, never changes one.

Two stages, because hashing everything is wasteful:
  1. group every file by exact byte size
  2. for each size group, hash the first 64 KB; only survivors get a full hash
Files above max_full_bytes are reported as "head-only" rather than claimed exact.
"""
import hashlib
import os
import time
from collections import defaultdict

SKIP = {"/proc", "/sys", "/dev", "/run"}


def collect(root):
    files = []
    stack = [root]
    while stack:
        d = stack.pop()
        try:
            with os.scandir(d) as it:
                for e in it:
                    try:
                        if e.is_symlink():
                            continue
                        if e.is_dir(follow_symlinks=False):
                            if e.path not in SKIP:
                                stack.append(e.path)
                        elif e.is_file(follow_symlinks=False):
                            st = e.stat(follow_symlinks=False)
                            if st.st_size > 0:
                                files.append((st.st_size, e.path))
                    except OSError:
                        continue
        except OSError:
            continue
    return files


def _head(path, n=65536):
    h = hashlib.blake2b(digest_size=16)
    with open(path, "rb") as fh:
        h.update(fh.read(n))
    return h.hexdigest()


def _full(path):
    h = hashlib.blake2b(digest_size=16)
    with open(path, "rb") as fh:
        for chunk in iter(lambda: fh.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def find_duplicates(root, min_size=4096, max_full_bytes=64 << 20, budget_seconds=40.0, progress=None):
    t0 = time.time()
    if progress:
        progress("walking " + root)
    files = collect(root)

    by_size = defaultdict(list)
    for size, path in files:
        by_size[size].append(path)

    candidates = [(s, ps) for s, ps in by_size.items() if len(ps) > 1 and s >= min_size]
    candidates.sort(key=lambda x: -(x[0] * len(x[1])))

    if progress:
        progress("hashing %d size groups" % len(candidates))

    groups = []
    hashed = 0
    truncated = False
    for size, paths in candidates:
        if time.time() - t0 > budget_seconds:
            truncated = True
            break
        stage = defaultdict(list)
        for p in paths:
            try:
                stage[_head(p)].append(p)
                hashed += 1
            except OSError:
                continue
        for head_key, same_head in stage.items():
            if len(same_head) < 2:
                continue
            if size <= max_full_bytes:
                final = defaultdict(list)
                for p in same_head:
                    if time.time() - t0 > budget_seconds:
                        truncated = True
                        break
                    try:
                        final[_full(p)].append(p)
                    except OSError:
                        continue
                for digest, same in final.items():
                    if len(same) > 1:
                        groups.append({"size": size, "hash": digest, "paths": sorted(same), "confidence": "exact"})
            else:
                groups.append({"size": size, "hash": head_key, "paths": sorted(same_head), "confidence": "head-only"})

    groups.sort(key=lambda g: -g["size"] * (len(g["paths"]) - 1))
    wasted = sum(g["size"] * (len(g["paths"]) - 1) for g in groups if g["confidence"] == "exact")

    return {
        "root": root,
        "groups": groups[:400],
        "totalGroups": len(groups),
        "wasted": wasted,
        "filesScanned": len(files),
        "candidateGroups": len(candidates),
        "hashed": hashed,
        "seconds": round(time.time() - t0, 2),
        "truncated": truncated,
    }


if __name__ == "__main__":
    import json
    import sys

    root = sys.argv[1] if len(sys.argv) > 1 else "/"
    res = find_duplicates(root, progress=lambda m: print("  " + m, file=sys.stderr))
    print(json.dumps({k: v for k, v in res.items() if k != "groups"}, indent=2))
    for g in res["groups"][:10]:
        print(f"{g['size']/1e6:8.2f} MB x{len(g['paths'])}  {g['paths'][0]}")
