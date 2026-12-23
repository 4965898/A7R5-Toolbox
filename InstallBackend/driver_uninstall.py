"""Restore ordinary Mass Storage mode only.

This deliberately does **not** remove service-mode (054C:0336) drivers.  It
only considers the single OEM INF currently bound to the ordinary
054C:0E0A device, refuses unless every actual INF model/compatibility ID is
that exact device, exports and verifies the package before any deletion, and
re-checks the package and device state immediately before deleting it.

No camera session is opened.  No reboot or retry is automatic.
"""
from __future__ import annotations

import json
import os
import re
import subprocess
import time
from collections import OrderedDict
from pathlib import Path

from driver_setup import (
    ALLOWED_PIDS, CREATE_NO_WINDOW, DriverSetupError, ORDINARY_PID, SERVICE_PID,
    is_admin, pid_of,
)

_TARGET_MODEL = re.compile(
    r"\AUSB\\VID_054C&PID_0E0A(?:&REV_[0-9A-F]{4})?\Z", re.I)
_ORDINARY_DEVICE = re.compile(r"\AUSB\\VID_054C&PID_0E0A\\", re.I)
_SERVICE_DEVICE = re.compile(r"\AUSB\\VID_054C&PID_0336\\", re.I)
_OEM_INF = re.compile(r"\Aoem\d+\.inf\Z", re.I)


def _decode_windows(raw) -> str:
    if raw is None:
        return ""
    if isinstance(raw, str):
        return raw
    if not raw:
        return ""
    if raw.startswith((b"\xff\xfe", b"\xfe\xff")):
        return raw.decode("utf-16", errors="replace")
    if b"\0" in raw[:64]:
        return raw.decode("utf-16-le", errors="replace")
    for encoding in ("utf-8-sig", "mbcs", "oem"):
        try:
            return raw.decode(encoding)
        except (UnicodeError, LookupError):
            continue
    return raw.decode("utf-8", errors="replace")


def _write_private(path: Path, value) -> None:
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n",
                    encoding="utf-8")


def _plain(path: Path) -> None:
    if path.is_symlink():
        raise DriverSetupError("任务路径包含符号链接，拒绝继续。")
    try:
        if path.exists() and (path.stat().st_file_attributes & 0x400):
            raise DriverSetupError("任务路径包含重解析点，拒绝继续。")
    except AttributeError:
        pass


def inventory(*, runner=subprocess.run, timeout=60) -> list[dict]:
    """Read signed PnP bindings (used only to plan the ordinary-mode restore)."""
    script = (
        "$ErrorActionPreference='Stop'; "
        "[Console]::OutputEncoding=[Text.UTF8Encoding]::new(); "
        "Get-CimInstance Win32_PnPSignedDriver | ForEach-Object {"
        "[pscustomobject]@{id=$_.DeviceID;name=$_.DeviceName;"
        "inf=$_.InfName;service=$_.Service;provider=$_.DriverProviderName} } | ConvertTo-Json -Compress"
    )
    done = runner(
        ["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", script],
        capture_output=True, timeout=timeout, creationflags=CREATE_NO_WINDOW)
    stdout = _decode_windows(done.stdout)
    if done.returncode:
        raise DriverSetupError(
            "读取 Windows 驱动绑定失败，未卸载任何驱动。"
            + (" " + _decode_windows(done.stderr).strip() if done.stderr else ""))
    try:
        rows = json.loads(stdout) if stdout.strip() else []
    except ValueError as error:
        raise DriverSetupError("Windows 驱动绑定输出无法解析，未卸载任何驱动。") from error
    if isinstance(rows, dict):
        rows = [rows]
    return [row for row in rows if isinstance(row, dict)]


def _split_csv(value: str) -> list[str]:
    """Split an INF line on commas outside double quotes."""
    parts, current, quoted = [], [], False
    for char in value:
        if char == '"':
            quoted = not quoted
            current.append(char)
        elif char == "," and not quoted:
            parts.append("".join(current).strip())
            current = []
        else:
            current.append(char)
    parts.append("".join(current).strip())
    return parts


def _strip_comment(line: str) -> str:
    quote = False
    for index, char in enumerate(line):
        if char == '"':
            quote = not quote
        elif char == ";" and not quote:
            return line[:index]
    return line


