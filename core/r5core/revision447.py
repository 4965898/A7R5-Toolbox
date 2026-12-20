"""4.47 and its 4.44 fallback share the same full-feature base recipe."""
import base64
import zlib
from .format import DATA, P8, P15, SUMS, digest, read, read_json, require, sha
from .transform import checksum

RECIPE_DIGEST = "591c0820386a70eff83b923c550f74aa71a1a0316a2a67489e6cbbeca75fbc9d"
PART_SUM = "0701_part_image_sum/part_image.sum"


def upgrade(f, slots, base):
    path = DATA / "recipe/revision447.json"
    require(digest(path) == RECIPE_DIGEST, "4.47 规则摘要不符")
    recipe = read_json(path)
    expected = {**base, **recipe["changed"]}
    require(set(recipe["changed"]) == {P8, P15, PART_SUM}, "4.47 规则成员不符")
    crc = {}

    def replace(name, data):
        off, size, regular = slots[name]
        require(regular and len(data) == size and sha(data) == expected[name],
                f"4.47 成员重建失败 {name}")
        f.seek(off)
        require(f.write(data) == size, "4.47 成员短写")

    for name in (P8, P15):
        original = read(f, slots[name])
        require(sha(original) == base[name], "4.44 基础内容不匹配")
        result = bytearray(original)
        edits = recipe["edits"][name]
        for dst, src, n in edits["moves"]:
            require(n > 0 and 0 <= min(src, dst) and max(src, dst) + n <= len(result),
                    "4.47 引用越界")
            result[dst:dst+n] = original[src:src+n]
        for dst, packed in edits["rows"]:
            require(0 <= dst < len(result) and dst % 65536 == 0, "4.47 分块越界")
            n = min(65536, len(result) - dst)
            mask = zlib.decompress(base64.b64decode(packed, validate=True))
            require(len(mask) == n, "4.47 分块长度错误")
            a = int.from_bytes(result[dst:dst+n], "little")
            result[dst:dst+n] = (a ^ int.from_bytes(mask, "little")).to_bytes(n, "little")
        replace(name, result)
        crc[name] = b"%08x" % zlib.crc32(result)
        del original, result
    replace(PART_SUM, checksum(read(f, slots[PART_SUM]), SUMS[PART_SUM], crc))
    return expected
