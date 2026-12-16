"""Container I/O. No archive member is extracted by name onto the host filesystem."""

import hashlib
import json
import os
from pathlib import Path
import struct
import tarfile
import tempfile
import zlib

from .vendor import codec
from .vendor.fat import FatImage
from .vendor.ext2_patch import reader

DATA = Path(__file__).parent / "data"
R5 = "51e1176a255a9a4b4782dfbcfa6c5f332b71173bdfe9ed2bcf4fca6bcbc6c2e2"
CR = "6f0e088e2aea121fcb6fc32bf57b225c68705939a284741d529d477f0ad90128"
REFERENCE = {
    "main": (
        "4.44",
        "f36fd9c18f22cf8aba7dfc790a243fcf405e74c7c3cfb8d59f01e9d44b28cc7b",
    ),
    "rescue": (
        "4.45",
        "e7e888840f1d22d1005607327e44bdee92b417cfdd2446780839be2ea6a3aad5",
    ),
}
PUBLIC = DATA / "research-public.pem"
SIZE = 754525608
P3, P5, P8, P15 = [f"0700_part_image/dev/nflasha{i}" for i in (3, 5, 8, 15)]
AP = "0800_appli/setting/DmmCfg.bin"
NAB = "/data/ai_dict/default/default.nab"
USR = [
    NAB,
    "/lib/appFw.so",
    "/lib/libmpr.so",
    "/share/app/image_00_23_IPSX.uxc",
    "/share/app/image_00_32_IPSX.uxc",
]
SUMS = {
    "0111_backup_sum/backup.sum": "0110_backup/",
    "0701_part_image_sum/part_image.sum": "0700_part_image/",
    "0801_appli_sum/appli.sum": "0800_appli/",
}
require = codec.require
sha = codec.sha


def digest(path):
    h = hashlib.sha256()
    with path.open("rb") as f:
        while block := f.read(4 << 20):
            h.update(block)
    return h.hexdigest()


def identify(paths):
    require(len(paths) == 2, "需要两份官方 DAT")
    inputs = {}
    for path in paths:
        p = codec.regular(path)
        require(p.stat().st_size in (SIZE, 1140252120), "官方文件长度不匹配")
        inputs[digest(p)] = p
    require(
        set(inputs) == {R5, CR},
        "请分别提供 R5 4.00 和 7CR 2.01 官方原件，当前哈希或文件组合不符",
    )
    return inputs[R5], inputs[CR]


def archive(f, n):
    f.seek(0)
    header = f.read(512)
    info = codec.header_info(header, n)
    base = info["tar_offset"]
    slots = {}
    with tarfile.open(fileobj=codec.Part(f, base, info["tar_bytes"]), mode="r:") as tar:
        for m in tar:
            require(
                m.name not in slots and m.offset_data + m.size <= info["tar_bytes"],
                "归档范围错误",
            )
            slots[m.name] = (base + m.offset_data, m.size, m.isfile())
    require(len(slots) == 147, "归档成员总数不符")
    return info, slots


def read(f, slot):
    offset, length, regular = slot
    require(regular, "归档成员类型错误")
    f.seek(offset)
    data = f.read(length)
    require(len(data) == length, "归档数据不足")
    return data


def hashes(f, slots):
    result = {}
    for name, (offset, n, file) in slots.items():
        if not file:
            result[name] = None
            continue
        f.seek(offset)
        h = hashlib.sha256()
        while n:
            chunk = f.read(min(n, 4 << 20))
            require(chunk, "归档数据不足")
            h.update(chunk)
            n -= len(chunk)
        result[name] = h.hexdigest()
    return result


def donor_parts(path, work):
    with tempfile.TemporaryFile(dir=work) as buf:
        codec.decrypt_to(path, buf)
        header = buf.read(512)
        require(
            header[32:34] == bytes((1, 2))
            and struct.unpack_from("<I", header, 36)[0] == 0x20030013,
            "7CR 机型或版本错误",
        )
        buf.seek(struct.unpack_from("<I", header, 48)[0])
        with tarfile.open(fileobj=buf, mode="r:") as t:
            p3 = FatImage(t.extractfile(P3).read())
            adam = p3.read("/adam_app.bin")
            av = p3.read("/av-cam.bin")
            cp = FatImage(t.extractfile(P8).read()).read("/cpapp-b.bin")
            fs = reader(t.extractfile(P15).read())
            nab = fs.read_inode(fs.walk(NAB))
            app = fs.read_inode(fs.walk("/lib/appFw.so"))
    require(
        sha(nab) == "d2c8ccb36347c6daa661a56935c36de810d9939d27370e913878e8e25bb81bbe",
        "模型文件不符",
    )
    return dict(adam=adam, cp=cp, nab=nab, appFw=app, av=av)


def set_header(f, version):
    f.seek(0)
    h = bytearray(f.read(512))
    h[32:34] = bytes((int(version[2:], 16), 4))
    struct.pack_into("<I", h, 8, zlib.crc32(h[12:]))
    f.seek(0)
    f.write(h)
    f.flush()


def read_json(path):
    return json.loads(path.read_bytes())


def write_json(path, data):
    with path.open("x", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, ensure_ascii=False, indent=2)
        f.write("\n")
        f.flush()
        os.fsync(f.fileno())
