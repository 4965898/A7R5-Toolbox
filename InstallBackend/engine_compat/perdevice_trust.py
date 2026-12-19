# SPDX-License-Identifier: GPL-3.0-only
"""Validate a compatible per-device updater preimage and derive its target.

Only host-side, read-only analysis of a partition backup.  This does not access
USB or a block device.  The fixed acf32 profile remains the default fast path;
this module handles a backup that differs in whole-partition hash but has the
same reviewed updater code and key material.
"""
from __future__ import annotations

import ctypes
import hashlib
import json
from pathlib import Path
import re
import struct
import zlib

from filesystems import FatImage, SquashImage, md5

PARTITION_BYTES = 25100288
PATCH_COUNT = 258
PATCH_INSNS = bytes.fromhex("00008052c0035fd6")
SONY_KEY_SHA = "8281413b5607446939613e07d020b2c7d8ee2371349099de56bc8288f7be0a43"
RESEARCH_PUBLIC_SHA = "7f65b296987df665da217de514e785f75238e686ddd18952fa425fc47e8c858a"
EXPECTED_LIBS = {
    "/usr/lib/libupdaterapi.so": (0x13324, 0x1356C, "1b334b9fb100601b1f8bc764cd9244bb32c2906101f4b2a8c0bd2e8d684df351", 71767),
    "/usr/lib/libsdfileinputupdaterapi.so": (0xA9A8, 0xABF0, "257164d1cdf88757b8c0e2ba08ac47b06c46007410af308b7a8571b442b00cd2", None),
    "/usr/lib/libseninputupdaterapi.so": (0x5244, 0x548C, "3240c3c70aaa645de3af74101cd4fb85263ec478cff830993a5cd4ba0a6bd704", 1349),
    "/usr/lib/libuudfileinputupdaterapi.so": (0x95AC, 0x97F4, "f8a622fd2b038080cf682b22febe60e379b916f72d8890687b1a6b2109c5182e", 321),
}
TARGET_LIB_SHA = {
    "libupdaterapi.so": "f817ee56f78fc829a341229f89236fcf6d7ba4dd7fefab1a61da4d2d7c4a58d6",
    "libsdfileinputupdaterapi.so": "0624862064e43495d6291637d2e193d4656145d069550c58a4ce184bb9f5e354",
    "libseninputupdaterapi.so": "6e62daaf5e4c216ab5920a841d2c5e90b7845fa7ae998b2bbbb5d7d9b7991dca",
    "libuudfileinputupdaterapi.so": "9d2181d1f63060271d9edc80b3580519d545529cdf753cff79796d3d36829ae7",
}

_ZLIB = None


class _ZStream(ctypes.Structure):
    _fields_ = [
        ("next_in", ctypes.POINTER(ctypes.c_ubyte)), ("avail_in", ctypes.c_uint),
        ("total_in", ctypes.c_ulong), ("next_out", ctypes.POINTER(ctypes.c_ubyte)),
        ("avail_out", ctypes.c_uint), ("total_out", ctypes.c_ulong),
        ("msg", ctypes.c_char_p), ("state", ctypes.c_void_p),
        ("zalloc", ctypes.c_void_p), ("zfree", ctypes.c_void_p), ("opaque", ctypes.c_void_p),
        ("data_type", ctypes.c_int), ("adler", ctypes.c_ulong), ("reserved", ctypes.c_ulong),
    ]


def _classic_zlib():
    """Load the pinned zlib 1.2.12 DLL so deflate output matches the audit target."""
    global _ZLIB
    if _ZLIB is None:
        path = Path(__file__).with_name("zlib1.dll")
        if not path.is_file():
            raise ValueError("缺少固定 zlib 1.2.12 运行库，不能重建逐设备目标")
        dll = ctypes.CDLL(str(path))
        dll.zlibVersion.restype = ctypes.c_char_p
        version = dll.zlibVersion()
        if version != b"1.2.12":
            raise ValueError("zlib 运行库版本不是固定的 1.2.12：" + repr(version))
        dll.deflateInit2_.argtypes = [
            ctypes.POINTER(_ZStream), ctypes.c_int, ctypes.c_int, ctypes.c_int,
            ctypes.c_int, ctypes.c_int, ctypes.c_char_p, ctypes.c_int,
        ]
        dll.deflateInit2_.restype = ctypes.c_int
        dll.deflate.argtypes = [ctypes.POINTER(_ZStream), ctypes.c_int]
        dll.deflate.restype = ctypes.c_int
        dll.deflateEnd.argtypes = [ctypes.POINTER(_ZStream)]
        dll.deflateEnd.restype = ctypes.c_int
        _ZLIB = dll
    return _ZLIB


