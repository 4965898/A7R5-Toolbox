import unittest, struct
from r5core.patches import ROOT, edit, targets, AUTO_BASE
from r5core.sprites import pixels, paint, native_lz77_stream, MP
from r5core.format import read_json
from maintainer.audit_literals import match


class Recipes(unittest.TestCase):
    def test_sources_and_numbers(self):
        buf = bytearray(25)
        edit(
            buf,
            [
                "# empty",
                "0 r5 1 2 # sample",
                "2 cr 0 1",
                "3 u8 ff",
                "4 u16 cdef",
                "6 u32 abcdef12",
                "a series 3 a 3",
                "16 fill 3 bc",
            ],
            {"r5": b"cab", "cr": b"c"},
        )
        self.assertEqual(
            buf,
            b"abc\xff"
            + struct.pack("<HIIII", 0xCDEF, 0xABCDEF12, 10, 13, 16)
            + b"\xbc" * 3,
        )

    def test_invalid(self):
        for line in [
            "0 cr 1 2",
            "0 invalid 2",
            "0 branch 1",
            "0 move 10",
            "0 series 200 0 0",
            "0 fill f 1",
            "7 u32 1",
        ]:
            with self.subTest(line=line), self.assertRaises(ValueError):
                edit(bytearray(8), [line], {"cr": b"xx"})

    def test_thumb(self):
        buf = bytearray.fromhex("00f000f840f20003c0f20003")
        edit(buf, [f"0 branch {AUTO_BASE:x}", "4 move ffff", "8 move abcd"], {})
        self.assertEqual(buf.hex(), "fff7feff4ff6ff73caf6cd33")

    def test_overlay(self):
        self.assertEqual(
            paint([3, 1, 42, ["fff0"], [".0"]], lambda i: b"abcdxy"), b"ab\xf0\xffxy"
        )

    def test_blocks(self):
        data = bytes(range(256)) * 32 + bytes(11)
        self.assertEqual(pixels(native_lz77_stream(data)), data)

    def test_two_banks(self):
        for orientation in (23, 32):
            art = read_json(ROOT / f"art{orientation}.json")
            self.assertEqual(len(art["order"]), 460)
            self.assertEqual(
                [j for j, key in enumerate(art["order"]) if key is None],
                list(range(250, 250 + len(MP))),
            )
            self.assertEqual(set(art["drawings"]), set(art["order"]) - {None})

    def test_audit_scanner(self):
        win = int.from_bytes(b"12345678", "little")
        self.assertEqual(match(b"00" + b"12345678", {win: 123}), {123: 2})
        self.assertFalse(match(b"12345679", {win: 123}))

    def test_baselines(self):
        for entry in targets().values():
            self.assertEqual(len(entry["expected"]), 147)
            self.assertEqual(len(entry["files"]), 5)
