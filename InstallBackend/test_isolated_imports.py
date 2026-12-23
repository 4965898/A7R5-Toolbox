# SPDX-License-Identifier: GPL-3.0-only
"""Regression for the host launching backend.py with isolated mode (-I).

Isolated mode excludes the script directory, so adjacent reviewed driver
adapters must remain importable through the backend's explicit path setup.
No camera, UAC, driver or installer action is performed here.
"""
import subprocess
import sys
from pathlib import Path
import unittest


class IsolatedBackendImportTests(unittest.TestCase):
    def test_isolated_mode_imports_driver_adapters(self):
        backend = Path(__file__).with_name("backend.py")
        code = (
            "from pathlib import Path\n"
            "p = Path(%r)\n"
            "ns = {'__file__': str(p), '__name__': 'backend_test', '__package__': None}\n"
            "exec(compile(p.read_text(encoding='utf-8'), str(p), 'exec'), ns)\n"
            "import driver_setup, driver_prepare, driver_uninstall, prepare_session\n"
            "print('isolated imports ok')\n"
        ) % str(backend)
        result = subprocess.run([sys.executable, "-I", "-c", code],
                                cwd=str(backend.parent), capture_output=True, text=True, timeout=30)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("isolated imports ok", result.stdout)


if __name__ == "__main__":
    unittest.main()
