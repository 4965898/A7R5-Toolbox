"""Only publication semantics are exercised, without building firmware."""
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
from r5core.engine import publish_directory


class PublicationTests(unittest.TestCase):
    def test_normal_rename(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            stage, dest = root / "stage", root / "dest"
            stage.mkdir()
            (stage / "receipt.txt").write_bytes(b"verified")
            with patch("r5core.engine.time.sleep") as sleep:
                publish_directory(stage, dest)
            self.assertEqual((dest / "receipt.txt").read_bytes(), b"verified")
            sleep.assert_not_called()

    def test_transient_windows_error(self):
        with tempfile.TemporaryDirectory() as folder:
            stage, dest = Path(folder) / "stage", Path(folder) / "dest"
            stage.mkdir()
            original = Path.rename
            calls = []

            def rename(path, target):
                calls.append(path)
                if len(calls) < 3:
                    error = PermissionError("transient")
                    error.winerror = 5
                    raise error
                return original(path, target)

            with patch.object(Path, "rename", rename), patch("r5core.engine.time.sleep") as sleep:
                publish_directory(stage, dest)
            self.assertTrue(dest.is_dir())
            self.assertEqual(len(calls), 3)
            self.assertEqual([c.args[0] for c in sleep.call_args_list], [0.2, 0.8])

    def test_persistent_error_is_bounded(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            stage, dest = root / "stage", root / "dest"
            stage.mkdir()
            (stage / "verified.txt").write_bytes(b"verified")
            error = PermissionError("persistent")
            error.winerror = 32
            with patch.object(Path, "rename", side_effect=error) as rename, patch("r5core.engine.time.sleep"):
                with self.assertRaises(PermissionError):
                    publish_directory(stage, dest)
            self.assertEqual(rename.call_count, 3)
            self.assertFalse(dest.exists())
            self.assertEqual((stage / "verified.txt").read_bytes(), b"verified")

    def test_other_error_is_not_retried(self):
        with tempfile.TemporaryDirectory() as folder:
            stage, dest = Path(folder) / "stage", Path(folder) / "dest"
            stage.mkdir()
            with patch.object(Path, "rename", side_effect=PermissionError("other")) as rename, patch("r5core.engine.time.sleep") as sleep:
                with self.assertRaises(PermissionError):
                    publish_directory(stage, dest)
            self.assertEqual(rename.call_count, 1)
            sleep.assert_not_called()

    def test_existing_destination_is_preserved(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            stage, dest = root / "stage", root / "dest"
            stage.mkdir()
            dest.mkdir()
            (dest / "keep.txt").write_bytes(b"old")
            with patch.object(Path, "rename") as rename:
                with self.assertRaises(ValueError):
                    publish_directory(stage, dest)
            rename.assert_not_called()
            self.assertEqual((dest / "keep.txt").read_bytes(), b"old")
