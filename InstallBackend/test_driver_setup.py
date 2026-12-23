# SPDX-License-Identifier: GPL-3.0-only
"""Offline tests for camera-only driver preparation and uninstall planning."""
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
import json
import unittest

import backend
import driver_prepare
import driver_setup
import driver_uninstall
import prepare_session


def node(pid, service="WinUSB", instance=None, hardware_id=None):
    return {
        "pid": pid,
        "service": service,
        "instance": instance or rf"USB\VID_054C&PID_{pid:04X}\TEST",
        "hardware_id": hardware_id or rf"USB\VID_054C&PID_{pid:04X}",
        "desc": "ILCE-7RM5",
    }


class Clock:
    def __init__(self):
        self.now = 0.0

    def __call__(self):
        return self.now

    def sleep(self, seconds):
        self.now += seconds


class DriverSetupChecks(unittest.TestCase):
    def test_bundled_installer_is_pinned_and_has_arguments_for_both_pids(self):
        path = driver_setup.ensure_wdi()
        self.assertTrue(path.is_file())
        self.assertEqual(driver_setup.sha256_file(path), driver_setup.WDI_SHA256)
        ordinary = driver_setup.wdi_arguments(driver_setup.ORDINARY_PID, Path("dest-0e0a"))
        service = driver_setup.wdi_arguments(driver_setup.SERVICE_PID, Path("dest-0336"))
        for args, pid in ((ordinary, "0x0E0A"), (service, "0x0336")):
            self.assertEqual(args[1:7], ["--vid", "0x054C", "--pid", pid, "--type", "0"])
            self.assertIn("--dest", args)
            self.assertNotIn("--wcid", args)
            self.assertNotIn("--silent", args)
            self.assertNotIn("--stealth-cert", args)
        self.assertEqual(driver_setup.normalize_pid("0x0336"), 0x0336)
        for bad in (0x096F, 0x0E8A, "0336", None):
            with self.assertRaises(ValueError):
                driver_setup.normalize_pid(bad)

    def test_precheck_rejects_foreign_service_mi_and_duplicate_nodes(self):
        driver_setup.validate_target_nodes([node(0x0E0A, "USBSTOR")])
        for bad in (
            [node(0x0E8A, "USBSTOR")],
            [node(0x0E0A, "WinUSB"), node(0x0336, "USBSTOR")],
            [node(0x0E0A, "WinUSB"), node(0x0E0A, "USBSTOR")],
            [node(0x0E0A, "WinUSB", instance=r"USB\VID_054C&PID_0E0A&MI_00\TEST")],
        ):
            with self.assertRaises(driver_setup.DriverSetupError):
                driver_setup.validate_target_nodes(bad)

    def test_existing_winusb_is_reused_without_running_installer(self):
        nodes = [node(0x0E0A), node(0x0336)]
        calls = []

        def runner(*args, **kwargs):
            calls.append((args, kwargs))
            raise AssertionError("must not run installer when WinUSB is already bound")

        with TemporaryDirectory() as temp:
            for pid in (0x0E0A, 0x0336):
                result = driver_setup.ensure_winusb(
                    pid, Path(temp), pnp_nodes=lambda: list(nodes), runner=runner)
                self.assertEqual(result["status"], "reused")
                self.assertFalse(result["driver_changed"])
        self.assertEqual(calls, [])

    def test_installs_only_the_missing_service_pid(self):
        nodes = [node(0x0E0A), node(0x0336, "USBSTOR")]
        calls = []

        def runner(args, **kwargs):
            calls.append((args, kwargs))
            nodes[1]["service"] = "WinUSB"
            return SimpleNamespace(returncode=0, stdout="installed", stderr="")

        with TemporaryDirectory() as temp:
            result = driver_setup.ensure_winusb(
                0x0336, Path(temp), pnp_nodes=lambda: list(nodes), runner=runner)
        self.assertEqual(result["status"], "installed")
        self.assertEqual(len(calls), 1)
        args, kwargs = calls[0]
        self.assertEqual(args[3:5], ["--pid", "0x0336"])
        self.assertFalse(kwargs["text"] is False)
        self.assertEqual(nodes[1]["service"], "WinUSB")

    def test_ordinary_usbstor_is_installed_and_detected(self):
        nodes = [node(0x0E0A, "USBSTOR")]
        calls = []

        def runner(args, **kwargs):
            calls.append(args)
            nodes[0]["service"] = "WinUSB"
            return SimpleNamespace(returncode=0, stdout="", stderr="")

        with TemporaryDirectory() as temp:
            result = driver_setup.ensure_winusb(
                0x0E0A, Path(temp), pnp_nodes=lambda: list(nodes), runner=runner)
        self.assertEqual(result["status"], "installed")
        self.assertEqual(result["before"]["services"], ["USBSTOR"])
        self.assertEqual(result["after"]["services"], ["WinUSB"])
        self.assertEqual(len(calls), 1)

    def test_existing_libusbk_and_libusb0_bindings_are_reused(self):
        calls = []

        def runner(*args, **kwargs):
            calls.append(args)
            raise AssertionError("must not run installer")

        with TemporaryDirectory() as temp:
            for service, pid in (("libusbK", 0x0E0A), ("libusb0", 0x0336)):
                result = driver_setup.ensure_winusb(
                    pid, Path(temp), pnp_nodes=lambda service=service, pid=pid: [node(pid, service)],
                    runner=runner)
                self.assertEqual(result["status"], "reused")
                self.assertTrue(result["before"]["usable"])
                self.assertFalse(result["driver_changed"])
            with self.assertRaises(driver_setup.DriverNotPresent):
                driver_setup.ensure_winusb(
                    0x0E0A, Path(temp), pnp_nodes=lambda: [], runner=runner)
        self.assertEqual(calls, [])

    def test_failed_or_timed_out_installer_is_not_retried(self):
        nodes = [node(0x0E0A, "USBSTOR")]
        calls = []

        def bad(args, **kwargs):
            calls.append(args)
            return SimpleNamespace(returncode=7, stdout="failed", stderr="reason")

        with TemporaryDirectory() as temp:
            with self.assertRaises(driver_setup.DriverSetupError):
                driver_setup.ensure_winusb(
                    0x0E0A, Path(temp), pnp_nodes=lambda: list(nodes), runner=bad)
            self.assertEqual(len(calls), 1)
            self.assertTrue((Path(temp) / "driver-0e0a.stdout.log").is_file())

        def timeout(args, **kwargs):
            import subprocess
            calls.append(args)
            raise subprocess.TimeoutExpired(args, 180, output="", stderr="slow")

        calls.clear()
        with TemporaryDirectory() as temp:
            with self.assertRaises(driver_setup.DriverSetupError):
                driver_setup.ensure_winusb(
                    0x0E0A, Path(temp), pnp_nodes=lambda: list(nodes), runner=timeout,
                    timeout=180)
        self.assertEqual(len(calls), 1)

    def test_prepare_job_orchestrates_ordinary_then_service_without_session_writes(self):
        nodes = [node(0x0E0A, "USBSTOR")]
        calls = []
        seen_pids = []

        def ensure(pid, job, *, pnp_nodes, emit):
            calls.append(("ensure", pid))
            seen_pids.append(pid)
            if pid == 0x0E0A:
                nodes[0]["service"] = "WinUSB"
            elif pid == 0x0336:
                existing = next((n for n in nodes if n["pid"] == 0x0336), None)
                if existing is None:
                    nodes.append(node(0x0336, "WinUSB"))
                else:
                    existing["service"] = "WinUSB"
            return {"pid": f"{pid:04x}", "status": "installed" if pid == 0x0336 else "reused"}

        def run_prepare(out, *, pnp_nodes, ensure_service_driver, emit):
            self.assertNotIn(0x0336, [n["pid"] for n in pnp_nodes()])
            nodes.append(node(0x0336, "USBSTOR"))
            # A real session calls this only when Windows PnP sees 0336.
            service_result = ensure_service_driver(0x0336)
            return {"prepare_passed": True, "normal_return_observed": True,
                    "service_driver_result": service_result}

        with TemporaryDirectory() as temp:
            result = driver_prepare.prepare_job(
                Path(temp), pnp_nodes=lambda: list(nodes), emit=lambda message: None,
                ensure_winusb_fn=ensure, run_prepare_fn=run_prepare)
        self.assertEqual(result["state"], "driver-ready")
        self.assertTrue(result["task_complete"])
        self.assertFalse(result["camera_firmware_written"])
        self.assertEqual(seen_pids, [0x0E0A, 0x0336])
        self.assertEqual([call[1] for call in calls], [0x0E0A, 0x0336])

    def test_prepare_job_reuses_both_existing_libusb_bindings_without_wdi(self):
        from functools import partial
        nodes = [node(0x0E0A, "libusbK")]
        calls = []

        def forbidden_runner(*args, **kwargs):
            calls.append(args)
            raise AssertionError("must not run wdi-simple when both bindings are usable")

        def fake_prepare(out, *, pnp_nodes, ensure_service_driver, emit):
            nodes.append(node(0x0336, "libusb0"))
            result = ensure_service_driver(0x0336)
            return {"prepare_passed": True, "normal_return_observed": True,
                    "service_driver_result": result}

        ensure = partial(driver_setup.ensure_winusb, runner=forbidden_runner)
        with TemporaryDirectory() as temp:
            result = driver_prepare.prepare_job(
                Path(temp), pnp_nodes=lambda: list(nodes), emit=lambda message: None,
                ensure_winusb_fn=ensure, run_prepare_fn=fake_prepare)
        self.assertEqual(calls, [])
        self.assertEqual(result["drivers"]["ordinary"]["status"], "reused")
        self.assertEqual(result["drivers"]["service"]["status"], "reused")
        self.assertIn("已有可用驱动", result["message"])

    def test_prepare_job_stops_when_session_does_not_pass(self):
        nodes = [node(0x0E0A)]
        with TemporaryDirectory() as temp:
            with self.assertRaises(driver_setup.DriverSetupError):
                driver_prepare.prepare_job(
                    Path(temp), pnp_nodes=lambda: list(nodes), emit=lambda message: None,
                    ensure_winusb_fn=lambda pid, job, **kw: {"status": "reused"},
                    run_prepare_fn=lambda out, **kw: {"prepare_passed": False,
                                                       "normal_return_observed": False})


