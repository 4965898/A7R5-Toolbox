"""Two-stage, camera-only Windows WinUSB preparation for A7R V.

Only Sony VID 054C PID 0E0A (ordinary) and PID 0336 (service) are accepted.
The bundled wdi-simple.exe is the only driver installer used here.  It is run
only after an explicit, elevated Toolbox preparation action; this module never
runs on import and never accesses a camera session itself.
"""
from __future__ import annotations

import ctypes
import hashlib
import re
import subprocess
import time
from pathlib import Path

VID = 0x054C
ORDINARY_PID = 0x0E0A
SERVICE_PID = 0x0336
ALLOWED_PIDS = frozenset({ORDINARY_PID, SERVICE_PID})
PID_NAMES = {ORDINARY_PID: "Sony A7R V", SERVICE_PID: "Sony A7R V Service"}
WDI_SHA256 = "27b6d9847d874674b7c412af124acf64b0b1efa397e3bbea8eab9950a6a08ee0"
WDI_BYTES = 3976704
_HERE = Path(__file__).resolve().parent
WDI_PATH = _HERE / "DriverSetup" / "wdi-simple.exe"
CREATE_NO_WINDOW = 0x08000000
_HARDWARE_ID = re.compile(
    r"\AUSB\\VID_054C&PID_(0E0A|0336)(?:&REV_[0-9A-F]{4})?\Z", re.I)


class DriverSetupError(RuntimeError):
    """A stopped preparation with a user-facing, write-free explanation."""


class DriverNotPresent(DriverSetupError):
    """The target USB identity is not currently visible in Windows PnP."""


class ExistingDriverUnsupported(DriverSetupError):
    """An existing non-WinUSB libusb binding is present; do not replace it."""


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with Path(path).open("rb") as stream:
        while chunk := stream.read(1024 * 1024):
            digest.update(chunk)
    return digest.hexdigest()


def ensure_wdi() -> Path:
    """Return the pinned bundled installer, refusing a missing/changed copy."""
    path = WDI_PATH
    if not path.is_file() or path.is_symlink():
        raise DriverSetupError("随包驱动安装器缺失或被重定向，未安装任何驱动。")
    if path.stat().st_size != WDI_BYTES or sha256_file(path) != WDI_SHA256:
        raise DriverSetupError("随包驱动安装器 SHA-256 不符，拒绝运行。")
    return path


def is_admin() -> bool:
    try:
        return bool(ctypes.windll.shell32.IsUserAnAdmin())
    except Exception:
        return False


def normalize_pid(value) -> int:
    """Accept only the two exact A7 R V identities, as int or hex text."""
    try:
        if isinstance(value, str):
            pid = int(value, 0)
        elif type(value) is int:
            pid = value
        else:
            raise ValueError
    except (TypeError, ValueError):
        raise ValueError("驱动目标必须是 054C:0E0A 或 054C:0336。") from None
    if pid not in ALLOWED_PIDS:
        raise ValueError("驱动目标必须是 054C:0E0A 或 054C:0336。")
    return pid


def pid_of(node) -> int:
    try:
        value = node.get("pid")
        if isinstance(value, str):
            return int(value, 16)
        return int(value)
    except (TypeError, ValueError, AttributeError):
        return -1


def _node_description(node) -> dict:
    # Do not put instance paths, serials, user names or raw descriptors in summaries.
    return {
        "pid": f"{pid_of(node):04x}" if pid_of(node) >= 0 else "unknown",
        "service": str(node.get("service") or ""),
        "description": str(node.get("desc") or ""),
    }


def _matching(nodes, pid: int) -> list:
    return [node for node in nodes if pid_of(node) == pid]


