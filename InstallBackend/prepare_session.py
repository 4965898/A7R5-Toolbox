"""Read-only two-stage service connection test used only by driver preparation.

It uses the upstream DaCong v1.0 USB/auth primitives but sends no file or
firmware command.  Its only post-auth control request is the normal STOP used
to leave service mode.  The upstream archive is not modified; the normal backup
and update sessions keep using the original ``system_dump.session``.
"""
from __future__ import annotations

import json
import struct
import time
import traceback
from datetime import datetime, timezone
from pathlib import Path

START = (1, 0x37FF, 0xD7AA)
STOP = (1, 0xC800, 0x2855)
NORMAL_PID = 0x0E0A
SERVICE_PID = 0x0336
VID = 0x054C


class PrepareOperation:
    """No-read/no-write operation contract required by the upstream Driver."""

    safe_to_stop = True
    strict_usb_reads = False
    usb_read_size = 32768

    def __init__(self):
        self.interfaces_seen = 0

    def interface_checked(self, device, interface) -> None:
        observed = {
            "number": int(interface.bInterfaceNumber),
            "alternate": int(interface.bAlternateSetting),
            "interface_class": int(interface.bInterfaceClass),
            "subclass": int(interface.bInterfaceSubClass),
            "protocol": int(interface.bInterfaceProtocol),
            "endpoints": sorted(int(endpoint.bEndpointAddress) for endpoint in interface),
        }
        # Profile interface-1 is the ordinary 0E0A MSC interface;
        # interface-2 is the 0336 Senser service interface (vendor-specific,
        # four bulk endpoints). Both are confirmed A7 R V identities. The
        # service interface is opened during the second authentication and must
        # not be rejected only because it is not the MSC layout.
        pid = int(getattr(device, "idProduct", -1))
        if pid == NORMAL_PID:
            expected = {
                "number": 0, "alternate": 0, "interface_class": 8,
                "subclass": 6, "protocol": 80, "endpoints": [2, 129],
            }
        elif pid == SERVICE_PID:
            expected = {
                "number": 0, "alternate": 0, "interface_class": 255,
                "subclass": 0, "protocol": 0, "endpoints": [2, 4, 129, 131],
            }
        else:
            expected = None
        if observed != expected:
            raise PermissionError("相机接口指纹不是已确认的 A7R V MSC/Senser 接口，停止驱动准备。")
        self.interfaces_seen += 1

    def guard_packet(self, data) -> None:
        raise PermissionError("驱动准备阶段不接受服务命令或文件写入。")

    def __call__(self, driver, output, log, report) -> None:
        report["prepare_only"] = True
        report["communication_verified"] = False


def wait_for_service(*, seconds, find_service, pnp_nodes, ensure_service_driver,
                     clock=time.monotonic, sleep=time.sleep, poll=0.25,
                     on_seen=None):
    """Wait for 0336, invoking driver setup as soon as Windows PnP sees it.

    The setup call happens once.  Its duration is not charged to the service
    wait: the deadline is reset after setup, and the device is re-opened by the
    caller (never a handle obtained before the driver swap).

    Returns ``(device_or_None, driver_setup_ran, seen_pids)``.
    """
    deadline = clock() + seconds
    seen: set[int] = set()
    prepared = False
    while clock() < deadline:
        try:
            nodes = list(pnp_nodes() or [])
        except Exception:
            nodes = []
        pids: set[int] = set()
        for node in nodes:
            try:
                value = node.get("pid")
                pid = int(value, 16) if isinstance(value, str) else int(value)
            except (TypeError, ValueError, AttributeError):
                continue
            if pid in (NORMAL_PID, SERVICE_PID):
                pids.add(pid)
        seen |= pids
        if not prepared and SERVICE_PID in pids:
            if on_seen is not None:
                on_seen()
            ensure_service_driver(SERVICE_PID)
            prepared = True
            deadline = clock() + seconds
        device = find_service()
        if device is not None:
            return device, prepared, sorted(seen)
        sleep(poll)
    return None, prepared, sorted(seen)


def _report(value: dict) -> dict:
    result = dict(value)
    result["completed_at"] = datetime.now(timezone.utc).isoformat()
    return result