class WaitForServiceChecks(unittest.TestCase):
    def test_service_hook_runs_once_and_resets_wait_deadline(self):
        clock = Clock()
        nodes = [node(0x0E0A)]
        obtained = object()
        ensured = []

        def pnp_nodes():
            # Windows PnP can see the service node before libusb can open it.
            return [node(0x0E0A), node(0x0336, "USBSTOR")] if clock.now >= 1 else [node(0x0E0A)]

        def ensure(pid):
            ensured.append(pid)
            clock.now += 8       # longer than the original 5s deadline
            nodes.append(node(0x0336, "WinUSB"))

        def find_service():
            return obtained if ensured else None

        device, prepared, seen = prepare_session.wait_for_service(
            seconds=5, find_service=find_service, pnp_nodes=pnp_nodes,
            ensure_service_driver=ensure, clock=clock, sleep=clock.sleep, poll=0.5)
        self.assertIs(device, obtained)
        self.assertTrue(prepared)
        self.assertEqual(ensured, [0x0336])
        self.assertIn(0x0336, seen)

    def test_never_seen_returns_without_hook(self):
        clock = Clock()
        ensured = []
        device, prepared, seen = prepare_session.wait_for_service(
            seconds=3, find_service=lambda: None,
            pnp_nodes=lambda: [node(0x0E0A)],
            ensure_service_driver=lambda pid: ensured.append(pid),
            clock=clock, sleep=clock.sleep, poll=0.5)
        self.assertIsNone(device)
        self.assertFalse(prepared)
        self.assertEqual(ensured, [])
        self.assertEqual(seen, [0x0E0A])

    def test_seen_but_unopenable_reports_prepared_without_retry(self):
        clock = Clock()
        ensured = []

        def ensure(pid):
            ensured.append(pid)

        device, prepared, seen = prepare_session.wait_for_service(
            seconds=3, find_service=lambda: None,
            pnp_nodes=lambda: [node(0x0E0A), node(0x0336, "USBSTOR")],
            ensure_service_driver=ensure, clock=clock, sleep=clock.sleep, poll=0.5)
        self.assertIsNone(device)
        self.assertTrue(prepared)
        self.assertEqual(ensured, [0x0336])
        self.assertIn(0x0336, seen)