def _read_inf(path: Path) -> str:
    _plain(path)
    raw = path.read_bytes()
    if not raw:
        raise DriverSetupError("驱动 INF 为空，拒绝卸载。")
    return raw.decode("utf-16" if raw.startswith((b"\xff\xfe", b"\xfe\xff")) else "utf-8",
                      errors="replace")


def _sections(text: str) -> "OrderedDict[str, list[str]]":
    sections: "OrderedDict[str, list[str]]" = OrderedDict()
    current = None
    for raw in text.lstrip("\ufeff").splitlines():
        line = _strip_comment(raw).strip()
        if not line:
            continue
        if line.startswith("[") and line.endswith("]"):
            current = line[1:-1].strip().casefold()
            sections.setdefault(current, [])
            continue
        if current is not None:
            sections[current].append(line)
    return sections


def _expand(value: str, strings: dict[str, str], seen=frozenset()) -> str:
    def replace(match):
        key = match.group(1).casefold()
        if key not in strings or key in seen:
            return match.group(0)
        return _expand(strings[key], strings, seen | {key})

    return re.sub(r"%([^%]+)%", replace, value)


def strict_target_models(text: str) -> list[str]:
    """Return model IDs only when every actual model/compat ID is exactly 0E0A.

    A target ID in comments, [Strings], or an unrelated property is ignored.
    Any other model/compatibility ID, unresolved token, or missing model section
    makes this package unsafe to remove for an ordinary-only restore.
    """
    sections = _sections(text)
    strings: dict[str, str] = {}
    for line in sections.get("strings", []):
        if "=" in line:
            key, value = line.split("=", 1)
            strings[key.strip().casefold()] = value.strip().strip('"').replace('""', '"')
    if "manufacturer" not in sections:
        raise DriverSetupError("INF 找不到 [Manufacturer]，无法确认型号归属，拒绝卸载。")
    model_names: set[str] = set()
    required: set[str] = set()
    for line in sections["manufacturer"]:
        if "=" not in line:
            # INF Manufacturer also allows an implicit, unlocalized
            # manufacturer-name entry. It names a Models section of the same
            # name; ignoring it would skip mixed-model INFs.
            base = _expand(line.strip().strip('"'), strings).strip()
            if base:
                name = base.casefold()
                model_names.add(name); required.add(name)
            continue
        rhs = _split_csv(line.split("=", 1)[1])
        if rhs and rhs[0]:
            base = _expand(rhs[0].strip().strip('"'), strings).strip()
            if not base:
                continue
            targets = [_expand(item.strip().strip('"'), strings).strip()
                       for item in rhs[1:]]
            targets = [item for item in targets if item]
            if targets:
                for target in targets:
                    name = (base + "." + target).casefold()
                    model_names.add(name); required.add(name)
                # The undecorated Models section is optional for old systems;
                # if present, validate it too.
                model_names.add(base.casefold())
            else:
                name = base.casefold(); model_names.add(name); required.add(name)
    if not model_names:
        raise DriverSetupError("INF 没有可解析的型号节，拒绝卸载。")
    missing = sorted(name for name in required if name not in sections)
    if missing:
        raise DriverSetupError("INF 声明的型号节缺失，无法确认型号归属，拒绝卸载。")
    ids: list[str] = []
    for name in sorted(model_names):
        if name not in sections:
            continue
        for line in sections[name]:
            if "=" not in line:
                continue
            rhs = _split_csv(line.split("=", 1)[1])
            if len(rhs) < 2:
                # A model line without any hardware/compatibility ID cannot prove
                # which device the package serves.
                raise DriverSetupError("INF 型号行缺少硬件/兼容 ID，拒绝卸载。")
            for token in rhs[1:]:
                resolved = _expand(token.strip().strip('"'), strings).strip()
                if not resolved:
                    continue
                if not _TARGET_MODEL.fullmatch(resolved):
                    raise DriverSetupError(
                        "INF 型号/兼容 ID 不只指向普通 054C:0E0A（发现其他设备或通用 ID），"
                        "不能只移除普通驱动，已拒绝卸载。")
                ids.append(resolved.upper())
    if not ids:
        raise DriverSetupError("INF 没有实际指向 054C:0E0A 的型号声明，拒绝卸载。")
    return sorted(set(ids))