def run_prepare(output, *, pnp_nodes, ensure_service_driver, emit=lambda message: None,
                wait_seconds=120, attempts=3, cooldown=30, return_seconds=30,
                clock=time.monotonic, sleep=time.sleep):
    """Run one no-write service connection test with bounded retry/cooldown.

    Retry only when 0336 never appeared and the camera returned to ordinary
    USB.  Once 0336 appears, an open/auth failure stops immediately.  No file,
    partition, firmware or card command is sent.
    """
    import usb.core
    import usb.util
    import usb.backend.libusb1
    from system_dump import winhost
    from system_dump.core import MODEL, NORMAL_PID as UPSTREAM_NORMAL_PID, VID as UPSTREAM_VID
    from system_dump.usb_adapter import LIBUSB, claim_interface, same_port, validate_target
    from system_dump.session import unmount_camera
    from system_dump.environment import PMCA
    from pmca.usb.sony import SonySenserAuthDevice

    if (NORMAL_PID, SERVICE_PID, VID) != (UPSTREAM_NORMAL_PID, 0x0336, UPSTREAM_VID):
        raise RuntimeError("A7 R V 驱动准备的 USB 身份常量与引擎不一致。")
    output = Path(output)
    output.mkdir(parents=True, exist_ok=True)
    events_path = output / "prepare-events.jsonl"

    report = {
        "prepare_only": True, "host_platform": "windows", "model": MODEL,
        "first_authentication_passed": False, "second_authentication_passed": False,
        "communication_verified": False, "service_start_requested": False,
        "service_identity_seen": False, "service_driver_prepared": False,
        "normal_return_observed": False, "prepare_passed": False,
        "camera_protocol_requests": 0, "camera_file_write_commands_sent": False,
        "debug_commands_sent": False, "preload_written": False, "card_formatted": False,
        "service_stop_attempts": 0, "service_stop_result": "not_attempted",
        "attempts": [], "seen_pids": [], "evidence_dir": str(output),
    }

    def log(event, **fields):
        record = {"time": datetime.now(timezone.utc).isoformat(), "event": event, **fields}
        with events_path.open("a", encoding="utf-8") as stream:
            stream.write(json.dumps(record, ensure_ascii=False) + "\n")
            stream.flush()

    def tell(message):
        emit(message)
        log("progress", message=message)

    backend = usb.backend.libusb1.get_backend(find_library=lambda _: str(LIBUSB))
    if backend is None:
        raise RuntimeError("libusb 后端不可用，无法测试驱动。")
    operation = PrepareOperation()
    current = None
    claimed = False
    started = False
    port = None
    deadline = clock() + 120

    # Keep the helper name distinct from Driver.read's timeout parameter.
    def io_timeout():
        remaining = deadline - clock()
        if remaining <= 0:
            raise TimeoutError("驱动准备测试超过批准的时间上限。")
        return max(1, min(8000, int(remaining * 1000)))

    def find(pid=None):
        devices = list(usb.core.find(find_all=True, idVendor=VID, backend=backend))
        matches = [device for device in devices
                   if (pid is None or device.idProduct == pid)
                   and (port is None or (device.bus, tuple(device.port_numbers or ())) == port)]
        if len(matches) > 1:
            raise ValueError("多个 Sony 设备匹配，拒绝选择。")
        return matches[0] if matches else None

    def release():
        nonlocal current, claimed
        if current is None:
            claimed = False
            return
        if claimed:
            try:
                usb.util.release_interface(current, 0)
            except Exception as error:
                log("release_interface_error", message=str(error))
        try:
            usb.util.dispose_resources(current)
        except Exception as error:
            log("dispose_error", message=str(error))
        current = None
        claimed = False

    class Driver:
        """During prepare this accepts authentication packets and service controls only."""

        def __init__(self, device):
            self.device = device
            self.phase = "auth"
            interface = device.get_active_configuration()[(0, 0)]
            operation.interface_checked(device, interface)
            incoming = [ep for ep in interface
                        if ep.bmAttributes & 3 == 2 and ep.bEndpointAddress & 0x80]
            outgoing = [ep for ep in interface
                        if ep.bmAttributes & 3 == 2 and not ep.bEndpointAddress & 0x80]
            if not incoming or not outgoing:
                raise ValueError("接口缺少 bulk 端点")
            self.ep_in, self.ep_out = incoming[0].bEndpointAddress, outgoing[0].bEndpointAddress

        def reset(self):
            pass

        def getId(self):
            return self.device.idVendor, self.device.idProduct

        def write(self, data, ep=0):
            if ep:
                raise PermissionError("拒绝额外端点")
            if self.phase == "auth":
                if len(data) != 516:
                    raise PermissionError("认证报文长度异常")
                command, salt = struct.unpack_from(">HH", data)
                if salt or (~command & 0xFFFF) not in (1, 3, 5):
                    raise PermissionError("拒绝其他认证命令")
            if self.phase != "auth":
                operation.guard_packet(data)
            report["camera_protocol_requests"] += 1
            count = self.device.write(self.ep_out, data, timeout=io_timeout())
            if count != len(data):
                raise IOError("USB 短写；不重试请求")
            return count

        def read(self, length, ep=0, timeout=None):
            if ep or not 1 <= length <= 4100:
                raise PermissionError("读取超出本轮端点/长度限制")
            return bytes(self.device.read(self.ep_in, length, timeout=io_timeout()))

        def vendorRequestOut(self, request, value, index, data=b""):
            if (request, value, index) not in (START, STOP) or data:
                raise PermissionError("拒绝其他控制请求")
            operation = "start" if value == START[1] else "stop"
            try:
                report["camera_protocol_requests"] += 1
                self.device.ctrl_transfer(0x43, request, value, index, data, timeout=io_timeout())
                log("service_control_returned", operation=operation)
            except usb.core.USBError as exc:
                # Upstream system_dump.session treats LIBUSB_ERROR_PIPE (-9) on
                # the vendor START/STOP control request as a tolerated event,
                # not a failed authentication. Keep the same semantics here:
                # the following auth exchange and ordinary-USB return are the
                # actual proof. Any other USB error still stops immediately.
                log("service_control_usb_error", operation=operation,
                    message=str(exc), backend_error_code=getattr(exc, "backend_error_code", None))
                if getattr(exc, "backend_error_code", None) != -9:
                    raise

    class Auth(SonySenserAuthDevice):
        def _sendAuthPacket(self, command, data=b""):
            result, reply = super()._sendAuthPacket(command, data)
            log("authentication_reply", pid=f"{self.driver.getId()[1]:04x}",
                command=command, result=result)
            return result, reply

    def open_auth(device):
        nonlocal current, claimed, started
        current = device
        same_port(device, port)
        driver = Driver(device)
        claim_interface(device, usb.util, log, allow_settle=not started)
        claimed = True
        auth = Auth(driver)
        started = True
        return auth

    def wait_for_ordinary():
        until = clock() + return_seconds
        while clock() < until:
            if find(NORMAL_PID) is not None:
                try:
                    nodes = list(pnp_nodes() or [])
                except Exception:
                    nodes = []
                if not any(isinstance(node, dict) and int(node.get("pid", -1)) == SERVICE_PID
                           for node in nodes):
                    return True
            sleep(0.25)
        return False

    def service_handler(pid=None):
        tell("服务身份 054C:0336 已出现，正在自动准备 WinUSB 驱动…")
        result = ensure_service_driver(pid if pid is not None else SERVICE_PID)
        report["service_driver_prepared"] = True
        report["service_driver_result"] = result
        log("service_driver_prepared", result=result)

    report["started_at"] = datetime.now(timezone.utc).isoformat()
    try:
        for attempt in range(1, attempts + 1):
            report["attempts"].append(attempt)
            tell(f"驱动准备测试（第 {attempt}/{attempts} 次）：正在检查普通身份…")
            deadline = clock() + 120
            current = find(NORMAL_PID)
            if current is None:
                raise RuntimeError("未检测到普通身份 054C:0E0A；请在相机上选择「海量存储器」并重新连接。")
            model = usb.util.get_string(current, current.iProduct)
            validate_target(current.idVendor, current.idProduct, model)
            if port is None:
                port = (current.bus, tuple(current.port_numbers or ()))
            else:
                same_port(current, port)
            same_port(current, port)
            log("target_confirmed", product=model, pid="0e0a", physical_port=port)
            unmount_camera(current, log)
            report["phase"] = "service_start"
            auth = open_auth(current)
            report["service_start_requested"] = True
            auth.start()
            report["phase"] = "authentication"
            auth.authenticate()
            report["first_authentication_passed"] = True
            log("normal_authentication_passed")
            release()
            tell("首次认证通过，等待相机切到服务模式 054C:0336…")
            service, prepared, seen = wait_for_service(
                seconds=wait_seconds, find_service=lambda: find(SERVICE_PID),
                pnp_nodes=pnp_nodes, ensure_service_driver=service_handler,
                clock=clock, sleep=sleep)
            for pid in seen:
                if pid not in report["seen_pids"]:
                    report["seen_pids"].append(pid)
            if service is None:
                if prepared or SERVICE_PID in seen:
                    report["service_identity_seen"] = True
                    raise RuntimeError(
                        "服务身份 054C:0336 已出现，但接口无法打开；请保留驱动与日志，不重新认证。")
                tell("认证后未看到 054C:0336，正在等待相机回到普通 USB…")
                if not wait_for_ordinary():
                    raise RuntimeError(
                        "认证后未看到服务身份 054C:0336，相机也未回到普通 USB；"
                        "请断电重开后再以海量存储器模式连接，不自动重试。")
                if attempt >= attempts:
                    raise RuntimeError(
                        f"认证后未看到服务身份 054C:0336（已尝试 {attempts} 次）；未进入服务，未写入。")
                tell(f"相机已回到普通 USB；冷却 {cooldown} 秒后重试。")
                sleep(cooldown)
                continue
            report["service_identity_seen"] = True
            log("service_identity_seen", pid="0336", physical_port=port)
            tell("服务身份已出现，正在验证服务接口（不读取文件、不写入）…")
            deadline = clock() + 120
            report["phase"] = "service_start"
            auth = open_auth(service)
            auth.start()
            report["phase"] = "authentication"
            auth.authenticate()
            report["second_authentication_passed"] = True
            log("service_authentication_passed")
            tell("服务连接测试通过，正在退出服务模式并等待普通 USB 返回…")
            try:
                current.ctrl_transfer(0x43, *STOP, b"", timeout=5000)
                report["service_stop_attempts"] += 1
                report["service_stop_result"] = "returned"
                log("stop_senser_control_returned")
            except Exception as error:
                report["service_stop_attempts"] += 1
                report["service_stop_result"] = "error"
                report["service_stop_error"] = f"{type(error).__name__}: {error}"
                log("stop_senser_exception", message=str(error))
            release()
            if not wait_for_ordinary():
                raise RuntimeError(
                    "服务连接已测试通过，但相机未恢复普通 USB；请按恢复提示断电重开，"
                    "不重复认证、不写入。")
            report["normal_return_observed"] = True
            report["prepare_passed"] = True
            report["phase"] = "prepare_complete"
            tell("两阶段驱动准备完成；本次未读取备份、未写入机身。")
            return _report(report)
        raise RuntimeError(f"认证后未看到服务身份 054C:0336（已尝试 {attempts} 次）。")
    except Exception as error:
        report["failure"] = f"{type(error).__name__}: {error}"
        report["failure_phase"] = report.get("phase", "prepare")
        report["failure_traceback"] = traceback.format_exc()
        log("error", message=report["failure"], phase=report["failure_phase"])
        raise RuntimeError(
            f"驱动准备测试未通过（阶段：{report['failure_phase']}）：{type(error).__name__}: {error}。"
            "请保留任务和日志，勿重复安装。") from error
    finally:
        release()
        try:
            (output / "prepare-result.json").write_text(
                json.dumps(_report(report), ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        except OSError:
            pass


__all__ = ["PrepareOperation", "wait_for_service", "run_prepare"]