def _validate_one_target(nodes, pid) -> None:
    """Refuse duplicate target IDs, composite interfaces and non-target hardware."""
    pid = normalize_pid(pid)
    rows = _matching(nodes, pid)
    if len(rows) > 1:
        raise DriverSetupError(
            f"检测到多个 054C:{pid:04X} 节点，无法确认唯一目标，未安装任何驱动。")
    for node in rows:
        instance = str(node.get("instance") or "")
        hardware_id = str(node.get("hardware_id") or "")
        if "&MI_" in instance.upper():
            raise DriverSetupError(
                f"054C:{pid:04X} 是复合接口（含 MI 后缀），本步骤不对它自动安装驱动。")
        if hardware_id and not _HARDWARE_ID.match(hardware_id):
            raise DriverSetupError(
                f"054C:{pid:04X} 的硬件 ID 不是本步骤支持的 A7 R V 独立节点。")


def validate_target_nodes(nodes) -> None:
    """Pre-check before ordinary entry: unique A7 R V in MSC, no service/foreign ID."""
    nodes = list(nodes)
    other = sorted({pid_of(node) for node in nodes if pid_of(node) not in ALLOWED_PIDS})
    if other:
        raise DriverSetupError(
            "检测到其他 Sony USB 身份（" + ", ".join(f"054C:{p:04X}" for p in other)
            + "）；本步骤只处理 A7 R V 的 0E0A/0336，未安装任何驱动。")
    for pid in ALLOWED_PIDS:
        _validate_one_target(nodes, pid)
    if _matching(nodes, SERVICE_PID):
        raise DriverSetupError(
            "相机当前处于服务身份 054C:0336；请先按恢复提示退出服务模式，再重新准备驱动。")
    if not _matching(nodes, ORDINARY_PID):
        raise DriverNotPresent(
            "未检测到普通身份 054C:0E0A。请在相机上选择「海量存储器」并保持连接。")


def driver_state(nodes, pid) -> dict:
    """Summarise current bindings from read-only Windows PnP rows."""
    pid = normalize_pid(pid)
    rows = _matching(nodes, pid)
    services = sorted({str(row.get("service") or "").strip() for row in rows},
                      key=lambda value: value.lower())
    lower = {service.lower() for service in services}
    usable = lower & {"winusb", "libusbk", "libusb0"}
    return {
        "pid": f"{pid:04x}",
        "present": bool(rows),
        "count": len(rows),
        "services": services,
        "winusb": "winusb" in lower,
        "other_libusb": sorted(service for service in services
                                if service.lower() in ("libusbk", "libusb0")),
        "usable": bool(usable),
        "usbstor": "usbstor" in lower,
        "nodes": [_node_description(row) for row in rows],
    }


def wdi_arguments(pid, destination: Path) -> list[str]:
    """Build the only command forms this Toolbox is allowed to execute."""
    pid = normalize_pid(pid)
    exe = ensure_wdi()
    return [
        str(exe), "--vid", "0x054C", "--pid", f"0x{pid:04X}", "--type", "0",
        "--name", PID_NAMES[pid], "--dest", str(destination), "--log", "0",
    ]


def _record_text(path: Path, text: str) -> None:
    try:
        path.write_text(text, encoding="utf-8", errors="replace")
    except OSError:
        pass


def _read_nodes(pnp_nodes) -> list:
    try:
        return list(pnp_nodes() or [])
    except Exception as error:
        raise DriverSetupError(f"无法读取 Windows 设备状态：{type(error).__name__}: {error}") from error


def wait_for_winusb(pid, job: Path, *, pnp_nodes, seconds=30, sleep=time.sleep,
                    clock=time.monotonic, emit=None) -> dict:
    """After wdi-simple returns, verify Windows actually bound WinUSB."""
    pid = normalize_pid(pid)
    until = clock() + seconds
    last = None
    while True:
        last = driver_state(_read_nodes(pnp_nodes), pid)
        if last["count"] == 1 and last["winusb"]:
            return last
        if clock() >= until:
            break
        sleep(0.25)
    if emit:
        emit(f"等待 054C:{pid:04X} 的 WinUSB 绑定超时。")
    return last or {"pid": f"{pid:04x}", "present": False, "count": 0,
                    "services": [], "winusb": False, "nodes": []}


