"""检查代码补丁连续常量与两份用户原件中的同类程序是否有相同的 8 字节窗口。

结果只表示精确匹配情况。它没有判断作者、许可、改编关系或短指令的出处。
运行时只读取两个本地官方输入，不使用历史版本或实验目录。
"""

from pathlib import Path
import argparse, collections, json, struct, sys, tarfile, tempfile
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from r5core.format import P3, P8, P15, codec, FatImage, identify, reader
from r5core.patches import ROOT, edit


def constants(tag):
    windows = {}
    count = 0
    base = 0
    seq = bytearray()

    def flush():
        for i in range(len(seq) - 7):
            key = bytes(seq[i : i + 8])
            if len(set(key)) > 1:
                windows.setdefault(int.from_bytes(key, "little"), base + i)

    for line in (ROOT / (tag + ".txt")).read_text(encoding="utf-8").splitlines():
        fields = line.partition("#")[0].split()
        if not fields:
            continue
        addr, op, *values = fields
        at = int(addr, 16)
        if not op.startswith("u") or base + len(seq) != at:
            flush()
            seq.clear()
            base = at
        if op.startswith("u"):
            n = len(values) * int(op[1:]) // 8
            data = bytearray(n)
            edit(data, ["0 " + op + " " + " ".join(values)], {})
            seq.extend(data)
            count += n
    flush()
    return windows, count


def match(raw, parts):
    # 用高位乘法散列作预筛。最终匹配必须 64 位全部相同。
    if not parts:
        return {}
    keys = np.array(list(parts), dtype=np.uint64)
    hit = np.zeros(1 << 24, dtype=bool)

    def index(v):
        return (v * np.uint64(11400714819323198485)) >> 40

    hit[index(keys)] = True
    found = {}
    for off in range(0, len(raw) - 7, 1 << 20):
        a = np.ndarray(
            (min(1 << 20, len(raw) - off - 7),),
            buffer=raw,
            dtype="<u8",
            offset=off,
            strides=(1,),
        )
        for i in np.flatnonzero(hit[index(a)]):
            key = int(a[i])
            if key in parts:
                found.setdefault(parts[key], int(i) + off)
    return found


def members(path):
    with tempfile.TemporaryFile(dir=Path.cwd()) as f:
        codec.decrypt_to(path, f)
        f.seek(0)
        f.seek(struct.unpack_from("<I", f.read(512), 48)[0])
        with tarfile.open(fileobj=f, mode="r:") as t:
            yield ["av"], FatImage(t.extractfile(P3).read()).read("/av-cam.bin")
            yield ["auto", "cp", "auto-rescue", "cp-rescue"], FatImage(
                t.extractfile(P8).read()
            ).read("/cpapp-b.bin")
            fs = reader(t.extractfile(P15).read())
            for name in ("appFw", "libmpr"):
                yield [name] + (
                    ["appFw-rescue"] if name == "appFw" else []
                ), fs.read_inode(fs.walk("/lib/" + name + ".so"))


def check(tag, raw):
    win, n = constants(tag)
    hits = match(raw, win)
    return dict(
        bytes=n,
        windows=len(win),
        matches=len(hits),
        examples=[[hex(a), hex(b)] for a, b in list(hits.items())[:4]],
    )


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("inputs", nargs=2, type=Path)
    args = parser.parse_args()
    results = {}
    for name, path in zip(["r5", "cr"], identify(args.inputs)):
        results[name] = {
            tag: check(tag, raw) for tags, raw in members(path) for tag in tags
        }
    print(json.dumps(results, indent=2))
    return int(
        any(row["matches"] for result in results.values() for row in result.values())
    )


if __name__ == "__main__":
    sys.exit(main())
