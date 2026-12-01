#!/usr/bin/env python3
"""Packs the freshly compiled Ranks HUD resources into one Workshop package file (VPK v2, data inside the _dir file).

    python tools/pack_vpk.py --compiled <game/csgo_addons/<staging>> --out <upload dir>/<workshop id>_dir.vpk

Only the compiled URIs listed in addon/manifest.json are packed (nothing else from the staging folder), in sorted order, so the same compile
gives the same package. Same layout as the earlier uploads of Workshop 3828540527: archive index 0x7fff, no preload, standard 48-byte other-MD5 section.
Afterwards run `python tools/check_vpk.py <out> --compiled <same dir>`; a local package is still not evidence of Steam delivery.
"""
import argparse, hashlib, json, pathlib, struct, sys, zlib

BASE = pathlib.Path(__file__).resolve().parents[1]


def pack(files):
    """files: {uri: bytes}. Returns the bytes of a VPK v2 directory file holding all data."""
    tree, blob = bytearray(), bytearray()
    groups = {}
    for uri in sorted(files):
        p = pathlib.PurePosixPath(uri)
        groups.setdefault(p.suffix[1:] or ' ', {}).setdefault(str(p.parent) if str(p.parent) != '.' else ' ', []).append((p.stem, files[uri]))
    for ext in sorted(groups):
        tree += ext.encode() + b'\0'
        for folder in sorted(groups[ext]):
            tree += folder.encode() + b'\0'
            for name, data in groups[ext][folder]:
                tree += name.encode() + b'\0' + struct.pack('<IHHIIH', zlib.crc32(data) & 0xffffffff, 0, 0x7fff, len(blob), len(data), 0xffff)
                blob += data
            tree += b'\0'
        tree += b'\0'
    tree += b'\0'
    header = struct.pack('<IIIIIII', 0x55AA1234, 2, len(tree), len(blob), 0, 48, 0)
    checksums = hashlib.md5(tree).digest() + hashlib.md5(b'').digest()
    prefix = bytes(header + tree + blob + checksums)
    return prefix + hashlib.md5(prefix).digest()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--compiled', required=True)
    ap.add_argument('--out', required=True)
    a = ap.parse_args()
    root, out = pathlib.Path(a.compiled), pathlib.Path(a.out)
    manifest = json.loads((BASE / 'addon' / 'manifest.json').read_text(encoding='utf-8'))
    uris = sorted(f['compiled_uri'] for f in manifest['files'] if f['compiled_uri'])
    missing = [u for u in uris if not (root / u).is_file() or (root / u).stat().st_size == 0]
    if missing:
        print('missing compiled resources:', missing); return 2
    if out.exists():
        print('refusing to overwrite', out); return 2
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_bytes(pack({u: (root / u).read_bytes() for u in uris}))
    print(json.dumps({'vpk': str(out), 'entries': len(uris), 'bytes': out.stat().st_size, 'revision': manifest['revision']}))
    return 0


if __name__ == '__main__':
    sys.exit(main())
