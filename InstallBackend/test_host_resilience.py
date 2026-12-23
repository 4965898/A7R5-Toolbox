# SPDX-License-Identifier: GPL-3.0-only
"""Focused checks for the narrow host-timeout proof helpers."""
import hashlib
import unittest

from engine_compat import host_resilience


class USBTimeoutError(Exception):
    pass


class HostResilienceChecks(unittest.TestCase):
    def setUp(self):
        self.candidate = b"verified candidate bytes"
        self.sha = hashlib.sha256(self.candidate).hexdigest()
        self.report = {
            "native_write_complete": True,
            "native_full_readback_verified": True,
            "native_reopened_readback_verified": True,
            "native_logical_partition_sha256": self.sha,
        }
        self.options = dict(force=False, sector_readback=False,
                            expected_preload_absent=True)

    def test_native_proof_requires_all_three_flags_and_both_hashes(self):
        self.assertTrue(host_resilience.native_write_proof(self.report, self.sha, self.candidate))
        for key in ("native_write_complete", "native_full_readback_verified",
                    "native_reopened_readback_verified"):
            broken = dict(self.report)
            broken[key] = False
            self.assertFalse(host_resilience.native_write_proof(broken, self.sha, self.candidate))
        self.assertFalse(host_resilience.native_write_proof(
            dict(self.report, native_logical_partition_sha256="0" * 64), self.sha, self.candidate))
        self.assertFalse(host_resilience.native_write_proof(self.report, self.sha, b"other"))

    def test_state_repeat_timeout_only_after_full_proof_and_host_readback_path(self):
        self.assertTrue(host_resilience.state_repeat_timeout_allowed(
            self.report, self.sha, self.candidate, error=USBTimeoutError(), **self.options))
        self.assertFalse(host_resilience.state_repeat_timeout_allowed(
            self.report, self.sha, self.candidate, error=OSError("timeout"), **self.options))
        for key, value in (("force", True), ("sector_readback", True),
                           ("expected_preload_absent", False)):
            opts = dict(self.options)
            opts[key] = value
            self.assertFalse(host_resilience.state_repeat_timeout_allowed(
                self.report, self.sha, self.candidate, error=USBTimeoutError(), **opts))
        broken = dict(self.report)
        broken["native_reopened_readback_verified"] = False
        self.assertFalse(host_resilience.state_repeat_timeout_allowed(
            broken, self.sha, self.candidate, error=USBTimeoutError(), **self.options))


if __name__ == "__main__":
    unittest.main()
