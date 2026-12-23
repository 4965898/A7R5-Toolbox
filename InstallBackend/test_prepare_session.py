# SPDX-License-Identifier: GPL-3.0-only
"""Offline orchestration tests for the no-write prepare session using fake USB modules."""
from pathlib import Path
from tempfile import TemporaryDirectory
from types import ModuleType, SimpleNamespace
import sys
import types
import unittest
from unittest.mock import patch

import prepare_session


class UsbError(Exception):
    pass


class Clock:
    def __init__(self):
        self.now = 0.0

    def __call__(self):
        return self.now

    def sleep(self, seconds):
        self.now += seconds


class Endpoint:
    def __init__(self, address, max_packet=512):
        self.bmAttributes = 2
        self.bEndpointAddress = address
        self.wMaxPacketSize = max_packet
        self.bInterval = 0


class Interface:
    bInterfaceNumber = 0
    bAlternateSetting = 0

    def __init__(self, interface_class=8, subclass=6, protocol=80, endpoints=None):
        self.bInterfaceClass = interface_class
        self.bInterfaceSubClass = subclass
        self.bInterfaceProtocol = protocol
        self.endpoints = endpoints or [Endpoint(2), Endpoint(129)]

    def __iter__(self):
        return iter(self.endpoints)


class Device:
    idVendor = 0x054C
    iProduct = 1

    def __init__(self, pid, state):
        self.idProduct = pid
        self.bus = 1
        self.port_numbers = [8]
        self.state = state
        self.writes = []
        self.controls = []

    def get_active_configuration(self):
        if self.idProduct == 0x0336:
            # Matches profile interface-2: vendor-specific service interface.
            return {(0, 0): Interface(255, 0, 0, [Endpoint(129), Endpoint(2),
                                                  Endpoint(131), Endpoint(4)])}
        return {(0, 0): Interface()}

    def write(self, data, *args, **kwargs):
        # Support both the fake-auth form (data) and the PyUSB form (endpoint, data).
        if isinstance(data, int) and args:
            data = args[0]
        self.writes.append(data)
        return len(data)

    def read(self, *args, **kwargs):
        return b""

    def ctrl_transfer(self, *args, **kwargs):
        self.controls.append(args)
        if self.idProduct == 0x0336 and not self.state.get("stay_in_service"):
            self.state["phase"] = "ordinary"
        return 0


class PipeStartDevice(Device):
    """Simulate libusb backend_error_code -9 (`Pipe error`) on vendor START."""
    pipe_code = -9

    def ctrl_transfer(self, *args, **kwargs):
        if len(args) >= 3 and args[0] == 0x43 and args[2] == prepare_session.START[1]:
            self.controls.append(args)
            error = UsbError("[Errno 32] Pipe error")
            error.backend_error_code = self.pipe_code
            raise error
        return super().ctrl_transfer(*args, **kwargs)


class BadPipeStartDevice(PipeStartDevice):
    pipe_code = -1


class FakeAuth:
    def __init__(self, driver):
        self.driver = driver

    def start(self):
        pass

    def authenticate(self):
        pid = self.driver.device.idProduct
        if pid == 0x0E0A:
            state = self.driver.device.state
            if state.get("no_service_attempts", 0) > 0:
                state["no_service_attempts"] -= 1
                state["phase"] = "ordinary"
            else:
                state["phase"] = "service_pending"
        elif pid == 0x0336:
            self.driver.device.state["phase"] = "service"

    def _sendAuthPacket(self, command, data=b""):
        return 0, b""


class PipeStartAuth(FakeAuth):
    """Use the real START/STOP vendor control path (like SonySenserAuthDevice)."""

    def start(self):
        self.driver.vendorRequestOut(*prepare_session.START)


class TimeoutReadAuth(FakeAuth):
    """Exercise the real Driver.write/read path with the default read timeout."""

    def start(self):
        self.driver.vendorRequestOut(*prepare_session.START)

    def authenticate(self):
        self.driver.write(b"\xff\xfe\x00\x00" + b"\0" * 512)
        self.driver.read(1)
        super().authenticate()


