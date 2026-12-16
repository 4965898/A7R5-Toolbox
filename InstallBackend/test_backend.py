# SPDX-License-Identifier: GPL-3.0-only
"""Bounded host-side tests. The Native class is never instantiated."""
import hashlib
import json
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
import unittest
import backend


class Fake:
    def __init__(self, *, ready=True, backup_ok=True, update_ok=True, changed=False, installed=False):
        self.ready, self.backup_ok, self.update_ok = ready, backup_ok, update_ok
        self.changed, self.installed = changed, installed
        self.calls = []
        self.raw = b"local test fixture only"
        digest = hashlib.sha256(self.raw).hexdigest()
        self.common = SimpleNamespace(PARTITION_BYTES=len(self.raw), SOURCE_SHA=digest,
                                      TARGET_SHA=digest if installed else "modified")
        self.base = dict(model="ILCE-7RM5", instance="fixture", kind="ordinary", location_id=123)

    def info(self):
        self.calls.append("info")

    def probe(self):
        self.calls.append("probe")
        return dict(model="ILCE-7RM5", driver_ready=self.ready, next_step="fixture")

    def identity(self):
        return dict(self.base, instance="changed" if self.changed else "fixture")

    def execute(self, request, job):
        self.calls.append(request["kind"])
        value = dict(kind=request["kind"], task_complete=True, device_IO=True, simulation=False,
                     can_replug=True, baseline=self.base)
        if request["kind"] == "backup":
            p = job / "session/partition1.logical.bin"
            p.parent.mkdir()
            p.write_bytes(self.raw)
            value.update(backup_complete=True, backup_sha256=self.common.SOURCE_SHA,
                         USB_recovered=True, preload_name="fixture", trust_state="installed" if self.installed else "original")
            if not self.backup_ok:
                value.update(task_complete=False, error="backup failed")
        else:
            value["report"] = {"complete_partition_readback_verified": self.update_ok}
            assert request["force_install"] is False
            manifest = json.loads(Path(request["backup_manifest"]).read_text())
            assert Path(manifest["backup_file"]).read_bytes() == self.raw
            if not self.update_ok:
                value.update(task_complete=False, error="write uncertain")
        return value


class BackendTests(unittest.TestCase):
    def run_case(self, fake, action="install", approved=True):
        with TemporaryDirectory() as d:
            p = Path(d)
            return backend.execute(dict(action=action, approved=approved, current="4.00"),
                                   p, fake, backend.Events(p/"events.jsonl"))

    def test_success_and_manifest(self):
        fake = Fake()
        self.assertEqual(self.run_case(fake)["state"], "prepared")
        self.assertEqual(fake.calls, ["probe", "backup", "update"])

    def test_not_ready_no_backup(self):
        f = Fake(ready=False)
        with self.assertRaises(ValueError): self.run_case(f)
        self.assertEqual(f.calls, ["probe"])

    def test_backup_failure_no_write(self):
        f = Fake(backup_ok=False)
        self.assertEqual(self.run_case(f)["stage"], "backup")
        self.assertNotIn("update", f.calls)

    def test_device_change_no_write(self):
        f = Fake(changed=True)
        with self.assertRaises(ValueError): self.run_case(f)
        self.assertNotIn("update", f.calls)

    def test_unknown_write_result_preserved(self):
        f = Fake(update_ok=False)
        self.assertFalse(self.run_case(f)["task_complete"])
        self.assertEqual(f.calls.count("update"), 1)

    def test_already_prepared(self):
        f = Fake(installed=True)
        self.assertTrue(self.run_case(f)["already_prepared"])
        self.assertNotIn("update", f.calls)

    def test_preimage_mismatch(self):
        f = Fake()
        f.common.SOURCE_SHA = "different"
        with self.assertRaises(ValueError): self.run_case(f)
        self.assertNotIn("update", f.calls)

    def test_confirmation(self):
        f = Fake()
        with self.assertRaises(ValueError): self.run_case(f, approved=False)
        self.assertEqual(f.calls, [])

    def test_info_does_not_probe(self):
        f = Fake()
        self.assertTrue(self.run_case(f, "info")["task_complete"])
        self.assertEqual(f.calls, ["info"])

    def test_failed_job_not_replayed(self):
        with TemporaryDirectory() as d:
            p = Path(d)
            request=dict(schema=1, action="install", approved=True, current="4.00", engine="fixture")
            (p/"request.json").write_text(json.dumps(request))
            f = Fake(update_ok=False)
            self.assertEqual(backend.main(["--job",d],lambda _:f),1)
            self.assertEqual(backend.main(["--job",d],lambda _:f),3)
            self.assertEqual(f.calls.count("update"),1)

    def test_exception_keeps_update_stage(self):
        class Broken(Fake):
            def execute(self, request, job):
                if request["kind"] == "update":
                    raise RuntimeError("interrupted")
                return super().execute(request, job)
        with TemporaryDirectory() as d:
            p=Path(d)
            (p/"request.json").write_text(json.dumps(dict(schema=1,action="install",approved=True,current="4.00",engine="fixture")))
            self.assertEqual(backend.main(["--job",d],lambda _:Broken()),1)
            result=json.loads((p/"summary.json").read_text())
            self.assertEqual(result["stage"],"update")
            self.assertTrue(result["write_result_unknown"])
            self.assertFalse(result["can_replug"])

    def test_unconfirmed_usb_is_explicit(self):
        result=self.run_case(Fake())
        self.assertTrue(result["task_complete"])
        self.assertTrue(result["screen_confirmation_pending"])
        self.assertFalse(result["USB_recovered"])

    def test_missing_identity_not_a_match(self):
        self.assertFalse(backend.same_camera({}, {}))

    def test_backup_recovery_must_be_positive(self):
        for recovered, error in [(False, None), (True, "changed"), (None, None)]:
            class Uncertain(Fake):
                def execute(self, request, job):
                    return dict(super().execute(request,job), USB_recovered=recovered, recovery_error=error)
            f = Uncertain()
            result = self.run_case(f)
            self.assertEqual(result["state"], "connection-uncertain")
            self.assertEqual(f.calls, ["probe", "backup"])

    def test_negative_readback_is_not_success(self):
        class Contradiction(Fake):
            def execute(self, request, job):
                return dict(super().execute(request,job),report={"complete_partition_readback_verified":False})
        self.assertTrue(self.run_case(Contradiction())["write_result_unknown"])

    def test_failure_before_device_io(self):
        class Early(Fake):
            def execute(self,request,job):
                return dict(kind="backup", device_IO=False,task_complete=False,can_replug=True,error="early")
        result=self.run_case(Early())
        self.assertEqual(result["state"],"not-started")
        self.assertFalse(result["device_IO"])

    def test_orphan_install_not_reentered(self):
        with TemporaryDirectory() as d:
            base=Path(d)/"InstallTasks"
            for key in ("old","new"):
                job=base/key
                job.mkdir(parents=True)
                (job/"request.json").write_text(json.dumps(dict(schema=1,action="install",
                    approved=True,current="4.00",engine="fixture")))
            (base/"old"/"STARTED").mkdir()
            f=Fake()
            self.assertEqual(backend.main(["--job",str(job)],lambda _:f),1)
            self.assertEqual(f.calls,[])


if __name__ == "__main__":
    unittest.main()