def _deflate_classic(data: bytes, cut: int | None) -> bytes:
    """zlib.compressobj(9, DEFLATED, 15, 8, DEFAULT) with an optional Z_BLOCK cut."""
    dll = _classic_zlib()
    stream = _ZStream()
    capacity = len(data) + 65536
    source = (ctypes.c_ubyte * len(data)).from_buffer_copy(data)
    output = (ctypes.c_ubyte * capacity)()
    version = dll.zlibVersion()
    code = dll.deflateInit2_(ctypes.byref(stream), 9, 8, 15, 8, 0, version, ctypes.sizeof(_ZStream))
    if code != 0:
        raise ValueError("zlib 1.2.12 初始化失败：%d" % code)
    try:
        stream.next_out = ctypes.cast(output, ctypes.POINTER(ctypes.c_ubyte))
        stream.avail_out = capacity
        stream.next_in = ctypes.cast(source, ctypes.POINTER(ctypes.c_ubyte))
        stream.avail_in = len(data) if cut is None else cut
        if cut is None:
            code = dll.deflate(ctypes.byref(stream), 4)  # Z_FINISH
            if code != 1:
                raise ValueError("zlib 1.2.12 FINISH 失败：%d" % code)
        else:
            while stream.avail_in:
                code = dll.deflate(ctypes.byref(stream), 5)  # Z_BLOCK
                if code != 0:
                    raise ValueError("zlib 1.2.12 BLOCK 失败：%d" % code)
            stream.next_in = ctypes.cast(ctypes.byref(source, cut), ctypes.POINTER(ctypes.c_ubyte))
            stream.avail_in = len(data) - cut
            while stream.avail_in:
                code = dll.deflate(ctypes.byref(stream), 0)  # Z_NO_FLUSH
                if code != 0:
                    raise ValueError("zlib 1.2.12 NO_FLUSH 失败：%d" % code)
            code = dll.deflate(ctypes.byref(stream), 4)
            if code != 1:
                raise ValueError("zlib 1.2.12 FINISH 失败：%d" % code)
        return bytes(output[:stream.total_out])
    finally:
        dll.deflateEnd(ctypes.byref(stream))


def load_profile_slots(manifest: Path | None = None) -> dict:
    manifest = Path(manifest) if manifest is not None else Path(__file__).with_name("templates-stock-absent.json")
    record = json.loads(manifest.read_text(encoding="utf-8"))["files"]["trust-profile-template.so"]
    if "profile_slots" not in record:
        raise ValueError("信任模板清单缺少逐设备数据槽")
    return record["profile_slots"]