def modules(device_cls=Device, auth_cls=FakeAuth):
    """Install a minimal fake usb/system_dump/pmca import environment."""
    def find(find_all=False, idVendor=None, backend=None, **kwargs):
        state = find.state
        if state["phase"] == "ordinary":
            return [device_cls(0x0E0A, state)]
        if state["phase"] in ("service", "service_pending"):
            return [device_cls(0x0E0A, state), device_cls(0x0336, state)] if state["phase"] == "service" else [device_cls(0x0E0A, state)]
        return [device_cls(0x0E0A, state)]

    find.state = {"phase": "ordinary", "attempt": 1}
    usb = ModuleType("usb")
    usb.__path__ = []
    core = ModuleType("usb.core")
    core.find = find
    core.USBError = UsbError
    util = ModuleType("usb.util")
    util.get_string = lambda device, index: "ILCE-7RM5"
    util.dispose_resources = lambda device: None
    util.release_interface = lambda device, index: None
    backend = ModuleType("usb.backend")
    backend.__path__ = []
    libusb1 = ModuleType("usb.backend.libusb1")
    libusb1.get_backend = lambda **kwargs: object()
    usb.core, usb.util = core, util
    usb.backend = backend
    core.backend = backend
    backend.libusb1 = libusb1

    system_dump = ModuleType("system_dump")
    system_dump.__path__ = []
    core_mod = ModuleType("system_dump.core")
    core_mod.MODEL, core_mod.NORMAL_PID, core_mod.VID = "ILCE-7RM5", 0x0E0A, 0x054C
    env = ModuleType("system_dump.environment")
    env.PMCA = "."
    adapter = ModuleType("system_dump.usb_adapter")
    adapter.LIBUSB = "fake-libusb"

    def same_port(device, port):
        if (device.bus, tuple(device.port_numbers or ())) != port:
            raise ValueError("port changed")
        return True

    def validate_target(vid, pid, model):
        if (vid, pid, model) != (0x054C, 0x0E0A, "ILCE-7RM5"):
            raise ValueError("wrong target")

    adapter.same_port = same_port
    adapter.validate_target = validate_target
    adapter.claim_interface = lambda device, usb_util, log=None, **kwargs: False
    session = ModuleType("system_dump.session")
    session.unmount_camera = lambda device, log: None
    winhost = ModuleType("system_dump.winhost")
    system_dump.core, system_dump.environment, system_dump.usb_adapter = core_mod, env, adapter
    system_dump.session, system_dump.winhost = session, winhost
    pmca = ModuleType("pmca")
    pmca.__path__ = []
    pmca_usb = ModuleType("pmca.usb")
    pmca_usb.__path__ = []
    sony = ModuleType("pmca.usb.sony")
    sony.SonySenserAuthDevice = auth_cls
    return {"usb": usb, "usb.core": core, "usb.util": util, "usb.backend": backend,
            "usb.backend.libusb1": libusb1, "system_dump": system_dump,
            "system_dump.core": core_mod, "system_dump.environment": env,
            "system_dump.usb_adapter": adapter, "system_dump.session": session,
            "system_dump.winhost": winhost, "pmca": pmca, "pmca.usb": pmca_usb,
            "pmca.usb.sony": sony}, find