def ensure_winusb(pid, job: Path, *, pnp_nodes, runner=subprocess.run,
                  emit=lambda message: None, timeout=180, wait_seconds=30,
                  sleep=time.sleep, clock=time.monotonic) -> dict:
    """Reuse WinUSB if already bound, otherwise install it for one exact PID.

    The caller must already hold the elevated preparation context.  No other
    PID, no shared/composite node and no existing libusbK/libusb0 binding is
    touched.  A failed installer is never retried here.
    """
    pid = normalize_pid(pid)
    job = Path(job)
    before_nodes = _read_nodes(pnp_nodes)
    # Ordinary pre-check rejects foreign/service identities.  The service hook
    # runs while 0336 is present, so validate only this target here.
    _validate_one_target(before_nodes, pid)
    before = driver_state(before_nodes, pid)
    if before["count"] != 1:
        raise DriverNotPresent(
            f"未检测到唯一的 054C:{pid:04X} 节点；未安装驱动。")
    if before["usable"]:
        emit(f"054C:{pid:04X} 已安装可用驱动（{', '.join(before['services'])}），沿用现有绑定，不重复安装。")
        return {"pid": f"{pid:04x}", "status": "reused", "driver_changed": False,
                "before": before, "after": before}
    exe = ensure_wdi()
    destination = job / f"driver-{pid:04x}"
    destination.mkdir(parents=True, exist_ok=True)
    arguments = wdi_arguments(pid, destination)
    emit(f"正在为 054C:{pid:04X} 自动安装 WinUSB 驱动…")
    try:
        done = runner(arguments, capture_output=True, text=True, encoding="utf-8",
                      errors="replace", timeout=timeout, cwd=str(job),
                      creationflags=CREATE_NO_WINDOW)
    except subprocess.TimeoutExpired as error:
        _record_text(job / f"driver-{pid:04x}.stdout.log", str(error.stdout or ""))
        _record_text(job / f"driver-{pid:04x}.stderr.log", str(error.stderr or ""))
        raise DriverSetupError(
            f"054C:{pid:04X} 的驱动安装超过 {timeout} 秒，已停止；请保留日志核对当前绑定，"
            "不自动重复安装。") from error
    except OSError as error:
        raise DriverSetupError(
            f"无法启动随包驱动安装器：{type(error).__name__}: {error}") from error
    stdout = done.stdout if isinstance(done.stdout, str) else (done.stdout or b"").decode("utf-8", "replace")
    stderr = done.stderr if isinstance(done.stderr, str) else (done.stderr or b"").decode("utf-8", "replace")
    _record_text(job / f"driver-{pid:04x}.stdout.log", stdout)
    _record_text(job / f"driver-{pid:04x}.stderr.log", stderr)
    if done.returncode != 0:
        raise DriverSetupError(
            f"054C:{pid:04X} 的 WinUSB 安装器退出码 {done.returncode}；未继续，"
            "请保留日志并核对当前驱动绑定。")
    after = wait_for_winusb(pid, job, pnp_nodes=pnp_nodes, seconds=wait_seconds,
                            sleep=sleep, clock=clock, emit=emit)
    if after["count"] != 1 or not after["winusb"]:
        raise DriverSetupError(
            f"054C:{pid:04X} 的安装器已返回，但 Windows 未确认 WinUSB 绑定；未继续。"
            f"当前服务：{', '.join(after.get('services', [])) or '无'}。")
    emit(f"054C:{pid:04X} 的 WinUSB 驱动已安装。")
    return {"pid": f"{pid:04x}", "status": "installed", "driver_changed": True,
            "before": before, "after": after}


__all__ = [
    "ALLOWED_PIDS", "ORDINARY_PID", "SERVICE_PID", "WDI_PATH", "WDI_SHA256",
    "DriverSetupError", "DriverNotPresent", "ExistingDriverUnsupported",
    "ensure_wdi", "is_admin", "normalize_pid", "validate_target_nodes",
    "driver_state", "wdi_arguments", "wait_for_winusb", "ensure_winusb",
]