def instantiate_template(template: bytes, profile: dict, slots: dict) -> bytes:
    """Replace the profile placeholder arrays/hashes in the compiled template."""
    buffer = bytearray(template)
    hashes = {
        "original": profile["source_sha256"],
        "candidate": profile["candidate_sha256"],
        "before": profile["before_patch_sha256"],
        "after": profile["after_patch_sha256"],
    }
    for name, value in hashes.items():
        encoded = value.encode("ascii")
        if not re.fullmatch(rb"[0-9a-f]{64}", encoded):
            raise ValueError("逐设备模板哈希格式无效：" + name)
        offsets = slots["hashes"][name]["offsets"]
        if not offsets or any(off + 64 > len(buffer) for off in offsets):
            raise ValueError("逐设备模板哈希槽无效：" + name)
        for offset in offsets:
            buffer[offset:offset + 64] = encoded
    arrays = {
        "offsets": b"".join(struct.pack("<Q", int(offset)) for offset in profile["offsets"]),
        "checksums": bytes(profile["checksums"]),
        "before": bytes(profile["before_sectors"]),
        "after": bytes(profile["after_sectors"]),
    }
    for name, value in arrays.items():
        slot = slots["arrays"][name]
        if len(value) != slot["bytes"]:
            raise ValueError("逐设备模板数据长度不符：" + name)
        offset = slot["offset"]
        if not 0 <= offset <= len(buffer) - len(value):
            raise ValueError("逐设备模板数据槽无效：" + name)
        buffer[offset:offset + len(value)] = value
    return bytes(buffer)


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def _check_aarch64_elf_symbols(data: bytes) -> dict:
    """Minimal pure-Python ELF64 AArch64 .dynsym + PT_LOAD verifier."""
    if data[:4] != b"\x7fELF" or data[4] != 2 or data[5] != 1:
        raise ValueError("更新库不是 64 位小端 ELF")
    (e_machine, _e_ver, _e_entry, e_phoff, e_shoff, _e_flags, _e_ehsize,
     e_phentsize, e_phnum, e_shentsize, e_shnum, e_shstrndx) = struct.unpack_from("<HIQQQIHHHHHH", data, 18)
    if e_machine != 183:
        raise ValueError("更新库不是 AArch64")
    pt_loads = []
    for index in range(e_phnum):
        p_type, _flags, p_offset, p_vaddr, _paddr, p_filesz, _memsz, _align = struct.unpack_from(
            "<IIQQQQQQ", data, e_phoff + index * e_phentsize)
        if p_type == 1:
            pt_loads.append((p_vaddr, p_filesz, p_offset))
    sh_entries = []
    for index in range(e_shnum):
        sh_name, sh_type, _flags, _addr, sh_offset, sh_size, sh_link, _info, _align, sh_entsize = struct.unpack_from(
            "<IIQQQQIIQQ", data, e_shoff + index * e_shentsize)
        sh_entries.append((sh_name, sh_type, sh_offset, sh_size, sh_link, sh_entsize))
    shstr_off, shstr_sz = sh_entries[e_shstrndx][2], sh_entries[e_shstrndx][3]
    shstr = data[shstr_off:shstr_off + shstr_sz]

    def section_name(offset: int) -> str:
        return shstr[offset:shstr.index(0, offset)].decode("ascii", "replace")

    dynsym = next(s for s in sh_entries if section_name(s[0]) == ".dynsym")
    dynstr = sh_entries[dynsym[4]]
    strtab = data[dynstr[2]:dynstr[2] + dynstr[3]]
    symbols = {}
    for offset in range(dynsym[2], dynsym[2] + dynsym[3], dynsym[5] or 24):
        st_name, _info, _other, _shndx, st_value, st_size = struct.unpack_from("<IBBHQQ", data, offset)
        symbols[strtab[st_name:strtab.index(0, st_name)].decode("ascii", "replace")] = (st_value, st_size)

    def vaddr_to_offset(va: int) -> int:
        for vaddr, filesz, offset in pt_loads:
            if vaddr <= va < vaddr + filesz:
                return va - vaddr + offset
        raise ValueError("ELF 符号地址不在 PT_LOAD 内")
    return {"syms": symbols, "vaddr_to_off": vaddr_to_offset}


def _compress_exact(clear: bytes, stored_size: int, cut: int | None) -> tuple[int | None, bytes]:
    def pack(at: int | None) -> bytes:
        return _deflate_classic(clear, at)

    def valid(packed: bytes) -> bool:
        decoder = zlib.decompressobj()
        return (decoder.decompress(packed) + decoder.flush() == clear and decoder.eof
                and not decoder.unused_data and not decoder.unconsumed_tail)

    for at in (cut, None):
        packed = pack(at)
        if len(packed) == stored_size and valid(packed):
            return at, packed
    for at in range(len(clear)):
        if at == cut:
            continue
        packed = pack(at)
        if len(packed) == stored_size and valid(packed):
            return at, packed
    raise ValueError("无法把修改后的 SquashFS 片段压回原始存储长度")


