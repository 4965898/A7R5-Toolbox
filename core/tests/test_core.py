import base64
import hashlib
import io
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from r5core import engine
from r5core.history import History, plan, number
from r5core.format import DATA, PUBLIC, set_header, read_json, identify
from r5core.patches import edit
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import padding, utils


class VersionTests(unittest.TestCase):
    def test_decimal_carry(self):
        self.assertEqual(plan("4.09")["main"], "4.10")
        self.assertEqual(plan("4.00")["rescue"], "4.02")
        self.assertEqual(plan("4.96")["rescue"], "4.98")

    def test_release_and_custom(self):
        self.assertEqual(plan("4.43", "release")["main"], "4.44")
        self.assertEqual(plan("4.50", "4.63", "4.80")["rescue"], "4.80")

    def test_boundaries(self):
        for args in [
            ("4.97",),
            ("4.99",),
            ("4.44", "release"),
            ("4.44", "4.43"),
            ("4.01", "4.02", "4.02"),
            ("4.00", "4.01", "4.99"),
        ]:
            with self.subTest(args=args), self.assertRaises(ValueError):
                plan(*args)

    def test_invalid_version(self):
        for item in ["4.1", "4.100", "5.00", "4.2d", "4.０１", " 4.05", 4.1]:
            with self.assertRaises(ValueError):
                number(item)

    def test_bcd_header(self):
        f = io.BytesIO(bytes(512))
        set_header(f, "4.51")
        self.assertEqual(f.getvalue()[32:34], bytes([0x51, 4]))

    def test_table(self):
        key = serialization.load_pem_public_key(PUBLIC.read_bytes())
        table = read_json(DATA / "versions.json")
        for start, role in [(1, "main"), (2, "rescue")]:
            self.assertEqual(
                set(table[role]), {f"4.{v:02}" for v in range(start, start + 97)}
            )
            for h, s in table[role].values():
                key.verify(
                    base64.b64decode(s),
                    bytes.fromhex(h),
                    padding.PKCS1v15(),
                    utils.Prehashed(hashes.SHA256()),
                )


class ModuleTests(unittest.TestCase):
    def test_variants(self):
        key = serialization.load_pem_public_key(PUBLIC.read_bytes())
        distinct = set()
        for mask in range(15):
            option = engine.variant(mask)
            self.assertEqual(147, len(option["expected"]))
            self.assertEqual(
                {f"4.{n:02}" for n in range(1, 98)}, set(option["versions"])
            )
            for digest, signature in option["versions"].values():
                key.verify(
                    base64.b64decode(signature),
                    bytes.fromhex(digest),
                    padding.PKCS1v15(),
                    utils.Prehashed(hashes.SHA256()),
                )
                distinct.add(digest)
        self.assertEqual(15 * 97, len(distinct))

    def test_invalid_selection(self):
        for value in [16, -1, True, "1"]:
            with self.assertRaises(ValueError):
                engine.variant(value)


class LocalTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.dir = Path(tmp.name)
        self.store = History(self.dir / "test.db")
        self.addCleanup(self.store.close)
        self.store.register("一号", "4.43", "user")
        self.batch = "a" * 32
        self.store.generated(
            "一号",
            self.dir,
            {
                "batch": self.batch,
                "artifacts": [
                    dict(version="4.44", role="main", baseline="4.44", sha256="b" * 64),
                    dict(
                        version="4.45", role="rescue", baseline="4.38", sha256="c" * 64
                    ),
                ],
            },
        )

    def test_state(self):
        for status in ["copied", "installed"]:
            self.store.record("一号", self.batch, "main", status)
            self.assertEqual(self.store.profile("一号")["current"], "4.43")
        self.store.record("一号", self.batch, "main", "confirmed")
        self.assertEqual(self.store.profile("一号")["current"], "4.44")
        with self.assertRaises(ValueError):
            self.store.record("一号", self.batch, "main", "installed")
        self.store.record("一号", self.batch, "rescue", "confirmed")
        self.assertEqual(self.store.profile("一号")["origin"], "R5 Core 4.38")
        self.assertEqual(self.store.profile("一号")["current"], "4.45")

    def test_verified_unchanged(self):
        with self.assertRaises(ValueError):
            self.store.record("一号", self.batch, "main", "unchanged", "4.43")
        self.store.record("一号", self.batch, "main", "installed")
        self.store.register("一号", "4.43", "user")
        with self.assertRaises(ValueError):
            self.store.check_pending("一号")
        for v in [None, "4.42", "4.44"]:
            with self.assertRaises(ValueError):
                self.store.record("一号", self.batch, "main", "unchanged", v)
        self.store.record("一号", self.batch, "main", "unchanged", "4.43")
        self.store.check_pending("一号")
        self.assertEqual(self.store.profile("一号")["current"], "4.43")
        with self.assertRaises(ValueError):
            self.store.record("一号", self.batch, "main", "confirmed")
        path = self.dir / "export.json"
        self.store.export("一号", path)
        other = History(self.dir / "restore.db")
        self.addCleanup(other.close)
        other.restore(path)
        state = other.snapshot("一号")
        self.assertEqual(state["packages"][0]["status"], "unchanged")
        self.assertEqual([e["kind"] for e in state["events"]][-4:], ["installed", "declared", "unchanged", "imported"])

    def test_other_camera(self):
        self.store.register("two", "4.01", "user")
        with self.assertRaises(ValueError):
            self.store.record("two", self.batch, "main", "confirmed")
        self.assertFalse(self.store.snapshot("two")["packages"])

    def test_concurrent_edit(self):
        old = self.store.profile("一号")
        self.store.register("一号", "4.44", "external")
        with self.assertRaises(ValueError):
            self.store.lock_profile(old)

    def test_export(self):
        p = self.dir / "data.json"
        self.store.export("一号", p)
        with self.assertRaises(FileExistsError):
            self.store.export("一号", p)
        with self.assertRaises(ValueError):
            self.store.restore(p)
        other = History(self.dir / "new.db")
        self.addCleanup(other.close)
        self.assertEqual(other.restore(p)["current"], "4.43")
        self.assertIsNone(other.snapshot("一号")["packages"][0]["folder"])

    def test_invalid_import_atomic(self):
        p = self.dir / "data.json"
        self.store.export("一号", p)
        doc = read_json(p)
        doc["camera"]["name"] = "mismatch"
        p.write_text(json.dumps(doc))
        with self.assertRaises(ValueError):
            self.store.restore(p)
        self.assertEqual(len(self.store.profiles()), 1)

    def test_incomplete_input(self):
        p = self.dir / "x"
        p.write_bytes(b"ignore")
        with self.assertRaises(ValueError):
            identify([p, p])
        with self.assertRaises(ValueError):
            edit(bytearray(8), ["7 u16 0123"], {})
        with self.assertRaises(ValueError):
            engine.verify(p, "main", "4.44")

    def test_cleanup_on_cancel(self):
        def progress(stage, role=None):
            if stage == "donor":
                raise InterruptedError()

        out = self.dir / "out"
        with patch.object(engine, "identify", return_value=(None, None)), patch.object(
            engine, "targets"
        ), self.assertRaises(InterruptedError):
            engine.make_pair([], out, plan("4.00"), progress)
        self.assertFalse(list(out.iterdir()))


if __name__ == "__main__":
    unittest.main()
