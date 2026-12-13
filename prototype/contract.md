# Scan contract

Both backends write the same JSON. The UI reads only this.

    {
      "root": "/",
      "stats": { "files": 162187, "seconds": 4.56, "denied": ["/var/lib/redis"] },
      "tree": {
        "name": "/", "path": "/", "size": 8324263936,
        "children": [
          { "name": "usr", "path": "/usr", "size": 6606044855, "children": [ ... ] }
        ]
      }
    }

Rules both backends must keep:

- `size` is the sum of every file under the node, in bytes, including files that
  are not listed as children (only the first N are sent).
- A folder that cannot be read sets `denied: true` and contributes nothing. It is
  never silently treated as zero without the flag.
- Symlinks and junctions are not followed and are not counted.
- `stats.denied` lists the paths that could not be read, so the UI can name them.
- Children are sorted by size, largest first.
- The backend never writes to the scanned tree. The contract has no mutation call.