def declared_catalog(text: str) -> str | None:
    """Return CatalogFile declared in [Version], or None when undeclared."""
    sections = _sections(text)
    strings: dict[str, str] = {}
    for line in sections.get("strings", []):
        if "=" in line:
            key, value = line.split("=", 1)
            strings[key.strip().casefold()] = value.strip().strip('"').replace('""', '"')
    values: set[str] = set()
    for line in sections.get("version", []):
        if "=" not in line:
            continue
        key, value = line.split("=", 1)
        if key.strip().casefold().startswith("catalogfile"):
            resolved = _expand(value.strip().strip('"'), strings).strip()
            if resolved:
                values.add(resolved)
    if not values:
        return None
    if len(values) != 1:
        raise DriverSetupError("INF 声明了多个不同的 CatalogFile，无法确认导出的目录文件，拒绝卸载。")
    return next(iter(values))


def _binding_signature(rows, pattern) -> list[tuple[str, str]]:
    return sorted((str(row.get("id") or ""), str(row.get("inf") or "").lower())
                  for row in rows if pattern.search(str(row.get("id") or "")))


def restore_plan(rows, inf_folder) -> dict:
    """Plan removal only of the OEM INF currently bound to ordinary 0E0A.

    Service-mode packages and inactive camera OEM packages are never candidates.
    A package shared with 0336/another device, or whose actual INF models include
    anything else, is refused.
    """
    rows = list(rows)
    ordinary = [row for row in rows if _ORDINARY_DEVICE.search(str(row.get("id") or ""))]
    if not ordinary:
        return {"state": "none", "reason": "当前没有看到已绑定的普通 054C:0E0A 设备。"}
    if len(ordinary) != 1:
        raise DriverSetupError("检测到多个普通 054C:0E0A 设备；无法确认该 OEM 包只属于当前相机，已拒绝。")
    ordinary_id = str(ordinary[0].get("id") or "")
    names = {str(row.get("inf") or "").lower() for row in ordinary}
    if len(names) != 1:
        raise DriverSetupError("普通 054C:0E0A 绑定了多个不同的驱动包，无法安全只恢复 MSC，已拒绝。")
    name = next(iter(names))
    if not _OEM_INF.fullmatch(name):
        return {"state": "none", "reason": "普通 054C:0E0A 当前不是第三方 OEM 驱动包（" + name + "），无需移除。"}
    users = [row for row in rows if str(row.get("inf") or "").lower() == name]
    if len(users) != 1 or any(
            str(row.get("id") or "").casefold() != ordinary_id.casefold() for row in users):
        raise DriverSetupError("该 OEM 驱动包也被其他设备或 054C:0336 使用，不能只移除普通驱动，已拒绝。")
    path = Path(inf_folder) / name
    if not path.is_file():
        raise DriverSetupError("找不到当前普通设备的 OEM INF，未执行卸载：" + name)
    _plain(path)
    before_hash = __import__("hashlib").sha256(path.read_bytes()).hexdigest()
    text = _read_inf(path)
    ids = strict_target_models(text)
    return {"state": "plan", "inf_name": name, "inf_sha256": before_hash,
            "model_ids": ids, "ordinary_rows": 1, "ordinary_id": ordinary_id}


def _pnputil(arguments, job: Path, *, runner=subprocess.run, emit=None,
             timeout=180) -> tuple[int, str]:
    exe = Path(os.environ.get("WINDIR", "C:/Windows")) / "System32/pnputil.exe"
    command = [str(exe), *map(str, arguments)]
    if emit:
        emit("pnputil " + " ".join(map(str, arguments)))
    try:
        done = runner(command, capture_output=True, timeout=timeout,
                      creationflags=CREATE_NO_WINDOW)
    except subprocess.TimeoutExpired as error:
        raise DriverSetupError("Windows 驱动命令超过 180 秒，已停止；请保留任务与备份，不自动重试。") from error
    except OSError as error:
        raise DriverSetupError("无法运行 Windows pnputil：" + str(error)) from error
    if job is not None:
        label = str(arguments[0]).lstrip("/").replace("/", "-") + "-" + str(time.time_ns())
        for name, raw in (("stdout", done.stdout), ("stderr", done.stderr)):
            (Path(job) / f"{label}-{name}.raw").write_bytes(
                raw if isinstance(raw, bytes) else str(raw or "").encode("utf-8"))
    text = _decode_windows(done.stdout) + (_decode_windows(done.stderr) or "")
    return int(done.returncode), text


