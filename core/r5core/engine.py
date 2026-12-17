"""Build a pair in a private staging directory, verifying each before publication."""

import base64
import hashlib
import os
from pathlib import Path
import shutil
import struct
import tempfile
import time
import uuid
import zlib

from .vendor.encryptor import FdatStreamEncrypter
from .format import (
    DATA,
    PUBLIC,
    REFERENCE,
    SIZE,
    archive,
    codec,
    digest,
    donor_parts,
    hashes,
    identify,
    read_json,
    require,
    set_header,
    sha,
    write_json,
)
from .transform import transform
from .patches import targets


def variant(mask):
    require(type(mask) is int and 0 <= mask < 15, "不支持该功能组合")
    data = read_json(DATA / "recipe" / f"option-{mask}.json")
    require(data["mask"] == mask, "组合表不匹配")
    return data


def credentials(role, version, mask):
    if role == "main" and mask != 15:
        return variant(mask)["versions"][version]
    return read_json(DATA / "versions.json")[role][version]


class SignedRegion:
    def __init__(self, stream, prefix):
        self.stream = stream
        self.crc = zlib.crc32(prefix)
        self.h = hashlib.sha256()
        stream.write(prefix)

    def write(self, block):
        self.crc = zlib.crc32(block, self.crc)
        self.h.update(block)
        require(self.stream.write(block) == len(block), "写入未完成")
        return len(block)


def generate(clear, n, source, target, role, version, mask=15):
    signed_digest, sig = credentials(role, version, mask)
    layout = codec.inspect_dat(source)
    with source.open("rb") as base:
        prefix = base.read(layout["signed_offset"])
        base.seek(layout["signature_offset"] - 16)
        iv = base.read(16)
    with target.open("xb") as f:
        part = SignedRegion(f, prefix)
        clear.seek(0)
        FdatStreamEncrypter(iv).encrypt_stream(clear, part, n)
        part.write(iv)
        require(part.h.hexdigest() == signed_digest, "内容与该版本的签名摘要不匹配")
        signature = base64.b64decode(sig, validate=True)
        f.write(signature)
        f.write(struct.pack(">I4sI", 4, b"DEND", zlib.crc32(signature, part.crc)))
        f.flush()
        os.fsync(f.fileno())


def verify(path, role, version, clear=None, n=None, mask=None):
    from cryptography.hazmat.primitives import hashes as primitives, serialization
    from cryptography.hazmat.primitives.asymmetric import padding, utils

    require(path.stat().st_size == SIZE, "成品长度异常")
    key = PUBLIC.read_bytes()
    require(
        sha(key) == "7f65b296987df665da217de514e785f75238e686ddd18952fa425fc47e8c858a",
        "研究公钥不符",
    )
    layout, h, sig = codec.verify_signature(path, key)
    with path.open("rb") as source:
        require(
            sha(source.read(layout["signed_offset"]))
            == "0dfefd62bc8db2cd979140939634de5b1ae51aec06255f2e4b3b78bdc54ccdb5",
            "外层机型或容器头不匹配",
        )
    if mask is None:
        mask = 15
        if role == "main" and h.hexdigest() != credentials(role, version, 15)[0]:
            mask = next(
                (
                    i
                    for i in range(15)
                    if credentials(role, version, i)[0] == h.hexdigest()
                ),
                15,
            )
    expected, encoded = credentials(role, version, mask)
    require(
        h.hexdigest() == expected and sig == base64.b64decode(encoded),
        "文件与功能版本不匹配",
    )
    serialization.load_pem_public_key(key).verify(
        sig, h.digest(), padding.PKCS1v15(), utils.Prehashed(primitives.SHA256())
    )
    if clear is not None:
        clear.seek(0)
    size = 0
    for chunk in codec.decoded_chunks(path, layout):
        if size == 0:
            info = codec.header_info(
                chunk[:512],
                struct.unpack_from("<I", chunk, 48)[0]
                + struct.unpack_from("<I", chunk, 52)[0],
            )
            require(
                (info["major"], info["minor"]) == (4, int(version[2:], 16)),
                "机身显示版本不符",
            )
        if clear is not None:
            require(clear.read(len(chunk)) == chunk, "完整明文回读失败")
        size += len(chunk)
    require(
        size == info["tar_offset"] + info["tar_bytes"] and (n is None or n == size),
        "明文长度异常",
    )
    final = digest(path)
    original, reference = REFERENCE[role]
    if mask != 15 and role == "main":
        reference = variant(mask)["sha444"]
    if version == original:
        require(final == reference, "标准包与实机基线不一致")
    return dict(
        version=version,
        role=role,
        baseline=(
            ("4.44" if mask == 15 else f"4.44-M{mask:02}") if role == "main" else "4.38"
        ),
        features=mask if role == "main" else None,
        bytes=SIZE,
        sha256=final,
        frames=layout["ciphertext_bytes"] // 1024,
        model=info["model"],
    )


