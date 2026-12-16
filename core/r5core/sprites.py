"""R5 菜单图标。原厂图像按编号从用户文件读取。"""

import struct
from .format import require
from .vendor.icon_codec import native_lz77_stream


def records(data):
    count = struct.unpack_from("<I", data, 12)[0] // 4097
    base = (16 + count * 2 + 3) & ~3
    for i in range(count):
        p = struct.unpack_from("<H", data, 16 + i * 2)[0]
        if p == 65535:
            continue
        at = base + 4 * p
        tag, f, w, h = struct.unpack_from("<IIHH", data, at)
        require(tag & 8191 == i, "图标索引错误")
        field = 32 if f & 0x8000000 else 12
        n, o = struct.unpack_from("<II", data, at + field)
        t = at + 4 + o
        require(t + n <= len(data), "图标越界")
        yield tag & 65535, (at, field, t, w, h, data[t : t + n])


def block(data, pos):
    require(data[pos] == 240, "图标块类型错误")
    pos += 1
    out = bytearray()
    while True:
        flags = data[pos]
        pos += 1
        for i in range(8):
            if flags & (1 << i):
                value = struct.unpack_from(">H", data, pos)[0]
                pos += 2
                if not value:
                    return pos, bytes(out)
                back = value & 4095
                require(0 < back <= len(out), "图标回溯越界")
                n = (*range(3, 17), 32, 64)[value >> 12]
                for _ in range(n):
                    out.append(out[-back])
            else:
                out.append(data[pos])
                pos += 1
            require(len(out) <= 4096, "图标块越界")


def pixels(data):
    pos = 0
    result = bytearray()
    while pos < len(data):
        pos, b = block(data, pos)
        result.extend(b)
    return bytes(result)


# 索引顺序和压缩流的顺序不同。早期画稿仍在池中，保留它们以复现签名。
SLOTS = [
    (0x1EA4, 48, 70, 35, 0),
    (0x1E8A, 6, 76, 40, 48),
    (0x1E90, 12, 70, 60, 54),
    (0x1EF0, 6, 47, 32, 66),
    (0x1F00, 18, 48, 32, 250),
    *(
        (0x1F30 + 24 * i, 24, w, h, 268 + 24 * i)
        for i, (w, h) in enumerate(
            [(70, 35), (58, 30), (48, 26), (70, 35), (48, 26), (58, 30)]
        )
    ),
]
MP = [
    (0x26ED, 0x21CD),
    0x2EA6,
    0x189E,
    0x26ED,
    0x2EA6,
    0x26F6,
    0x26EF,
    0x21CD,
    0x126B,
    (0x1D45, 0x21CC),
    0x558,
    0x557,
    (0x1D45, 0x21CC),
    0x558,
    0x557,
    0x1D44,
    0x21CC,
    0x271A,
]
INK = "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ@#"


def number(key, stock, orientation):
    if isinstance(key, int):
        return stock(key)
    left, right = [struct.unpack("<1536H", stock(i)) for i in key]

    def edges(bitmap):
        prev = False
        xlist = []
        for x in range(48):
            active = any((v >> 12) >= 9 and v & 15 == 15 for v in bitmap[x::48])
            if active != prev:
                xlist.append(x)
            prev = active
        return xlist[:3]

    start, end, next_digit = edges(left)
    _, last, second = edges(right)
    delta = second - (2 if orientation == 32 and next_digit - end <= 2 else 3) - end
    result = [
        v if i % 48 >= max(second - 2, last + 1) else 0 for i, v in enumerate(right)
    ]
    for y in range(32):
        for x in range(max(0, start - 2), min(48, end + 2, next_digit - 1)):
            if 0 <= x + delta < 48:
                i = y * 48 + x
                s, d = left[i], result[i + delta]
                if s & 15 and (s & 15, s >> 12) > (d & 15, d >> 12):
                    result[i + delta] = s
    return struct.pack("<1536H", *result)


def paint(row, stock):
    # 每行只保存画笔覆盖的像素。点号保留原底图或空白。
    w, h, template, colors, lines = row
    out = bytearray(stock(template)) if template else bytearray(2 * w * h)
    require(len(out) == 2 * w * h and len(lines) == h, "画布大小错误")
    palette = {k: bytes.fromhex(v)[::-1] for k, v in zip(INK, colors)}
    for y, line in enumerate(lines):
        require(len(line) <= w, "画稿宽度错误")
        for x, c in enumerate(line):
            if c != ".":
                p = 2 * (w * y + x)
                out[p : p + 2] = palette[c]
    return bytes(out)


def render(banks, orientation, role, art):
    src = banks[0]
    old = dict(records(src))
    other = dict(records(banks[1]))

    def stock(i):
        return pixels((other if i >= 8192 else old)[i][5])

    boundary = min(v[2] for v in old.values())
    count = struct.unpack_from("<I", src, 12)[0] // 4097
    base = (16 + count * 2 + 3) & ~3
    total = 0x1FC0
    shift = 16 + total * 2 - base
    extra = 20 * sum(s[1] for s in SLOTS)
    out = bytearray(
        src[:base]
        + b"\xff" * shift
        + src[base:boundary]
        + bytes(extra)
        + src[boundary:]
    )
    struct.pack_into("<I", out, 12, 4097 * total)
    for at, f, t, _, _, _ in old.values():
        struct.pack_into("<I", out, at + shift + f + 4, t + extra - at - 4)
    chunks = []
    for j, key in enumerate(art["order"][: 460 if role == "main" else 412]):
        raw = (
            number(MP[j - 250], stock, orientation)
            if 250 <= j < 268
            else paint(art["drawings"][key], stock)
        )
        b = native_lz77_stream(raw)
        chunks.append((len(out), len(b)))
        out.extend(b)
        out.extend(bytes(-len(out) % 4))
    at = boundary + shift
    for first, length, w, h, index in SLOTS:
        if first == 0x1EA4 and role == "main":
            index = 412
        for n in range(length):
            i = first + n
            j = index + n
            if 48 <= j < 52:
                j += 42
            elif 54 <= j < 62:
                j += 40
            elif 66 <= j < 70:
                j += 36
            start, size = chunks[j]
            struct.pack_into("<H", out, 16 + 2 * i, (at - base - shift) // 4)
            struct.pack_into(
                "<IIHHII",
                out,
                at,
                0x1A000000 + i,
                0xC0000000,
                w,
                h,
                size,
                start - at - 4,
            )
            at += 20
    return bytes(out)
