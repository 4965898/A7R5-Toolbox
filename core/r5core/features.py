"""Four independent functional overlays on the 4.44 layout. Offsets are file offsets."""

import struct
from .patches import ROOT, build
from .format import (
    AP,
    P3,
    P5,
    P8,
    P15,
    SUMS,
    USR,
    NAB,
    FatImage,
    reader,
    require,
    sha,
    read,
    read_json,
)
from .rules import adam_image, cp_config, dmm, AP_EDITS, template
from .transform import checksum, cp_image, usr
import zlib

AUTO, ASPECT, LOOK, LENS = 1, 2, 4, 8
ALL = 15


def ranges():
    groups = {}
    for line in (ROOT / "features.txt").read_text().splitlines():
        if line.startswith("# "):
            dest = groups[line[2:]] = []
        else:
            start, length = (int(v, 16) for v in line.split())
            dest.append((start, length))
    return groups


MAP = ranges()


def copy(dst, src, regions):
    for start, length in regions:
        end = start + length
        require(0 <= start < end <= min(len(src), len(dst)), "功能区间越界")
        dst[start:end] = src[start:end]


def cp_program(stock, full, mask):
    out = bytearray(full)
    if not mask & AUTO:
        copy(out, stock, MAP["cp_auto"])
        # Before Auto, the end of this page held a second copy of the curve.
        out[0xAE7E9C:0xAE7FE4] = full[0x10CA31C:0x10CA464]
        copy(out, stock, [(0xAE7FE4, 4)])
        struct.pack_into("<I", out, 0x2014C, 0x8A3D80)
        require(sha(out) == PRE_AUTO, "未能还原移植前的 CP")
    if not mask & LOOK:
        base = bytearray(stock)
        copy(base, out, MAP["cp_shared"])
        if mask & (AUTO | ASPECT | LENS):
            copy(
                base,
                out,
                [(0x20128, 4), (0x20134, 4), (0x20140, 4), (0x2014C, 4), (0x4DBEE8, 4)],
            )
        if mask & AUTO:
            copy(base, out, MAP["cp_auto"] + [(0xAE7E9C, 0x14C)])
        if mask & ASPECT:
            copy(base, out, MAP["cp_aspect"] + [(0xAE77B0, 0x6EC)])
        if mask & LENS:
            copy(base, out, MAP["cp_lens"])
        out = base
    else:
        if not mask & ASPECT:
            copy(out, stock, MAP["cp_aspect"])
        if not mask & LENS:
            copy(out, stock, MAP["cp_lens"])
    return out


def application(stock, full, mask):
    out = bytearray(full)
    lens = [(0x515C7A8, 1)]
    if not mask & LOOK:
        out[: len(stock)] = stock
        copy(out, full, MAP["ap_shared"])
        if mask & ASPECT:
            copy(out, full, MAP["ap_aspect"] + [(32, 8), (56, 2)])
            # Aspect menu falls through to the stock icon prologue, skipping F01..24.
            for pc, target in ((0x1178, 0x3B0C), (0x119C, 0x3B14)):
                struct.pack_into(
                    "<I", out, 0x5D00000 + pc, 0x14000000 + ((target - pc) // 4)
                )
        else:
            out[len(stock) :] = bytes(len(out) - len(stock))
        if mask & AUTO:
            copy(out, full, MAP["ap_auto"])
        if mask & LENS:
            copy(out, full, lens)
    else:
        if not mask & ASPECT:
            copy(out, stock, MAP["ap_aspect"])
            # Keep only the unified-look wrappers at the two shared menu entries.
            for pc, target in ((0x1BD18E8, 0x8F01178), (0x1BD19E8, 0x8F0119C)):
                struct.pack_into("<I", out, pc, 0x14000000 + ((target - pc) // 4))
        if not mask & AUTO:
            copy(out, stock, MAP["ap_auto"])
        if not mask & LENS:
            copy(out, stock, lens)
    return out


def user_image(original, full, mask):
    flags = mask & 3
    before = reader(original)
    source = reader(full)
    out = (
        build(f"fs-option-{flags}", "main", original) if flags != 3 else bytearray(full)
    )
    fs = reader(out)
    for k in USR:
        old = before.read_inode(before.walk(k))
        new = source.read_inode(source.walk(k))
        if k == NAB and not mask & AUTO or k == USR[2] and not mask & ASPECT:
            require(fs.read_inode(fs.walk(k)) == old, "原厂模型或画幅库保留失败")
            continue
        data = application(old, new, mask) if k == USR[1] else new
        ino = fs.walk(k)
        size = fs.block_size
        for i, b in enumerate(fs.inode_blocks(ino)):
            require(0 < b < fs.blocks_count, "文件块越界")
            out[b * size : (b + 1) * size] = data[i * size : (i + 1) * size].ljust(
                size, b"\0"
            )
        require(fs.read_inode(ino) == data, "组合文件读回失败")
    return out


def components(get, donor, recipe):
    orig = get(P8)
    cp = cp_image(cp_config(orig, "main"), donor["cp"], "main", recipe)
    source = get(P15)
    full = usr(source, donor, "main", recipe["files"])
    require(
        sha(cp) == recipe["expected"][P8] and sha(full) == recipe["expected"][P15],
        "基础组件不符",
    )
    return orig, cp, source, full


def selected(f, slots, donor, mask, parts):
    require(type(mask) is int and 0 <= mask <= ALL, "未知模块组合")
    orig, cp, source, full = parts

    def get(k):
        return read(f, slots[k])

    changes = {}

    def put(k, data):
        offset, size, _ = slots[k]
        require(size == len(data), "分区大小改变")
        f.seek(offset)
        require(f.write(data) == size, "组件写入失败")
        changes[k] = b"%08x" % zlib.crc32(data)

    if mask & LOOK:
        for k in slots:
            if k.startswith("0110_backup/SYSIPSX-DSLR/GL/") and k.endswith(".bin"):
                put(k, template(get(k)))
        require(len(changes) == 12, "滤镜模板不全")
    part = get(P3)
    if mask & AUTO:
        part = adam_image(part, donor["adam"], "main")
        put(AP, dmm(get(AP), AP_EDITS))
    if mask & ASPECT:
        part = build(
            "av",
            "main",
            part,
            {"r5": FatImage(part).read("/av-cam.bin"), "cr": donor["av"]},
        )
    if mask & 3:
        put(P3, part)
    put(P5, b"WBI3" + get(P5)[4:])
    path = "/cpapp-b.bin"
    data = cp_program(FatImage(orig).read(path), FatImage(cp).read(path), mask)
    p8 = bytearray(cp if mask & AUTO else orig)
    FatImage(p8).patch(p8, path, data)
    require(FatImage(p8).read(path) == data, "CP 读回失败")
    put(P8, p8)
    put(P15, user_image(source, full, mask))
    for k, prefix in SUMS.items():
        if any(name.startswith(prefix) for name in changes):
            put(k, checksum(get(k), prefix, changes))
    return sorted(changes)


PRE_AUTO = "07eb869dc4a1ec79f25ee758048697f070faf5ac8d6ce30352b49a237ed808a1"