def publish_directory(stage, dest):
    # Windows may briefly deny a directory rename while another process holds it.
    for attempt in range(3):
        require(not dest.exists(), "已有同名目录")
        try:
            stage.rename(dest)
            return
        except PermissionError as exc:
            if getattr(exc, "winerror", None) not in (5, 32, 33) or attempt == 2:
                raise
            time.sleep((0.2, 0.8)[attempt])


def make_pair(paths, output, plan, progress, prepublish=None):
    bundle = targets()
    progress("inputs")
    src, cr = identify(paths)
    output = Path(output).resolve()
    output.mkdir(parents=True, exist_ok=True)
    require(
        shutil.disk_usage(output).free >= 3 * 1024**3, "输出目录至少需要 3 GiB 可用空间"
    )
    batch = uuid.uuid4().hex
    dest = output / f"R5_{plan['main']}_{plan['rescue']}_{batch[:12]}"
    artifacts = []
    stage = Path(tempfile.mkdtemp(prefix=".r5-build-", dir=output))
    try:
        progress("donor")
        donor = donor_parts(cr, stage)
        for role in ("main", "rescue"):
            version = plan[role]
            folder = stage / f"{role}_{version}"
            folder.mkdir()
            dat = folder / "BODYDATA.DAT.partial"
            with tempfile.TemporaryFile(dir=stage) as f:
                progress("rebuild", role)
                n = codec.decrypt_to(src, f)["plaintext_bytes"]
                info, slots = archive(f, n)
                require((info["major"], info["minor"]) == (4, 0), "原厂基准不符")
                mask = plan.get("features", 15) if role == "main" else 15
                if mask == 15:
                    edits = transform(f, slots, donor, role, bundle[role])
                    expected = bundle[role]["expected"]
                else:
                    from .features import components, selected
                    from .format import read

                    parts = components(lambda k: read(f, slots[k]), donor, bundle[role])
                    edits = selected(f, slots, donor, mask, parts)
                    del parts
                    expected = variant(mask)["expected"]
                set_header(f, version)
                require(hashes(f, slots) == expected, "成员比对失败")
                progress("pack", role)
                generate(f, n, src, dat, role, version, mask)
                progress("verify", role)
                receipt = verify(dat, role, version, f, n, mask)
                dat = dat.rename(folder / "BODYDATA.DAT")
                receipt.update(
                    members=len(slots),
                    changed=edits,
                    file=dat.relative_to(stage).as_posix(),
                )
                write_json(folder / "receipt.json", receipt)
                artifacts.append(receipt)
        manifest = dict(batch=batch, plan=plan, artifacts=artifacts, status="generated")
        write_json(stage / "pair.json", manifest)
        progress("publish")
        if prepublish is not None:
            prepublish()
        publish_directory(stage, dest)
        return dest, manifest
    finally:
        if stage.exists():
            shutil.rmtree(stage)
