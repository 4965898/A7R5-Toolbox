"""Elevated two-stage WinUSB preparation for the A7 R V first-install flow.

This is a deliberate driver-only step: it never reads the backup partition or
writes the camera.  It can still fail on real hardware; the summary always
records exactly which stage ran and what was verified.
"""
from __future__ import annotations

from pathlib import Path

from driver_setup import (
    ORDINARY_PID, SERVICE_PID, DriverSetupError, ensure_winusb as default_ensure,
    validate_target_nodes,
)
from prepare_session import run_prepare as default_run_prepare


def prepare_job(job, *, pnp_nodes, emit=lambda message: None, trace=None,
                ensure_winusb_fn=default_ensure, run_prepare_fn=default_run_prepare) -> dict:
    """Install/reuse 0E0A WinUSB, then test 0336 with automatic driver setup."""
    job = Path(job)
    if trace is None:
        trace = {}
    trace.update(stage="driver-prepare", device_IO=False)
    out = job / "prepare"
    out.mkdir(parents=True, exist_ok=True)

    nodes = list(pnp_nodes())
    validate_target_nodes(nodes)
    emit("正在检查 054C:0E0A 的 WinUSB 驱动…")
    ordinary = ensure_winusb_fn(ORDINARY_PID, job, pnp_nodes=pnp_nodes, emit=emit)
    trace["device_IO"] = True

    def service_install(pid):
        result = ensure_winusb_fn(pid, job, pnp_nodes=pnp_nodes, emit=emit)
        return result

    emit("正在进入只读服务连接测试；相机屏幕可能显示「请检查所连接的设备」，请以本页日志为准。")
    report = run_prepare_fn(out, pnp_nodes=pnp_nodes, ensure_service_driver=service_install,
                            emit=emit)
    if not report.get("prepare_passed") or not report.get("normal_return_observed"):
        raise DriverSetupError("驱动准备没有完整通过服务连接测试，未继续备份。")
    trace.update(stage="driver-ready", device_IO=True)
    emit("两阶段驱动准备完成；本次未读取备份、未写入机身。")
    service_driver = report.get("service_driver_result", {"status": "prepared"})
    if ordinary.get("status") == "reused" and service_driver.get("status") == "reused":
        reused = "检测到已有可用驱动并沿用，未重复安装；"
    elif ordinary.get("status") == "reused":
        reused = "普通身份已有可用驱动并沿用；"
    else:
        reused = ""
    return {
        "state": "driver-ready", "task_complete": True, "device_IO": True,
        "camera_firmware_written": False, "can_replug": True,
        "message": "两阶段 WinUSB 驱动准备并测试连接完成。" + reused +
                   "未读取备份、未写入机身；请继续执行备份并首次准备。",
        "drivers": {"ordinary": ordinary, "service": service_driver},
        "prepare_report": report,
    }


__all__ = ["prepare_job"]
