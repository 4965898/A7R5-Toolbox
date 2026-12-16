"""Apply source references and little-endian edits. No host scripts in recipes."""

import struct
from .format import DATA, require, read_json

ROOT = DATA / "recipe"
AUTO_BASE = 0x1A3B000


def targets():
    return read_json(ROOT / "targets.json")


def thumb_address(code, at, op, target):
    # B.W / BL use S:I1:I2:imm10:imm11:0. MOVW/MOVT retain the register.
    h, l = struct.unpack_from("<HH", code, at)
    if op == "move":
        require(h & 0xFBF0 in (0xF240, 0xF2C0) and target <= 65535, "MOV 指令不匹配")
        h = h & 0xFBF0 | (target >> 12) | ((target >> 1) & 0x400)
        l = l & 0x8F00 | ((target << 4) & 0x7000) | (target & 255)
    else:
        v = target - (AUTO_BASE + at + 4)
        require(
            h & 0xF800 == 0xF000
            and l & 0xD000 in (0x9000, 0xD000)
            and -(1 << 24) <= v < (1 << 24)
            and not v % 2,
            "跳转范围错误",
        )
        s = (v >> 24) & 1
        j1 = 1 ^ s ^ ((v >> 23) & 1)
        j2 = 1 ^ s ^ ((v >> 22) & 1)
        h = 0xF000 | s << 10 | ((v >> 12) & 1023)
        l = l & 0xD000 | j1 << 13 | j2 << 11 | ((v >> 1) & 2047)
    struct.pack_into("<HH", code, at, h, l)


def edit(out, lines, sources):
    for line in lines:
        fields = line.partition("#")[0].split()
        if not fields:
            continue
        offset, op, *args = fields
        at = int(offset, 16)
        values = [int(s, 16) for s in args]
        require(0 <= at < len(out) and all(v >= 0 for v in values), "差分参数越界")
        if op in ("branch", "move"):
            require(at + 4 <= len(out) and at % 2 == 0, "Thumb 指令位置错误")
            thumb_address(out, at, op, *values)
            continue
        if op in ("cr", "r5"):
            start, n = values
            raw = sources[op][start : start + n]
            require(len(raw) == n, "原厂引用越界")
        elif op == "fill":
            count, v = values
            require(count <= len(out), "填充长度错误")
            raw = bytes([v]) * count
        elif op == "series":
            count, first, step = values
            require(0 < count <= 256, "间接块计数错误")
            raw = struct.pack(f"<{count}I", *(first + i * step for i in range(count)))
        elif op in ("u8", "u16", "u32"):
            raw = struct.pack(
                "<" + {"u8": "B", "u16": "H", "u32": "I"}[op] * len(values), *values
            )
        else:
            raise ValueError("未知差分操作")
        require(0 <= at <= len(out) - len(raw), "写入范围错误")
        out[at : at + len(raw)] = raw


def build(name, role, data, sources=None):
    out = bytearray(data)
    files = [name]
    if role == "rescue" and name in ("auto", "cp", "appFw"):
        files.append(name + "-rescue")
    for filename in files:
        with (ROOT / (filename + ".txt")).open(encoding="utf-8") as f:
            edit(out, f, sources or {})
    return out
