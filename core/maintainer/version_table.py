"""Offline release step only. Input keys and reference DATs stay outside the distribution."""

from pathlib import Path
import argparse
import base64
import hashlib
import json
import struct
import sys
import zlib
from concurrent.futures import ThreadPoolExecutor

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from r5core.vendor import codec, constants
from Cryptodome.Cipher import AES
from Cryptodome.PublicKey import RSA
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import padding, utils

REFERENCE = {
    "main": "f36fd9c18f22cf8aba7dfc790a243fcf405e74c7c3cfb8d59f01e9d44b28cc7b",
    "rescue": "e7e888840f1d22d1005607327e44bdee92b417cfdd2446780839be2ea6a3aad5",
}


def variants(file, kind, private, public):
    raw = file.read_bytes()
    if hashlib.sha256(raw).hexdigest() != REFERENCE[kind]:
        raise ValueError("Unexpected reference DAT")
    layout, _, original = codec.verify_signature(file, public)
    start = layout["signed_offset"]
    end = layout["signature_offset"]
    # Only the first half of the first frame uses ECB. The CBC chain begins
    # independently. Header bytes 508..511 and all later data stay unchanged.
    body = memoryview(raw)[start + 512 : end]
    first = AES.new(constants.key_aes, AES.MODE_ECB).decrypt(raw[start : start + 512])
    trailer = AES.new(
        constants.key_cxd90057_k8, AES.MODE_CBC, raw[end - 16 : end]
    ).decrypt(body[:512])
    frame = first + trailer
    default = 44 if kind == "main" else 45

    def calculate(number):
        block = bytearray(frame)
        block[36] = int(f"{number:02}", 16)
        struct.pack_into("<I", block, 12, zlib.crc32(block[16:516]))
        struct.pack_into(
            "<H", block, 0, sum(struct.unpack_from("<511H", block, 2)) & 65535
        )
        head = AES.new(constants.key_aes, AES.MODE_ECB).encrypt(bytes(block[:512]))
        h = hashlib.sha256(head)
        h.update(body)
        return number, h.digest()

    result = {}
    with ThreadPoolExecutor(max_workers=5) as pool:
        for number, digest in pool.map(
            calculate, range(1, 98) if kind == "main" else range(2, 99)
        ):
            # PKCS#1 v1.5 accepts a precomputed SHA-256 digest.
            algorithm = utils.Prehashed(hashes.SHA256())
            signature = private.sign(digest, padding.PKCS1v15(), algorithm)
            private.public_key().verify(
                signature, digest, padding.PKCS1v15(), algorithm
            )
            if number == default and signature != original:
                raise ValueError("Reference signature mismatch")
            result[f"4.{number:02}"] = [
                digest.hex(),
                base64.b64encode(signature).decode("ascii"),
            ]
    return result


def main():
    args = argparse.ArgumentParser()
    for name in ("main", "rescue", "private", "out"):
        args.add_argument("--" + name, type=Path, required=True)
    opts = args.parse_args()
    public = (
        Path(__file__).resolve().parents[1] / "r5core/data/research-public.pem"
    ).read_bytes()
    key = serialization.load_pem_private_key(opts.private.read_bytes(), password=None)
    if (
        key.public_key().public_numbers()
        != serialization.load_pem_public_key(public).public_numbers()
    ):
        raise ValueError("Unexpected research signing identity")
    result = {k: variants(getattr(opts, k), k, key, public) for k in REFERENCE}
    with opts.out.open("x", encoding="utf-8") as f:
        json.dump(result, f, sort_keys=True, indent=2)
        f.write("\n")
    print("Verified", sum(map(len, result.values())), "signatures")


if __name__ == "__main__":
    main()