def _verify_export(folder: Path, inf_name: str, expected_inf_sha: str) -> None:
    _plain(folder)
    if not folder.is_dir():
        raise DriverSetupError("驱动导出目录不存在，未执行删除。")
    files = [path for path in folder.rglob("*") if path.is_file()]
    if not files:
        raise DriverSetupError("驱动导出目录为空，未执行删除。")
    for path in files:
        _plain(path)
        if path.stat().st_size <= 0:
            raise DriverSetupError("驱动导出包含空文件，未执行删除。")
    # Windows can export under the original INF filename and/or a subfolder,
    # not necessarily <destination>/<published oemNN.inf>. Verify by content.
    infs = [path for path in files if path.suffix.lower() == ".inf"]
    if not infs:
        raise DriverSetupError("驱动导出缺少 INF，未执行删除。")
    matching = [path for path in infs
                if __import__("hashlib").sha256(path.read_bytes()).hexdigest() == expected_inf_sha]
    if len(matching) != 1:
        raise DriverSetupError("驱动导出中找不到唯一一个与原始包一致的 INF，未执行删除。")
    if any(path not in matching for path in infs):
        raise DriverSetupError("驱动导出包含额外的或内容不一致的 INF，未执行删除。")
    if len(files) < 2:
        raise DriverSetupError("驱动导出内容不完整（只有 INF），未执行删除。")
    if not any(path.suffix.lower() == ".cat" for path in files):
        raise DriverSetupError("驱动导出缺少目录/签名文件 .cat，未执行删除。")
    catalog = declared_catalog(_read_inf(matching[0]))
    if catalog is not None:
        if not any(path.name.casefold() == catalog.casefold() for path in files):
            raise DriverSetupError(
                "驱动导出缺少 INF 声明的目录文件 " + catalog + "，未执行删除。")


_INBOX_SERVICES = {"usbstor", "disk"}


def _check_pnp_nodes(nodes, ordinary_id: str | None, stage: str, *,
                     after_delete: bool = False) -> None:
    """Require exactly the expected ordinary device instance (no service/other).

    With after_delete, also require the actual PnP service to be Windows inbox
    storage — an inventory row claiming usbstor.inf while PnP still says
    WinUSB/empty is not enough to call the restore successful.
    """
    tail = "无法确认已恢复普通 MSC。" if after_delete else "已停止，未执行删除。"
    present = [node for node in nodes if pid_of(node) >= 0]
    if {pid_of(node) for node in present} - {ORDINARY_PID}:
        raise DriverSetupError(
            stage + "检测到服务身份 054C:0336 或其他 Sony 身份；" + tail)
    ordinary_nodes = [node for node in present if pid_of(node) == ORDINARY_PID]
    if len(ordinary_nodes) != 1:
        raise DriverSetupError(
            stage + "未看到唯一一个普通 054C:0E0A 设备（可能已断开、切换或存在多个同型号设备）；" + tail)
    node = ordinary_nodes[0]
    instance = str(node.get("instance") or "").strip()
    if not instance or (ordinary_id and instance.casefold() != ordinary_id.casefold()):
        raise DriverSetupError(stage + "普通 054C:0E0A 的设备实例与开始时不一致；" + tail)
    if after_delete:
        service = str(node.get("service") or "").strip().casefold()
        if service not in _INBOX_SERVICES:
            raise DriverSetupError(
                stage + "PnP 实际服务仍是「" + (service or "空") + "」，不是系统存储驱动；" + tail)


