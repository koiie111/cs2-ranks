#!/usr/bin/env python3
"""Checks that a Workshop package (…_dir.vpk) really contains the Ranks HUD addon, not just the loose files next to it.

    python tools/check_vpk.py <path/to/NNN_dir.vpk> [--compiled <game/csgo_addons/ranks_hud_review_20261201>]

Without --compiled: all required resources listed in addon/manifest.json must be present.
With --compiled: the CRC32 of every entry must equal the CRC32 of the freshly compiled file (a stale or partial publish fails).
Loose files on disk prove nothing about a published package (see the 4illEvents incident of 15.10.2026), so run this on the downloaded VPK.
Reads VPK v1/v2 directory trees only; never writes anything.
"""
import hashlib, json, pathlib, struct, sys, zlib

BASE = pathlib.Path(__file__).resolve().parents[1]


def read_dir(path):
    data = pathlib.Path(path).read_bytes()
    sig, ver = struct.unpack_from('<II', data, 0)
    if sig != 0x55AA1234 or ver not in (1, 2):
        raise ValueError(f'not a VPK v1/v2 directory file (signature {sig:#x}, version {ver})')
    tree_size = struct.unpack_from('<I', data, 8)[0]
    pos = 12 if ver == 1 else 28
    end = pos + tree_size
    if ver == 2:
        blob_size, archive_md5_size, other_md5_size, signature_size = struct.unpack_from('<IIII',data,12)
        checksum_start = end + blob_size + archive_md5_size
        if other_md5_size != 48 or checksum_start + 48 + signature_size != len(data):
            raise ValueError('missing/invalid VPK v2 other-MD5 section')
        expected = hashlib.md5(data[pos:end]).digest() + hashlib.md5(data[end+blob_size:checksum_start]).digest()
        if data[checksum_start:checksum_start+32] != expected or data[checksum_start+32:checksum_start+48] != hashlib.md5(data[:checksum_start+32]).digest():
            raise ValueError('invalid VPK v2 MD5 checksums')
    entries = {}

    def cstr():
        nonlocal pos
        stop = data.index(b'\0', pos)
        s = data[pos:stop].decode('utf-8', 'replace'); pos = stop + 1
        return s

    while pos < end:
        ext = cstr()
        if not ext: break
        while pos < end:
            folder = cstr()
            if not folder: break
            while pos < end:
                name = cstr()
                if not name: break
                crc, preload, archive, offset, length, term = struct.unpack_from('<IHHIIH', data, pos); pos += 18
                preload_data = data[pos:pos + preload]; pos += preload
                key = ('' if folder == ' ' else folder + '/') + name + ('' if ext == ' ' else '.' + ext)
                if term != 0xffff or key in entries:
                    raise ValueError('invalid terminator or duplicate VPK entry: ' + key)
                if archive != 0x7fff:
                    raise ValueError('expected an embedded archive: ' + key)
                payload_start = end + offset
                payload = preload_data + data[payload_start:payload_start + length]
                if len(payload) != length + preload or zlib.crc32(payload) & 0xffffffff != crc:
                    raise ValueError('corrupt VPK payload: ' + key)
                entries[key] = {'crc': crc, 'archive': archive, 'length': length + preload, 'preload': preload_data}
    return entries


def required():
    manifest = json.loads((BASE / 'addon' / 'manifest.json').read_text(encoding='utf-8'))
    return sorted(f['compiled_uri'] for f in manifest['files'] if f['compiled_uri'])


def check(vpk, compiled=None):
    problems = []
    entries = read_dir(vpk)
    if set(entries) != set(required()):
        problems.append("VPK entries differ from the manifest")
    for uri in required():
        e = entries.get(uri)
        if e is None:
            problems.append(f'missing in VPK: {uri}'); continue
        if e['length'] == 0:
            problems.append(f'empty entry: {uri}')
        if compiled is not None:
            f = pathlib.Path(compiled) / uri
            if not f.is_file():
                problems.append(f'no compiled file to compare: {uri}')
            elif zlib.crc32(f.read_bytes()) & 0xffffffff != e['crc']:
                problems.append(f'CRC differs from the freshly compiled file: {uri}')
    return problems, len(entries)


def main(argv):
    if not argv or argv[0].startswith('-'):
        print(__doc__); return 2
    compiled = argv[argv.index('--compiled') + 1] if '--compiled' in argv else None
    problems, total = check(argv[0], compiled)
    if problems:
        print('\n'.join('FAIL ' + p for p in problems)); return 1
    print(f'vpk ok: all {len(required())} resources present{" with matching CRC" if compiled else ""} ({total} entries in the package)')
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