class DriverUninstallChecks(unittest.TestCase):
    def _inf(self, folder, name, text):
        (Path(folder) / name).write_text(text, encoding="utf-8")

    def test_strict_models_accept_only_exact_ordinary_and_resolve_strings(self):
        good = ("[Manufacturer]\n%Sony%=Sony,NTamd64\n[Sony.NTamd64]\n"
                "%Dev%=Install, USB\\VID_054C&PID_0E0A\n")
        self.assertEqual(driver_uninstall.strict_target_models(good),
                         ["USB\\VID_054C&PID_0E0A"])
        string_good = ("[Manufacturer]\n%Sony%=Sony,NTamd64\n[Sony.NTamd64]\n"
                       "%Dev%=Install, USB\\%DeviceID%\n[Strings]\nDeviceID=\"VID_054C&PID_0E0A\"\n")
        self.assertEqual(driver_uninstall.strict_target_models(string_good),
                         ["USB\\VID_054C&PID_0E0A"])
        for bad in (
            "[Manufacturer]\n[MS]\n%Dev%=Install, USB\\VID_054C&PID_0E0A, USB\\MS_COMP_WINUSB\n",
            "[Manufacturer]\n%Sony%=MS,NTamd64\n[MS.NTamd64]\n%Dev%=Install, USB\\VID_054C&PID_0E0A\n%Dev2%=Install, PCI\\VEN_1234&DEV_5678\n",
            "[Manufacturer]\n%Sony%=MS,NTamd64\n[MS.NTamd64]\n%Dev%=Install\n[Strings]\nRef=\"USB\\VID_054C&PID_0E0A\"\n",
            "[Manufacturer]\n%Sony%=MS,NTamd64\n[MS.NTamd64]\n%Dev%=Install, USB\\VID_054C&PID_0336\n",
            "[Manufacturer]\n[MS]\n%Dev%=Install, USB\\VID_054C&PID_0E0A&MI_00\n",
        ):
            with self.assertRaises(driver_setup.DriverSetupError):
                driver_uninstall.strict_target_models(bad)

    def test_driver_inventory_parses_powershell_json(self):
        raw = (b'[{"id":"USB\\\\VID_054C&PID_0E0A\\\\A","name":"Sony A7R V",'
               b'"inf":"oem10.inf","provider":"libwdi"},'
               b'{"id":"USB\\\\VID_054C&PID_0336\\\\B","name":"Sony USB Device",'
               b'"inf":"oem11.inf","provider":"libwdi"}]')

        def runner(args, **kwargs):
            self.assertIn("Win32_PnPSignedDriver", args[-1])
            return SimpleNamespace(returncode=0, stdout=raw, stderr=b"")

        rows = driver_uninstall.inventory(runner=runner)
        self.assertEqual(len(rows), 2)
        self.assertEqual(rows[0]["inf"], "oem10.inf")
        self.assertEqual(rows[1]["id"], r"USB\VID_054C&PID_0336\B")

    def test_plan_targets_only_current_ordinary_oem_and_keeps_service(self):
        with TemporaryDirectory() as temp:
            inf = Path(temp) / "INF"
            inf.mkdir()
            self._inf(inf, "oem10.inf", "[Manufacturer]\n%Sony%=MS,NTamd64\n[MS.NTamd64]\n%Dev%=Install, USB\\VID_054C&PID_0E0A\n")
            self._inf(inf, "oem11.inf", "[Manufacturer]\n%Sony%=MS,NTamd64\n[MS.NTamd64]\n%Dev%=Install, USB\\VID_054C&PID_0336\n")
            rows = [{"id": r"USB\VID_054C&PID_0E0A\A", "inf": "oem10.inf"},
                    {"id": r"USB\VID_054C&PID_0336\B", "inf": "oem11.inf"}]
            plan = driver_uninstall.restore_plan(rows, inf)
            self.assertEqual(plan["state"], "plan")
            self.assertEqual(plan["inf_name"], "oem10.inf")
            self.assertEqual(plan["model_ids"], ["USB\\VID_054C&PID_0E0A"])
            # If the ordinary package also carries 0336, it is not removed.
            self._inf(inf, "oem12.inf", "[Manufacturer]\n%Sony%=MS,NTamd64\n[MS.NTamd64]\n%Dev%=Install, USB\\VID_054C&PID_0E0A, USB\\VID_054C&PID_0336\n")
            with self.assertRaises(driver_setup.DriverSetupError):
                driver_uninstall.restore_plan(
                    [{"id": r"USB\VID_054C&PID_0E0A\A", "inf": "oem12.inf"}], inf)
            # Shared with another device is refused.
            with self.assertRaises(driver_setup.DriverSetupError):
                driver_uninstall.restore_plan(
                    [{"id": r"USB\VID_054C&PID_0E0A\A", "inf": "oem10.inf"},
                     {"id": r"USB\VID_1234&PID_5678\Z", "inf": "oem10.inf"}], inf)
            # No ordinary OEM binding means no action; 0336-only packages are untouched.
            self.assertEqual(driver_uninstall.restore_plan(
                [{"id": r"USB\VID_054C&PID_0336\B", "inf": "oem11.inf"}], inf)["state"], "none")
            self.assertEqual(driver_uninstall.restore_plan(
                [{"id": r"USB\VID_054C&PID_0E0A\A", "inf": "usbstor.inf"}], inf)["state"], "none")

    def test_implicit_manufacturer_mixed_models_are_rejected(self):
        implicit_target = ("[Manufacturer]\nSony\n[Sony]\n"
                           "%Dev%=Install, USB\\VID_054C&PID_0E0A\n")
        self.assertEqual(driver_uninstall.strict_target_models(implicit_target),
                         ["USB\\VID_054C&PID_0E0A"])
        mixed = ("[Manufacturer]\n%Sony%=Sony,NTamd64\nOtherMfg\n"
                 "[Sony.NTamd64]\n%Dev%=Install, USB\\VID_054C&PID_0E0A\n"
                 "[OtherMfg]\n%Other%=Install, USB\\VID_1234&PID_5678\n")
        with self.assertRaises(driver_setup.DriverSetupError):
            driver_uninstall.strict_target_models(mixed)

    def test_model_section_edges(self):
        # A same-prefix install section is not a second models section.
        same_prefix = ("[Manufacturer]\n%Sony%=Sony,NTamd64\n"
                       "[Sony.NTamd64]\n%Dev%=Install, USB\\VID_054C&PID_0E0A\n"
                       "[Sony.NTamd64.Install]\nAddReg=SomeAddReg\n")
        self.assertEqual(driver_uninstall.strict_target_models(same_prefix),
                         ["USB\\VID_054C&PID_0E0A"])
        # A declared decorated models section that is missing must not be ignored.
        missing = ("[Manufacturer]\n%Sony%=Sony,NTamd64\n"
                   "[Sony]\n%Dev%=Install, USB\\VID_054C&PID_0E0A\n")
        with self.assertRaises(driver_setup.DriverSetupError):
            driver_uninstall.strict_target_models(missing)

    def test_catalog_must_match_declared_catalogfile(self):
        result, _, temp, _ = self._run_case(inf_catalog="camera.cat", export_catalog="camera.cat")
        self.assertEqual(result["state"], "msc-restored")
        with self.assertRaises(driver_setup.DriverSetupError):
            self._run_case(inf_catalog="camera.cat", export_catalog="other.cat")

    def test_multiple_ordinary_devices_are_refused(self):
        with TemporaryDirectory() as temp:
            inf = Path(temp) / "INF"; inf.mkdir()
            self._inf(inf, "oem10.inf",
                      "[Manufacturer]\n%Sony%=MS,NTamd64\n[MS.NTamd64]\n"
                      "%Dev%=Install, USB\\VID_054C&PID_0E0A\n")
            with self.assertRaises(driver_setup.DriverSetupError):
                driver_uninstall.restore_plan([
                    {"id": r"USB\VID_054C&PID_0E0A\A", "inf": "oem10.inf"},
                    {"id": r"USB\VID_054C&PID_0E0A\B", "inf": "oem10.inf"},
                ], inf)

    def _run_case(self, *, export_empty=False, export_code=0, delete_code=0,
                  scan_code=0, after_same=False, rows_after=None, export_layout="root",
                  inf_catalog=None, export_catalog="oem10.cat"):
        tempdir = TemporaryDirectory()
        self.addCleanup(tempdir.cleanup)
        temp = Path(tempdir.name)
        inf = temp / "INF"
        inf.mkdir()
        inf_text = ""
        if inf_catalog:
            inf_text += ("[Version]\nSignature=\"$Windows NT$\"\n"
                         "CatalogFile=" + inf_catalog + "\n")
        inf_text += "[Manufacturer]\n%Sony%=MS,NTamd64\n[MS.NTamd64]\n%Dev%=Install, USB\\VID_054C&PID_0E0A\n"
        self._inf(inf, "oem10.inf", inf_text)
        before = [{"id": r"USB\VID_054C&PID_0E0A\A", "inf": "oem10.inf"},
                  {"id": r"USB\VID_054C&PID_0336\B", "inf": "oem11.inf"}]
        after = before if after_same else (
            rows_after if rows_after is not None else
            [{"id": r"USB\VID_054C&PID_0E0A\A", "inf": "usbstor.inf"},
             {"id": r"USB\VID_054C&PID_0336\B", "inf": "oem11.inf"}])
        states = [before, before, after]
        calls = []
        logs = []

        def inventory_fn():
            return states.pop(0) if states else after

        def runner(args, **kwargs):
            calls.append(args)
            if "/export-driver" in args:
                if not export_empty:
                    dest = Path(args[3])
                    if export_layout == "original_subdir":
                        # Windows may export using the original INF name inside a subfolder.
                        dest = dest / "ILCE-7RM5"; dest.mkdir(parents=True, exist_ok=True)
                        (dest / "ILCE-7RM5.inf").write_bytes((inf / "oem10.inf").read_bytes())
                        (dest / "ILCE-7RM5.cat").write_bytes(b"catalog fixture")
                    else:
                        dest.mkdir(parents=True, exist_ok=True)
                        (dest / "oem10.inf").write_bytes((inf / "oem10.inf").read_bytes())
                        (dest / export_catalog).write_bytes(b"catalog fixture")
                return SimpleNamespace(returncode=export_code, stdout=b"export", stderr=b"")
            if "/delete-driver" in args:
                return SimpleNamespace(returncode=delete_code, stdout=b"delete", stderr=b"")
            if "/scan-devices" in args:
                return SimpleNamespace(returncode=scan_code, stdout=b"scan", stderr=b"")
            return SimpleNamespace(returncode=99, stdout=b"", stderr=b"")

        result = driver_uninstall.restore_msc_job(
            temp / "job", emit=logs.append, inventory_fn=inventory_fn,
            runner=runner, admin_check=lambda: True, inf_folder=inf)
        return result, calls, temp, inf

    def test_export_original_name_and_subdir_is_accepted(self):
        result, _, temp, _ = self._run_case(export_layout="original_subdir")
        self.assertEqual(result["state"], "msc-restored")
        self.assertTrue((temp / "job/exported-drivers/oem10/ILCE-7RM5/ILCE-7RM5.inf").is_file())
        report = json.loads((temp / "job/msc-restore-report.private.json").read_text(encoding="utf-8"))
        self.assertTrue(report["export_verified"])

    def test_after_absent_or_other_driver_is_not_success(self):
        service = {"id": r"USB\VID_054C&PID_0336\B", "inf": "oem11.inf"}
        for label, rows_after in (
            ("device_absent", [service]),
            ("other_oem", [{"id": r"USB\VID_054C&PID_0E0A\A", "inf": "oem99.inf"}, service]),
            ("empty_driver", [{"id": r"USB\VID_054C&PID_0E0A\A", "inf": ""}, service]),
            ("inventory_service_winusb", [{"id": r"USB\VID_054C&PID_0E0A\A", "inf": "usbstor.inf",
                                            "service": "WinUSB"}, service]),
            ("another_ordinary", [{"id": r"USB\VID_054C&PID_0E0A\A", "inf": "usbstor.inf"},
                                  {"id": r"USB\VID_054C&PID_0E0A\C", "inf": "usbstor.inf"}, service]),
            ("service_changed", [{"id": r"USB\VID_054C&PID_0E0A\A", "inf": "usbstor.inf"},
                                 {"id": r"USB\VID_054C&PID_0336\B", "inf": "oem99.inf"}]),
        ):
            with self.subTest(label=label):
                result, _, _, _ = self._run_case(rows_after=rows_after)
                self.assertEqual(result["state"], "msc-restore-uncertain")
                self.assertFalse(result["task_complete"])

    def test_report_keeps_each_stage_return_code(self):
        result, _, temp, _ = self._run_case(delete_code=3010)
        self.assertEqual(result["state"], "msc-restore-pending-reboot")
        report = json.loads((temp / "job/msc-restore-report.private.json").read_text(encoding="utf-8"))
        self.assertEqual(report["export_code"], 0)
        self.assertEqual(report["delete_code"], 3010)
        self.assertEqual(report["scan_code"], 0)
        self.assertTrue(report["reboot_required"])

    def test_export_and_delete_failures_leave_report(self):
        for stage in ("export", "delete"):
            with self.subTest(stage=stage), TemporaryDirectory() as temp:
                inf = Path(temp) / "INF"; inf.mkdir()
                self._inf(inf, "oem10.inf",
                          "[Manufacturer]\n%Sony%=MS,NTamd64\n[MS.NTamd64]\n"
                          "%Dev%=Install, USB\\VID_054C&PID_0E0A\n")
                before = [{"id": r"USB\VID_054C&PID_0E0A\A", "inf": "oem10.inf"},
                          {"id": r"USB\VID_054C&PID_0336\B", "inf": "oem11.inf"}]
                calls = []

                def runner(args, **kwargs):
                    calls.append(args)
                    if "/export-driver" in args:
                        if stage == "export":
                            return SimpleNamespace(returncode=7, stdout=b"", stderr=b"")
                        dest = Path(args[3]); dest.mkdir(parents=True, exist_ok=True)
                        (dest / "oem10.inf").write_bytes((inf / "oem10.inf").read_bytes())
                        (dest / "oem10.cat").write_bytes(b"catalog")
                        return SimpleNamespace(returncode=0, stdout=b"ok", stderr=b"")
                    if "/delete-driver" in args:
                        return SimpleNamespace(returncode=7, stdout=b"", stderr=b"")
                    return SimpleNamespace(returncode=0, stdout=b"ok", stderr=b"")

                with self.assertRaises(driver_setup.DriverSetupError):
                    driver_uninstall.restore_msc_job(
                        Path(temp) / "job", inventory_fn=lambda: before, runner=runner,
                        admin_check=lambda: True, inf_folder=inf)
                report = json.loads((Path(temp) / "job/msc-restore-report.private.json").read_text(encoding="utf-8"))
                if stage == "export":
                    self.assertEqual(report["state"], "msc-restore-export-failed")
                    self.assertEqual(report["export_code"], 7)
                    self.assertIsNone(report["delete_code"])
                    self.assertFalse(report["export_verified"])
                    self.assertFalse(any("/delete-driver" in c for c in calls))
                else:
                    self.assertEqual(report["state"], "msc-restore-delete-failed")
                    self.assertEqual(report["export_code"], 0)
                    self.assertEqual(report["delete_code"], 7)
                    self.assertTrue(report["export_verified"])
                    self.assertFalse(any("/scan-devices" in c for c in calls))

    def test_pnp_identity_disappears_or_changes_before_delete(self):
        instance = r"USB\VID_054C&PID_0E0A\A"
        for label, second in (
            ("disappears", []),
            ("instance_changes", [node(0x0E0A, instance=r"USB\VID_054C&PID_0E0A\OTHER")]),
        ):
            with self.subTest(label=label), TemporaryDirectory() as temp:
                inf = Path(temp) / "INF"; inf.mkdir()
                self._inf(inf, "oem10.inf",
                          "[Manufacturer]\n%Sony%=MS,NTamd64\n[MS.NTamd64]\n"
                          "%Dev%=Install, USB\\VID_054C&PID_0E0A\n")
                before = [{"id": instance, "inf": "oem10.inf"},
                          {"id": r"USB\VID_054C&PID_0336\B", "inf": "oem11.inf"}]
                calls = []
                seq = [[node(0x0E0A, instance=instance)], second]

                def pnp():
                    return seq.pop(0) if seq else second

                def runner(args, **kwargs):
                    calls.append(args)
                    if "/export-driver" in args:
                        dest = Path(args[3]); dest.mkdir(parents=True, exist_ok=True)
                        (dest / "oem10.inf").write_bytes((inf / "oem10.inf").read_bytes())
                        (dest / "oem10.cat").write_bytes(b"catalog")
                    return SimpleNamespace(returncode=0, stdout=b"ok", stderr=b"")

                with self.assertRaises(driver_setup.DriverSetupError):
                    driver_uninstall.restore_msc_job(
                        Path(temp) / "job", inventory_fn=lambda: before, runner=runner,
                        admin_check=lambda: True, inf_folder=inf, pnp_nodes=pnp)
                self.assertTrue(any("/export-driver" in c for c in calls))
                self.assertFalse(any("/delete-driver" in c for c in calls))

    def test_pnp_identity_missing_after_delete_is_uncertain(self):
        instance = r"USB\VID_054C&PID_0E0A\A"
        with TemporaryDirectory() as temp:
            inf = Path(temp) / "INF"; inf.mkdir()
            self._inf(inf, "oem10.inf",
                      "[Manufacturer]\n%Sony%=MS,NTamd64\n[MS.NTamd64]\n"
                      "%Dev%=Install, USB\\VID_054C&PID_0E0A\n")
            before = [{"id": instance, "inf": "oem10.inf"},
                      {"id": r"USB\VID_054C&PID_0336\B", "inf": "oem11.inf"}]
            after = [{"id": instance, "inf": "usbstor.inf"},
                     {"id": r"USB\VID_054C&PID_0336\B", "inf": "oem11.inf"}]
            states = [before, before, after]
            pnp_seq = [[node(0x0E0A, instance=instance)],
                       [node(0x0E0A, instance=instance)], []]

            def runner(args, **kwargs):
                if "/export-driver" in args:
                    dest = Path(args[3]); dest.mkdir(parents=True, exist_ok=True)
                    (dest / "oem10.inf").write_bytes((inf / "oem10.inf").read_bytes())
                    (dest / "oem10.cat").write_bytes(b"catalog")
                return SimpleNamespace(returncode=0, stdout=b"ok", stderr=b"")

            result = driver_uninstall.restore_msc_job(
                Path(temp) / "job", inventory_fn=lambda: states.pop(0), runner=runner,
                admin_check=lambda: True, inf_folder=inf,
                pnp_nodes=lambda: pnp_seq.pop(0) if pnp_seq else [])
            self.assertEqual(result["state"], "msc-restore-uncertain")
            self.assertFalse(result["task_complete"])
            # Delete was already executed; the message must not claim otherwise.
            self.assertNotIn("未执行删除", result["message"])
            self.assertIn("无法确认", result["message"])

    def test_pnp_service_winusb_or_empty_after_delete_is_uncertain(self):
        instance = r"USB\VID_054C&PID_0E0A\A"
        for bad_service in ("WinUSB", "", "libusbK"):
            with self.subTest(service=bad_service), TemporaryDirectory() as temp:
                inf = Path(temp) / "INF"; inf.mkdir()
                self._inf(inf, "oem10.inf",
                          "[Manufacturer]\n%Sony%=MS,NTamd64\n[MS.NTamd64]\n"
                          "%Dev%=Install, USB\\VID_054C&PID_0E0A\n")
                before = [{"id": instance, "inf": "oem10.inf"},
                          {"id": r"USB\VID_054C&PID_0336\B", "inf": "oem11.inf"}]
                after = [{"id": instance, "inf": "usbstor.inf", "service": "USBSTOR"},
                         {"id": r"USB\VID_054C&PID_0336\B", "inf": "oem11.inf"}]
                states = [before, before, after]
                pnp_seq = [[node(0x0E0A, instance=instance)],
                           [node(0x0E0A, instance=instance)],
                           [node(0x0E0A, service=bad_service, instance=instance)]]

                def runner(args, **kwargs):
                    if "/export-driver" in args:
                        dest = Path(args[3]); dest.mkdir(parents=True, exist_ok=True)
                        (dest / "oem10.inf").write_bytes((inf / "oem10.inf").read_bytes())
                        (dest / "oem10.cat").write_bytes(b"catalog")
                    return SimpleNamespace(returncode=0, stdout=b"ok", stderr=b"")

                result = driver_uninstall.restore_msc_job(
                    Path(temp) / "job", inventory_fn=lambda: states.pop(0), runner=runner,
                    admin_check=lambda: True, inf_folder=inf,
                    pnp_nodes=lambda: pnp_seq.pop(0) if pnp_seq else [])
                self.assertEqual(result["state"], "msc-restore-uncertain")
                self.assertFalse(result["task_complete"])
                report = json.loads((Path(temp) / "job/msc-restore-report.private.json").read_text(encoding="utf-8"))
                self.assertFalse(report["restored"])
                self.assertFalse(report["pnp_identity_after"])

    def test_export_verify_then_delete_keeps_0336(self):
        result, calls, temp, inf = self._run_case()
        self.assertEqual(result["state"], "msc-restored")
        self.assertTrue(result["task_complete"])
        self.assertEqual(result["removed_packages"], ["oem10.inf"])
        self.assertTrue(result["service_unchanged"])
        self.assertTrue(any("/export-driver" in c for c in calls))
        self.assertTrue(any("/delete-driver" in c for c in calls))
        self.assertTrue(any("/scan-devices" in c for c in calls))
        self.assertLess(next(i for i, c in enumerate(calls) if "/export-driver" in c),
                        next(i for i, c in enumerate(calls) if "/delete-driver" in c))
        self.assertTrue((temp / "job/exported-drivers/oem10/oem10.inf").is_file())
        report = json.loads((temp / "job/msc-restore-report.private.json").read_text(encoding="utf-8"))
        self.assertEqual(report["state"], "msc-restored")
        self.assertTrue(report["restored"])
        self.assertTrue(report["restored_evidence"])
        self.assertFalse(report["service_identity_touched"])
        before_text = (temp / "job/msc-restore-before.private.json").read_text(encoding="utf-8")
        self.assertNotIn("USB\\\\VID_054C&PID_0336", before_text)  # no 0336 device ID persisted
        before = json.loads(before_text)
        self.assertNotIn("ordinary_id", before)  # no target device instance persisted

    def test_empty_or_incomplete_export_prevents_delete(self):
        for kwargs in ({"export_empty": True},):
            with self.assertRaises(driver_setup.DriverSetupError) as ctx:
                self._run_case(**kwargs)
            self.assertNotIn("delete", str(ctx.exception).lower())

    def test_export_reboot_code_is_not_lost_and_scan_still_runs(self):
        result, calls, _, _ = self._run_case(export_code=3010)
        self.assertEqual(result["state"], "msc-restore-pending-reboot")
        self.assertTrue(result["reboot_required"])
        self.assertTrue(any("/scan-devices" in c for c in calls))

    def test_delete_reboot_code_does_not_skip_scan(self):
        result, calls, temp, _ = self._run_case(delete_code=3010)
        self.assertEqual(result["state"], "msc-restore-pending-reboot")
        self.assertTrue(any("/scan-devices" in c for c in calls))
        report = json.loads((temp / "job/msc-restore-report.private.json").read_text(encoding="utf-8"))
        self.assertFalse(report["restored"])
        self.assertTrue(report["restored_evidence"])
        self.assertEqual(report["state"], "msc-restore-pending-reboot")

    def test_scan_failure_keeps_removed_result_but_does_not_claim_msc_restored(self):
        result, calls, temp, _ = self._run_case(scan_code=5)
        self.assertEqual(result["state"], "msc-restore-pending-scan")
        self.assertEqual(result["removed_packages"], ["oem10.inf"])
        self.assertFalse(result["reboot_required"])
        report = json.loads((temp / "job/msc-restore-report.private.json").read_text(encoding="utf-8"))
        self.assertFalse(report["restored"])
        self.assertTrue(report["restored_evidence"])
        self.assertEqual(report["state"], "msc-restore-pending-scan")

    def test_unchanged_binding_after_delete_is_not_success(self):
        result, _, _, _ = self._run_case(after_same=True)
        self.assertEqual(result["state"], "msc-restore-uncertain")
        self.assertFalse(result["task_complete"])
        self.assertEqual(result["removed_packages"], [])

    def test_service_identity_or_admin_required(self):
        with TemporaryDirectory() as temp:
            with self.assertRaises(driver_setup.DriverSetupError):
                driver_uninstall.restore_msc_job(
                    Path(temp), inventory_fn=lambda: [], admin_check=lambda: False)
            with self.assertRaises(driver_setup.DriverSetupError):
                driver_uninstall.restore_msc_job(
                    Path(temp), inventory_fn=lambda: [], admin_check=lambda: True,
                    pnp_nodes=lambda: [node(0x0336)], inf_folder=Path(temp))
            calls = []
            result = driver_uninstall.restore_msc_job(
                Path(temp), inventory_fn=lambda: [], admin_check=lambda: True,
                runner=lambda *a, **k: calls.append(a),
                inf_folder=Path(temp))
            self.assertEqual(result["state"], "msc-unchanged")
            self.assertEqual(calls, [])