class RunPrepareChecks(unittest.TestCase):
    def _run(self, state, after_ensure="service", fake=None, **kwargs):
        if fake is None:
            fake, find = modules()
        else:
            find = fake["usb.core"].find
        find.state = state
        clock = Clock()
        ensured = []
        nodes = []

        def pnp_nodes():
            phase = state["phase"]
            if phase in ("service_pending", "service"):
                return [{"pid": 0x0E0A}, {"pid": 0x0336}]
            return [{"pid": 0x0E0A}]

        def ensure(pid):
            ensured.append(pid)
            state["phase"] = after_ensure
            return {"pid": f"{pid:04x}", "status": "installed"}

        with TemporaryDirectory() as temp, patch.dict(sys.modules, fake):
            report = prepare_session.run_prepare(
                Path(temp) / "prepare", pnp_nodes=pnp_nodes,
                ensure_service_driver=ensure, emit=lambda message: None,
                clock=clock, sleep=clock.sleep, **kwargs)
            self.assertTrue((Path(temp) / "prepare/prepare-result.json").is_file())
        return report, ensured

    def test_normal_two_stage_prepare_uses_no_file_or_camera_write(self):
        state = {"phase": "ordinary", "attempt": 1}
        report, ensured = self._run(state, wait_seconds=2, attempts=2, cooldown=1, return_seconds=1)
        self.assertTrue(report["first_authentication_passed"])
        self.assertTrue(report["second_authentication_passed"])
        self.assertTrue(report["service_identity_seen"])
        self.assertTrue(report["normal_return_observed"])
        self.assertTrue(report["prepare_passed"])
        self.assertEqual(ensured, [0x0336])
        self.assertEqual(report["camera_file_write_commands_sent"], False)
        self.assertEqual(report["preload_written"], False)
        self.assertEqual(report["card_formatted"], False)
        self.assertEqual(report["service_stop_attempts"], 1)

    def test_start_control_pipe_error_is_tolerated_like_upstream(self):
        fake, _ = modules(device_cls=PipeStartDevice, auth_cls=PipeStartAuth)
        state = {"phase": "ordinary", "attempt": 1}
        report, ensured = self._run(state, wait_seconds=2, attempts=2, cooldown=1,
                                    return_seconds=1, fake=fake)
        self.assertTrue(report["first_authentication_passed"])
        self.assertTrue(report["second_authentication_passed"])
        self.assertTrue(report["normal_return_observed"])
        self.assertTrue(report["prepare_passed"])
        self.assertEqual(ensured, [0x0336])

    def test_authenticate_real_read_path_keeps_timeout_helper_callable(self):
        fake, _ = modules(auth_cls=TimeoutReadAuth)
        state = {"phase": "ordinary", "attempt": 1}
        report, ensured = self._run(state, wait_seconds=2, attempts=2, cooldown=1,
                                    return_seconds=1, fake=fake)
        self.assertTrue(report["first_authentication_passed"])
        self.assertTrue(report["prepare_passed"])
        self.assertEqual(ensured, [0x0336])

    def test_start_control_other_usb_error_stops(self):
        fake, _ = modules(device_cls=BadPipeStartDevice, auth_cls=PipeStartAuth)
        state = {"phase": "ordinary", "attempt": 1}
        with self.assertRaisesRegex(RuntimeError, "Pipe error") as caught:
            self._run(state, wait_seconds=1, attempts=1, cooldown=0.01,
                      return_seconds=0.5, fake=fake)
        self.assertIn("阶段：service_start", str(caught.exception))

    def test_no_service_waits_for_ordinary_and_retries(self):
        state = {"phase": "ordinary", "attempt": 1, "no_service_attempts": 1}
        report, ensured = self._run(state, wait_seconds=0.3, attempts=2, cooldown=0.01,
                                    return_seconds=1)
        self.assertTrue(report["prepare_passed"])
        self.assertEqual(report["attempts"], [1, 2])
        self.assertEqual(ensured, [0x0336])
        self.assertTrue(report["normal_return_observed"])

    def test_service_seen_but_unopenable_stops_without_retry(self):
        state = {"phase": "ordinary", "attempt": 1}
        with self.assertRaisesRegex(RuntimeError, "接口无法打开"):
            self._run(state, after_ensure="service_pending", wait_seconds=0.25,
                      attempts=3, cooldown=0.01, return_seconds=0.5)

    def test_service_does_not_return_to_ordinary_stops(self):
        state = {"phase": "ordinary", "attempt": 1, "stay_in_service": True}
        with self.assertRaisesRegex(RuntimeError, "未恢复普通 USB"):
            self._run(state, wait_seconds=1, attempts=1, cooldown=0.01, return_seconds=0.25)

    def test_three_missing_service_attempts_stop(self):
        state = {"phase": "ordinary", "attempt": 1, "no_service_attempts": 3}
        with self.assertRaisesRegex(RuntimeError, "已尝试 3 次"):
            self._run(state, wait_seconds=0.05, attempts=3, cooldown=0.01, return_seconds=0.5)


if __name__ == "__main__":
    unittest.main()
