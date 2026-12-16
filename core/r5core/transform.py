"""Apply exactly one supported, pinned material set to an original R5 image."""

import zlib
from .format import (
    P3,
    P5,
    P8,
    P15,
    AP,
    USR,
    NAB,
    SUMS,
    read,
    reader,
    require,
    sha,
    FatImage,
)
from .rules import (
    adam_image,
    cp_config,
    dmm,
    AP_EDITS,
    START,
    NEXT,
    COUNT,
    compress,
    template,
)

from .patches import ROOT, build
from .sprites import render
from .format import read_json


def cp_image(x, donor, role, r):
    cp = FatImage(x).read("/cpapp-b.bin")
    sources = {"r5": cp, "cr": donor}
    b = build("cp", role, x, sources)
    fat = FatImage(b)
    data = bytearray(fat.read("/cpapp-b.bin"))
    payload = build("auto", role, bytes(403000), sources)
    blob = compress(payload)
    require(len(blob) == r["length"], "Auto 重压结果错误")
    data[START : START + COUNT] = blob[:COUNT]
    data[NEXT : NEXT + len(blob) - COUNT] = blob[COUNT:]
    fat.patch(b, "/cpapp-b.bin", data)
    return b


def usr(x, donor, role, r):
    b = build("fs-" + role, role, x)
    a = reader(x)
    fs = reader(b)
    bs = fs.block_size
    for name in USR:
        row = r[name]
        if name == NAB:
            y = donor["nab"]
        elif name.endswith(".uxc"):
            orientation = int(name.split("_")[-2])
            banks = [
                a.read_inode(a.walk(name.replace("00_", f"0{i}_"))) for i in (0, 1)
            ]
            art = read_json(ROOT / f"art{orientation}.json")
            y = render(banks, orientation, role, art)
        else:
            orig = a.read_inode(a.walk(name))
            key = name.split("/")[-1].split(".")[0]
            y = build(
                key,
                role,
                orig.ljust(row["size"], b"\0"),
                {"r5": orig, "cr": donor.get(key, b"")},
            )
        require(
            sha(y) == row["hash"] and len(y) == row["size"], f"内部文件不匹配 {name}"
        )
        ino = fs.walk(name)
        for i, block in enumerate(fs.inode_blocks(ino)):
            require(0 < block < fs.blocks_count, "ext2 范围异常")
            b[block * bs : block * bs + bs] = y[i * bs : (i + 1) * bs].ljust(bs, b"\0")
        require(fs.read_inode(ino) == y, "ext2 读回异常")
    return b


def checksum(data, prefix, crc):
    lines = []
    for row in data.splitlines(keepends=True):
        fields = row.split(b",")
        if fields[0] == b"0":
            name = prefix + fields[10].decode("ascii")
            if name in crc:
                fields[1] = crc[name]
        lines.append(b",".join(fields))
    return b"".join(lines)


def transform(f, slots, donor, role, recipe):
    expected = recipe["expected"]
    crc = {}

    def get(k):
        return read(f, slots[k])

    def put(k, data):
        offset, size, _ = slots[k]
        require(sha(data) == expected[k] and len(data) == size, f"成员重建失败 {k}")
        crc[k] = b"%08x" % zlib.crc32(data)
        f.seek(offset)
        f.write(data)

    for k in slots:
        if k.startswith("0110_backup/SYSIPSX-DSLR/GL/") and k.endswith(".bin"):
            put(k, template(get(k)))
    require(len(crc) == 12, "地区模板数量错误")
    part = adam_image(get(P3), donor["adam"], role)
    put(
        P3,
        build(
            "av",
            role,
            part,
            {"r5": FatImage(part).read("/av-cam.bin"), "cr": donor["av"]},
        ),
    )
    put(P5, b"WBI3" + get(P5)[4:])
    put(P8, cp_image(cp_config(get(P8), role), donor["cp"], role, recipe))
    if role == "main":
        put(AP, dmm(get(AP), AP_EDITS))
    put(P15, usr(get(P15), donor, role, recipe["files"]))
    for k, prefix in SUMS.items():
        put(k, checksum(get(k), prefix, crc))
    return sorted(crc)