class BackendActionChecks(unittest.TestCase):
    def test_prepare_and_restore_are_explicit_and_do_not_touch_install_flow(self):
        class Events:
            def __init__(self):
                self.messages = []

            def emit(self, stage, message):
                self.messages.append((stage, message))

        class Native:
            def __init__(self):
                self.calls = []

            def prepare(self, folder, events, trace):
                self.calls.append(("prepare", folder))
                trace.update(stage="driver-ready", device_IO=True)
                return {"state": "driver-ready", "task_complete": True, "device_IO": True,
                        "camera_firmware_written": False, "message": "ready"}

            def restore_msc(self, folder, events, trace):
                self.calls.append(("restore_msc", folder))
                trace.update(stage="restore-msc", device_IO=False)
                return {"state": "msc-restored", "task_complete": True,
                        "device_IO": False, "camera_firmware_written": False,
                        "message": "removed"}

        with TemporaryDirectory() as temp:
            folder = Path(temp)
            events = Events()
            native = Native()
            for action in ("prepare", "restore-msc"):
                with self.assertRaises(ValueError):
                    backend.execute({"action": action}, folder, native, events)
            self.assertEqual(native.calls, [])
            trace = {}
            prepared = backend.execute({"action": "prepare", "approved": True},
                                       folder, native, events, trace)
            self.assertEqual(prepared["state"], "driver-ready")
            self.assertEqual(trace["stage"], "driver-ready")
            trace = {}
            removed = backend.execute({"action": "restore-msc", "approved": True},
                                      folder, native, events, trace)
            self.assertEqual(removed["state"], "msc-restored")
            self.assertEqual(trace["stage"], "restore-msc")
            self.assertEqual([call[0] for call in native.calls], ["prepare", "restore_msc"])

    def test_backend_main_whitelist_accepts_prepare_and_restore_msc(self):
        import json

        class Native:
            def prepare(self, folder, events, trace):
                return {"state": "driver-ready", "task_complete": True, "message": "ready",
                        "device_IO": False, "camera_firmware_written": False}

            def restore_msc(self, folder, events, trace):
                return {"state": "msc-unchanged", "task_complete": True,
                        "message": "unchanged", "device_IO": False,
                        "camera_firmware_written": False}

        with TemporaryDirectory() as temp:
            data = Path(temp)
            for action in ("prepare", "restore-msc"):
                folder = data / "DriverJobs" / action
                folder.mkdir(parents=True)
                engine = data / "InstallRuntime" / "v1.0" / "A7R5-Studio" / "A7R5Studio" / "engine"
                (folder / "request.json").write_text(json.dumps({
                    "schema": 1, "action": action, "approved": True, "engine": str(engine)
                }), encoding="utf-8")
                code = backend.main(["--job", str(folder)], factory=lambda engine: Native())
                self.assertEqual(code, 0)
                summary = json.loads((folder / "summary.json").read_text(encoding="utf-8"))
                self.assertTrue(summary["task_complete"])

    def test_job_root_action_and_engine_mismatch_are_rejected(self):
        with TemporaryDirectory() as temp:
            data = Path(temp)
            engine = data / "InstallRuntime" / "v1.0" / "A7R5-Studio" / "A7R5Studio" / "engine"
            cases = [
                ("InstallTasks", "restore-msc", str(engine)),
                ("DriverJobs", "install", str(engine)),
                ("DriverJobs", "prepare", str(data / "elsewhere")),
                ("Elsewhere", "prepare", str(engine)),
            ]
            for index, (root, action, engine_path) in enumerate(cases):
                job = data / root / f"job{index}"
                job.mkdir(parents=True)
                (job / "request.json").write_text(json.dumps({
                    "schema": 1, "action": action, "approved": True, "engine": engine_path
                }), encoding="utf-8")
                called = []
                code = backend.main(["--job", str(job)], factory=lambda e: called.append(e))
                self.assertNotEqual(code, 0, (root, action, engine_path))
                self.assertEqual(called, [])
                summary = json.loads((job / "summary.json").read_text(encoding="utf-8"))
                self.assertFalse(summary["task_complete"])

    def test_driver_job_in_other_root_blocks_an_install_job(self):
        with TemporaryDirectory() as temp:
            data = Path(temp)
            engine = data / "InstallRuntime" / "v1.0" / "A7R5-Studio" / "A7R5Studio" / "engine"
            active = data / "DriverJobs" / "prepare"
            active.mkdir(parents=True)
            (active / "request.json").write_text(json.dumps({
                "schema": 1, "action": "prepare", "approved": True, "engine": str(engine)
            }), encoding="utf-8")
            (active / "STARTED").mkdir()
            job = data / "InstallTasks" / "install"
            job.mkdir(parents=True)
            (job / "request.json").write_text(json.dumps({
                "schema": 1, "action": "install", "approved": True, "current": "4.00",
                "engine": str(engine)
            }), encoding="utf-8")
            called = []
            code = backend.main(["--job", str(job)], factory=lambda e: called.append(e))
            self.assertNotEqual(code, 0)
            self.assertEqual(called, [])
            summary = json.loads((job / "summary.json").read_text(encoding="utf-8"))
            self.assertIn("系统任务", summary["message"])

    def test_backend_main_rejects_unknown_action(self):
        import json
        with TemporaryDirectory() as temp:
            folder = Path(temp)
            (folder / "request.json").write_text(json.dumps({
                "schema": 1, "action": "arbitrary", "approved": True, "engine": "."
            }), encoding="utf-8")
            code = backend.main(["--job", str(folder)], factory=lambda engine: object())
            self.assertNotEqual(code, 0)
            summary = json.loads((folder / "summary.json").read_text(encoding="utf-8"))
            self.assertFalse(summary["task_complete"])


if __name__ == "__main__":
    unittest.main()