def restore_msc_job(job, *, emit=lambda message: None, inventory_fn=inventory,
                    runner=subprocess.run, admin_check=is_admin, inf_folder=None,
                    pnp_nodes=None) -> dict:
    """Safely remove only the ordinary-mode OEM driver; leave 0336 untouched."""
    job = Path(job)
    job.mkdir(parents=True, exist_ok=True)
    _plain(job); _plain(job.parent)
    if not admin_check():
        raise DriverSetupError("恢复 MSC 需要管理员权限；请确认本次 UAC 请求。")
    initial_nodes = None
    if pnp_nodes is not None:
        try:
            initial_nodes = list(pnp_nodes() or [])
        except Exception as error:
            raise DriverSetupError("无法读取相机当前状态，未卸载任何驱动。") from error
        present_pids = {pid_of(node) for node in initial_nodes if pid_of(node) >= 0}
        if present_pids - {ORDINARY_PID}:
            raise DriverSetupError(
                "检测到服务身份 054C:0336 或其他 Sony 身份；请先回到普通 MSC 后再恢复，未卸载任何驱动。")
    if inf_folder is None:
        inf_folder = Path(os.environ.get("WINDIR", "C:/Windows")) / "INF"
    inf_folder = Path(inf_folder)
    emit("正在读取普通 054C:0E0A 当前绑定的驱动…")
    before = inventory_fn(runner=runner) if inventory_fn is inventory else inventory_fn()
    plan = restore_plan(before, inf_folder)
    if plan.get("state") != "plan":
        message = plan.get("reason", "当前没有可安全移除的普通模式 OEM 驱动。")
        emit(message)
        _write_private(job / "msc-restore-report.private.json",
                       {"state": "msc-unchanged", "reason": message,
                        "service_identity_touched": False})
        return {"state": "msc-unchanged", "task_complete": True, "device_IO": False,
                "camera_firmware_written": False, "removed_packages": [],
                "reboot_required": False, "service_unchanged": True,
                "message": message}
    if initial_nodes is not None:
        _check_pnp_nodes(initial_nodes, plan["ordinary_id"], "开始前")
    name = plan["inf_name"]
    # Do not persist the device instance ID; it is only needed in memory for
    # the pre/post-delete identity checks.
    _write_private(job / "msc-restore-before.private.json",
                   {key: value for key, value in plan.items() if key != "ordinary_id"})
    exported = job / "exported-drivers" / name.removesuffix(".inf")
    exported.mkdir(parents=True, exist_ok=True)
    report = {
        "state": "msc-restore-started", "inf": name,
        "exported_to": "exported-drivers/" + name.removesuffix(".inf"),
        "export_code": None, "delete_code": None, "scan_code": None,
        "export_verified": False, "reboot_required": False,
        "restored": False, "restored_evidence": False,
        "service_identity_touched": False,
    }

    def save_report(**updates):
        report.update(updates)
        _write_private(job / "msc-restore-report.private.json", report)

    save_report()
    emit("正在导出普通模式 OEM 驱动包 " + name + "…")
    export_code, export_text = _pnputil(["/export-driver", name, exported], job,
                                         runner=runner, emit=emit)
    reboot_required = export_code == 3010
    if export_code not in (0, 3010):
        message = "导出普通模式驱动包失败（退出码 " + str(export_code) + "），未执行删除。"
        save_report(state="msc-restore-export-failed", export_code=export_code,
                    reboot_required=reboot_required, message=message)
        raise DriverSetupError(message)
    try:
        _verify_export(exported, name, plan["inf_sha256"])
    except DriverSetupError as error:
        save_report(state="msc-restore-export-invalid", export_code=export_code,
                    reboot_required=reboot_required, export_verified=False,
                    message=str(error))
        raise
    save_report(export_code=export_code, reboot_required=reboot_required,
                export_verified=True)

    # Re-read package, binding and Sony state before the destructive command.
    emit("正在删除前复核驱动包与设备状态…")
    if pnp_nodes is not None:
        try:
            nodes = list(pnp_nodes() or [])
        except Exception as error:
            raise DriverSetupError("删除前无法读取相机状态，已停止，未执行删除。") from error
        _check_pnp_nodes(nodes, plan["ordinary_id"], "删除前")
    current_plan = restore_plan(
        inventory_fn(runner=runner) if inventory_fn is inventory else inventory_fn(), inf_folder)
    if current_plan.get("state") != "plan" or \
            current_plan.get("inf_name") != name or \
            current_plan.get("inf_sha256") != plan["inf_sha256"] or \
            current_plan.get("ordinary_id") != plan["ordinary_id"]:
        raise DriverSetupError("驱动包或普通设备实例在导出后发生变化，已停止，未执行删除；备份保留。")

    emit("正在移除普通模式驱动包 " + name + "（保留 054C:0336 驱动）…")
    delete_code, delete_text = _pnputil(
        ["/delete-driver", name, "/uninstall"], job, runner=runner, emit=emit)
    if delete_code == 3010:
        reboot_required = True
    save_report(delete_code=delete_code, reboot_required=reboot_required)
    if delete_code not in (0, 3010):
        message = ("移除普通模式驱动包失败（退出码 " + str(delete_code) + "）；备份保留在 "
                   + str(exported) + "，不自动重试。")
        save_report(state="msc-restore-delete-failed", message=message,
                    delete_executed=True)
        raise DriverSetupError(message)
    report["delete_executed"] = True

    # Always attempt the scan independently; do not let a reboot code short-circuit it.
    scan_code = None
    scan_error = None
    emit("正在让 Windows 重新识别设备…")
    try:
        scan_code, scan_text = _pnputil(["/scan-devices"], job, runner=runner, emit=emit)
        if scan_code == 3010:
            reboot_required = True
    except DriverSetupError as error:
        scan_error = str(error)

    after = None
    after_error = None
    try:
        after = (inventory_fn(runner=runner) if inventory_fn is inventory else inventory_fn())
    except Exception as error:
        after_error = f"{type(error).__name__}: {error}"

    after_nodes = None
    after_nodes_error = None
    if pnp_nodes is not None:
        try:
            after_nodes = list(pnp_nodes() or [])
        except Exception as error:
            after_nodes_error = f"{type(error).__name__}: {error}"

    ordinary_id = plan["ordinary_id"]
    service_before = _binding_signature(before, _SERVICE_DEVICE)
    service_after = _binding_signature(after or [], _SERVICE_DEVICE) if after is not None else None
    service_unchanged = service_after == service_before if service_after is not None else False
    ordinary_after = [
        row for row in (after or [])
        if str(row.get("id") or "").casefold() == ordinary_id.casefold()]
    other_ordinary_after = [
        row for row in (after or [])
        if _ORDINARY_DEVICE.search(str(row.get("id") or "")) and
        str(row.get("id") or "").casefold() != ordinary_id.casefold()]
    ordinary_still_bound = any(
        str(row.get("inf") or "").lower() == name for row in ordinary_after)
    package_still_listed = any(
        str(row.get("inf") or "").lower() == name for row in (after or []))
    confirmed_removed = (after is not None and not ordinary_still_bound and not package_still_listed)
    ordinary_inf = (str(ordinary_after[0].get("inf") or "").lower()
                    if len(ordinary_after) == 1 else "")
    ordinary_service_ok = True
    if len(ordinary_after) == 1 and "service" in ordinary_after[0]:
        ordinary_service_ok = (
            str(ordinary_after[0].get("service") or "").strip().casefold() in _INBOX_SERVICES)
    # Removing the old OEM package is not proof that disk access is back.
    # Require the same device instance to be present again with a Windows
    # inbox storage binding, not absent/empty/another third-party OEM package.
    ordinary_restored = (len(ordinary_after) == 1 and
                         ordinary_inf in ("usbstor.inf", "disk.inf") and
                         ordinary_service_ok and
                         not other_ordinary_after and not package_still_listed)
    pnp_identity_after = True
    pnp_after_error = after_nodes_error
    if after_nodes is not None:
        try:
            _check_pnp_nodes(after_nodes, ordinary_id, "删除后", after_delete=True)
        except DriverSetupError as error:
            pnp_identity_after = False
            pnp_after_error = str(error)
    elif after_nodes_error:
        pnp_identity_after = False
    restored_evidence = (confirmed_removed and service_unchanged and ordinary_restored and
                         pnp_identity_after and not other_ordinary_after)
    # A pending scan/reboot is not a completed restore; keep report and UI aligned.
    restored = (restored_evidence and not scan_error and scan_code in (0, 3010)
                and not reboot_required)

    report.update({
        "state": "msc-restore-checking", "inf": name,
        "exported_to": "exported-drivers/" + name.removesuffix(".inf"),
        "removed_packages": [name] if confirmed_removed else [],
        "export_code": export_code, "delete_code": delete_code, "scan_code": scan_code,
        "delete_executed": True, "export_verified": True, "reboot_required": reboot_required,
        "scan_error": scan_error, "after_error": after_error,
        "confirmed_removed": confirmed_removed, "service_unchanged": service_unchanged,
        "ordinary_restored": ordinary_restored, "ordinary_service_ok": ordinary_service_ok,
        "restored_evidence": restored_evidence, "restored": restored,
        "ordinary_inf": ordinary_inf, "ordinary_rows_after": len(ordinary_after),
        "other_ordinary_rows_after": len(other_ordinary_after),
        "pnp_identity_after": pnp_identity_after, "pnp_after_error": pnp_after_error,
        "service_identity_touched": False,
    })
    save_report()

    if after_error or not service_unchanged or not confirmed_removed or not restored_evidence:
        if after_error:
            reason = "删除后无法读取驱动状态"
        elif not service_unchanged:
            reason = "删除后 054C:0336 的绑定发生变化"
        elif not confirmed_removed:
            reason = "删除命令已返回，但普通模式 OEM 包/绑定仍然存在或未能核实"
        elif not pnp_identity_after:
            reason = pnp_after_error or "删除后无法确认普通设备实例仍存在"
        elif other_ordinary_after:
            reason = "删除后出现另一个普通 054C:0E0A 设备"
        elif len(ordinary_after) == 0:
            reason = "删除后未看到原普通设备实例；设备可能已断开，无法确认 MSC 已恢复"
        elif not ordinary_service_ok:
            reason = ("删除后驱动清单中的服务仍不是系统存储驱动（"
                      + (str(ordinary_after[0].get("service") or "") or "空") + "）")
        elif ordinary_inf not in ("usbstor.inf", "disk.inf"):
            reason = ("删除后原普通设备仍绑定到其他/空驱动（"
                      + (ordinary_inf or "未知") + "），不能确认已恢复系统存储驱动")
        else:
            reason = "无法确认普通 MSC 已恢复"
        message = reason + "；未确认已恢复普通 MSC。已导出的驱动包保留在 " + str(exported) + "，请勿重复操作。"
        save_report(state="msc-restore-uncertain", message=message)
        emit("恢复 MSC 未确认：" + reason)
        return {"state": "msc-restore-uncertain", "task_complete": False,
                "device_IO": False, "camera_firmware_written": False,
                "removed_packages": report["removed_packages"],
                "reboot_required": reboot_required, "service_unchanged": service_unchanged,
                "message": message}
    if scan_error or scan_code not in (0, 3010):
        message = ("普通模式 OEM 驱动包已移除，但重新扫描设备未确认完成；请手动断开并重新连接相机，"
                   "不要自动重复卸载。驱动备份保留在 " + str(exported) + "。")
        save_report(state="msc-restore-pending-scan", message=message)
        emit("恢复 MSC 待重新扫描：" + (scan_error or f"退出码 {scan_code}"))
        return {"state": "msc-restore-pending-scan", "task_complete": True,
                "device_IO": False, "camera_firmware_written": False,
                "removed_packages": [name], "reboot_required": reboot_required,
                "service_unchanged": service_unchanged, "message": message}
    if reboot_required:
        message = ("普通模式驱动包已移除，但 Windows 要求重启电脑；软件不会自动重启。"
                   "重启并断电重开相机后，再以海量存储器模式连接；054C:0336 驱动未改动。")
        save_report(state="msc-restore-pending-reboot", message=message)
        emit("恢复 MSC 需要重启电脑")
        return {"state": "msc-restore-pending-reboot", "task_complete": True,
                "device_IO": False, "camera_firmware_written": False,
                "removed_packages": [name], "reboot_required": True,
                "service_unchanged": service_unchanged, "message": message}
    message = ("普通模式 OEM 驱动包已移除，Windows 已重新扫描设备；054C:0336 驱动未改动。"
               "请断开 USB，将相机断电重开后再以海量存储器模式连接。驱动备份保留在 "
               + str(exported) + "。")
    save_report(state="msc-restored", message=message)
    emit("普通模式驱动已移除；未改动 054C:0336")
    return {"state": "msc-restored", "task_complete": True, "device_IO": False,
            "camera_firmware_written": False, "removed_packages": [name],
            "reboot_required": False, "service_unchanged": True, "message": message}


__all__ = ["inventory", "strict_target_models", "restore_plan", "restore_msc_job"]