def _file_sectors(fat: FatImage, path: str) -> set[int]:
    entry = fat.entries[path]
    left = entry["size"]
    sectors = set()
    for offset, length in entry["extents"]:
        take = min(length, left)
        if take:
            sectors.update(range(offset // 512, (offset + take + 511) // 512))
        left -= take
        if not left:
            break
    if left:
        raise ValueError("FAT 文件范围不完整")
    return sectors


def is_installed_target(raw: bytes, research_public: bytes) -> bool:
    """Recognize an updater partition already carrying the per-device target.

    A completed first installation leaves a valid FAT/SquashFS image whose
    VerificationKey is the research key and whose four updater libraries match
    the reviewed target hashes.  Such an image is intentionally NOT a valid
    original preimage for ``analyze``; recognizing it lets the host report
    "already prepared" instead of a misleading structural-validation failure.
    """
    try:
        if (len(raw) != PARTITION_BYTES or len(research_public) != 451
                or sha(research_public) != RESEARCH_PUBLIC_SHA):
            return False
        fat = FatImage(raw)
        initrd = fat.read("/boot/initrd.img")
        vmlinux = fat.read("/boot/vmlinux.bin")
        p1chksum = fat.read("/p1chksum")
        expected_chksum = (md5(vmlinux) + "  ./boot/vmlinux.bin\n"
                           + md5(initrd) + "  ./boot/initrd.img\n").encode("ascii")
        if p1chksum != expected_chksum:
            return False
        squash = SquashImage(initrd)
        if squash.read("/etc/VerificationKey.pem") != research_public:
            return False
        for name, expected_sha in TARGET_LIB_SHA.items():
            if sha(squash.read("/usr/lib/" + name)) != expected_sha:
                return False
        return True
    except (ValueError, KeyError, IndexError, struct.error, zlib.error):
        return False


def analyze(raw: bytes, research_public: bytes) -> dict:
    """Validate a backup and return its generated target, hashes and 258-row plan."""
    if len(raw) != PARTITION_BYTES:
        raise ValueError("更新器前像长度不是 25,100,288 字节")
    if len(research_public) != 451 or sha(research_public) != RESEARCH_PUBLIC_SHA:
        raise ValueError("研究签名公钥与本工具信任模板身份不符")
    fat = FatImage(raw)
    initrd = fat.read("/boot/initrd.img")
    vmlinux = fat.read("/boot/vmlinux.bin")
    p1chksum = fat.read("/p1chksum")
    expected_chksum = (md5(vmlinux) + "  ./boot/vmlinux.bin\n" + md5(initrd) + "  ./boot/initrd.img\n").encode("ascii")
    if p1chksum != expected_chksum:
        raise ValueError("p1chksum 与 vmlinux/initrd 不一致")
    squash = SquashImage(initrd)
    if sha(squash.read("/etc/VerificationKey.pem")) != SONY_KEY_SHA:
        raise ValueError("原厂更新器验签公钥内容不符合已审查基线")

    expected_files = {"/etc/VerificationKey.pem": research_public}
    fragment_edits = {
        squash.nodes["/etc/VerificationKey.pem"]["fragment_index"]: [
            (squash.nodes["/etc/VerificationKey.pem"]["fragment_offset"],
             squash.nodes["/etc/VerificationKey.pem"]["size"], research_public,
             "/etc/VerificationKey.pem", None)
        ]
    }
    rsa_snapshots = {}
    for path, (expected_va, expected_rsa_va, expected_sha, expected_cut) in EXPECTED_LIBS.items():
        data = squash.read(path)
        if sha(data) != expected_sha:
            raise ValueError("更新库内容不符合已审查基线：" + path)
        elf = _check_aarch64_elf_symbols(data)
        va, key_size = elf["syms"]["_ZN7Updater21SignatureVerification9verifyKeyEPKc"]
        rsa_va, rsa_size = elf["syms"]["_ZN7Updater21SignatureVerification15VerifySignatureENS_13verify_info_tEPKc"]
        file_offset = elf["vaddr_to_off"](va)
        rsa_offset = elf["vaddr_to_off"](rsa_va)
        if (va, key_size, rsa_va, rsa_size) != (expected_va, 584, expected_rsa_va, 372):
            raise ValueError("更新库符号位置或大小不符：" + path)
        if data[file_offset:file_offset + 8] != bytes.fromhex("fd7bb2a9e00301aa"):
            raise ValueError("更新库 verifyKey 入口前像不符：" + path)
        patched_lib = data[:file_offset] + PATCH_INSNS + data[file_offset + 8:]
        if sha(patched_lib) != TARGET_LIB_SHA[path.rsplit("/", 1)[1]]:
            raise ValueError("更新库补丁后的内容不符合已审查目标：" + path)
        if patched_lib[rsa_offset:rsa_offset + 372] != data[rsa_offset:rsa_offset + 372]:
            raise ValueError("RSA 验签函数被改动：" + path)
        rsa_snapshots[path] = data[rsa_offset:rsa_offset + 372]
        expected_files[path] = patched_lib
        node = squash.nodes[path]
        fragment_edits.setdefault(node["fragment_index"], []).append(
            (node["fragment_offset"], node["size"], patched_lib, path, expected_cut))

    patched_initrd = bytearray(initrd)
    for fragment_index, edits in sorted(fragment_edits.items()):
        fragment = squash.fragments[fragment_index]
        stored_size = fragment["size"] & 0xFFFFFF
        start = fragment["start"]
        clear = bytearray(squash.fragment_data(fragment_index))
        for offset, length, replacement, _path, _cut in edits:
            if length != len(replacement):
                raise ValueError("SquashFS 目标文件长度变化")
            clear[offset:offset + length] = replacement
        cuts = [cut for *_, cut in edits if cut is not None]
        _used_cut, packed = _compress_exact(bytes(clear), stored_size, cuts[0] if cuts else None)
        patched_initrd[start:start + stored_size] = packed
    patched_initrd = bytes(patched_initrd)
    check = SquashImage(patched_initrd)
    if check.nodes != squash.nodes or check.fragments != squash.fragments or patched_initrd[squash.inode_table:] != initrd[squash.inode_table:]:
        raise ValueError("重建后 SquashFS 元数据发生变化")
    changed_files = []
    for path, node in squash.nodes.items():
        if node["inode_type"] not in (2, 9):
            continue
        old, new = squash.read(path), check.read(path)
        if new != expected_files.get(path, old):
            raise ValueError("重建后出现非目标 SquashFS 变化：" + path)
        if new != old:
            changed_files.append(path)
    if set(changed_files) != set(expected_files):
        raise ValueError("重建后变化的 SquashFS 文件集合不符")
    for path, rsa_snapshot in rsa_snapshots.items():
        after = check.read(path)
        elf = _check_aarch64_elf_symbols(after)
        rsa_va = EXPECTED_LIBS[path][1]
        rsa_offset = elf["vaddr_to_off"](rsa_va)
        if after[rsa_offset:rsa_offset + 372] != rsa_snapshot:
            raise ValueError("重建后 RSA 验签函数发生变化：" + path)

    new_chksum = p1chksum.replace(md5(initrd).encode(), md5(patched_initrd).encode(), 1)
    patched = bytearray(raw)
    fat.patch(patched, "/boot/initrd.img", patched_initrd)
    fat.patch(patched, "/p1chksum", new_chksum)
    patched = bytes(patched)
    new_fat = FatImage(patched)
    if new_fat.entries != fat.entries or patched[:fat.data_start] != raw[:fat.data_start]:
        raise ValueError("重建后 FAT 元数据发生变化")
    for path, entry in fat.entries.items():
        if not entry["is_directory"]:
            want = {"/boot/initrd.img": patched_initrd, "/p1chksum": new_chksum}.get(path, fat.read(path))
            if new_fat.read(path) != want:
                raise ValueError("重建后非目标 FAT 文件发生变化：" + path)

    initrd_sectors = _file_sectors(fat, "/boot/initrd.img")
    checksum_sectors = _file_sectors(fat, "/p1chksum")
    if initrd_sectors & checksum_sectors:
        raise ValueError("initrd 与 p1chksum 共享扇区")
    changed = {index for index in range(PARTITION_BYTES // 512)
               if raw[index * 512:(index + 1) * 512] != patched[index * 512:(index + 1) * 512]}
    if not changed <= initrd_sectors | checksum_sectors:
        raise ValueError("重建后出现目标容器之外的扇区变化")
    if len(changed) != PATCH_COUNT:
        raise ValueError("此版本动态模板需要 258 个变化扇区，本备份得到 %d 个，未适配" % len(changed))
    ordered = sorted(changed & initrd_sectors) + sorted(changed & checksum_sectors)
    rows, before_sectors, after_sectors = [], bytearray(), bytearray()
    for sector in ordered:
        offset = sector * 512
        old = raw[offset:offset + 512]
        new = patched[offset:offset + 512]
        before_sectors.extend(old)
        after_sectors.extend(new)
        rows.append({"sector": sector, "offset": offset, "bytes": 512,
                     "phase": "checksum" if sector in checksum_sectors else "initrd",
                     "before_sha256": sha(old), "after_sha256": sha(new)})
    plan = {
        "schema": "a7r5-kit-trust-plan-v1", "device": "/dev/cnflasha1", "device_number": "252:129",
        "source_sha256": sha(raw), "candidate_sha256": sha(patched),
        "partition_bytes": PARTITION_BYTES,
        "changed_bytes": sum(a != b for a, b in zip(raw, patched)),
        "logical_sector_size": 512, "changed_sectors": len(rows),
        "logical_write_bytes": len(rows) * 512, "physical_write_amplification_known": False,
        "rows": rows, "barriers": ["fsync after initrd sectors", "fsync after checksum sectors"],
        "automatic_retry": False, "automatic_rollback": False, "reboot": False,
    }
    return {
        "source_sha256": sha(raw), "candidate_sha256": sha(patched),
        "candidate": patched, "plan": plan,
        "offsets": [row["offset"] for row in rows],
        "checksums": bytes(1 if row["phase"] == "checksum" else 0 for row in rows),
        "before_sectors": bytes(before_sectors), "after_sectors": bytes(after_sectors),
        "before_patch_sha256": sha(bytes(before_sectors)),
        "after_patch_sha256": sha(bytes(after_sectors)),
        "changed_files": sorted(changed_files),
    }
