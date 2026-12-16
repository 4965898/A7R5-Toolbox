"""Corrections derived from the two original inputs, without per-camera data."""

import struct
import lzma
from .format import DATA, read_json, require
from .vendor.sony_bk4 import find_banks
from .vendor.fat import FatImage

M = 1 << 20
START = 0x10A440 - 0x108000
NEXT = 0x121000 - 0x108000
COUNT = 0x167C0
FILTERS = [
    dict(id=lzma.FILTER_ARMTHUMB, start_offset=0),
    dict(
        id=lzma.FILTER_LZMA1,
        dict_size=8 * M,
        lc=2,
        lp=1,
        pb=1,
        mode=lzma.MODE_NORMAL,
        nice_len=64,
        mf=lzma.MF_BT4,
    ),
]
CP_EDITS = [
    (0x5C, 70 * M, 69 * M),
    (0x64, 0x24600000, 0x24500000),
    (0x70, 172 * M, 178 * M),
    (0x78, 0x2F200000, 0x2F700000),
    (0x84, 54 * M, 49 * M),
    (0x36F8, 16 * M, 14 * M),
    (0x370C, 32 * M, 40 * M),
    (0x6A10, 32 * M, 40 * M),
]
AP_EDITS = [(0xD67C, 0x71D, 0x6FD), (0xD6D0, 32 * M, 40 * M)]


def compress(payload):
    return lzma.compress(payload, format=lzma.FORMAT_RAW, filters=FILTERS)


def template(x):
    banks = find_banks(x)
    require(len(banks) == 2, "BK4 模板异常")
    out = bytearray(x)
    touched = set()
    for row in read_json(DATA / "rea/colour_fields.json"):
        prop = None
        for i, bank in enumerate(banks):
            try:
                candidate = bank.property(row["key"])
            except KeyError:
                continue
            require(prop is None, "模板字段重复")
            prop = candidate
            touched.add(i)
        data = bytes.fromhex(row["hex"])
        start = row["offset"]
        require(
            prop is not None and 0 <= start <= len(prop.data) - len(data),
            "模板字段范围错误",
        )
        pos = prop.file_offset + start
        out[pos : pos + len(data)] = data
    for i in touched:
        bank = banks[i]
        pos = bank.offset
        total = sum(out[pos : pos + 32]) + sum(out[pos + 36 : pos + bank.size])
        struct.pack_into("<I", out, pos + 32, total)
    return out


def dmm(raw, edits):
    out = bytearray(raw)
    for offset, old, new in edits:
        require(struct.unpack_from("<I", raw, offset)[0] == old, "DMM 基准不匹配")
        struct.pack_into("<I", out, offset, new)
    return out


def adam_image(raw, cr, role):
    fat = FatImage(raw)
    data = bytearray(fat.read("/adam_app.bin"))
    # The recovery baseline uses just the original six layout changes.
    addresses = [0xFE3719C, 0xFE371A4, 0xFE37A50, 0xFE37A64, 0xFE829FC, 0xFE82A10]
    if role == "main":
        addresses.extend(range(0xFE14660, 0xFE14680, 4))
        addresses.extend(
            [0xFE26688, 0xFE266E8, 0xFE2C0E4, 0xFE2C0E8, 0xFE35F50, 0xFE35F54]
        )
    for a in addresses:
        i = a - 0xFE10000 + 32
        j = i + (
            0
            if a < 0xFE18000
            else 0xAC if a < 0xFE27000 else 0x18C if a < 0xFE80000 else 0x200
        )
        data[i : i + 4] = cr[j : j + 4]
    y = bytearray(raw)
    fat.patch(y, "/adam_app.bin", data)
    return y


def cp_config(raw, role):
    if role == "rescue":
        return raw
    y = bytearray(raw)
    fat = FatImage(raw)
    fat.patch(y, "/dmmcfg.bin", dmm(fat.read("/dmmcfg.bin"), CP_EDITS))
    return y
