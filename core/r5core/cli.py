"""UTF-8 JSON Lines protocol for a future GUI and the standalone CLI."""

import argparse
import json
import os
from pathlib import Path
import sqlite3
import sys

from . import __version__
from .format import REFERENCE, require
from .history import History, plan


def output(event, **fields):
    print(json.dumps({"event": event, **fields}, ensure_ascii=False), flush=True)


def parser():
    p = argparse.ArgumentParser(prog="r5core", description="A7R V 离线固件生成核心")
    p.add_argument("--version", action="version", version=__version__)
    p.add_argument("--db", type=Path, help="本地 SQLite 记录库")
    s = p.add_subparsers(dest="action", required=True)
    s.add_parser("list", help="列出本地机身")
    for name, help_text in [
        ("profile", "登记机身或更新已知的真实版本"),
        ("history", "查询记录"),
        ("plan", "只预览版本"),
        ("build", "生成功能及恢复包"),
        ("record", "手动记录后续状态"),
        ("export", "导出本地记录"),
    ]:
        cmd = s.add_parser(name, help=help_text)
        cmd.add_argument("--camera", required=True, help="本机别名")
        if name == "profile":
            cmd.add_argument("--current", required=True)
            cmd.add_argument("--origin", default="手动登记")
        if name in ("plan", "build"):
            cmd.add_argument(
                "--features",
                type=int,
                default=15,
                help="Auto 1、画幅 2、滤镜 4、A 口 8，相加后为 0 到 15",
            )
            cmd.add_argument("--target", default="auto", help="auto、release 或 4.xx")
            cmd.add_argument("--rescue", help="恢复版本，默认高于功能版一档")
        if name == "build":
            cmd.add_argument("dat", nargs=2, type=Path)
            cmd.add_argument("--out", type=Path, required=True)
            cmd.add_argument(
                "--cancel-file", type=Path, help="检测到此文件则在下一阶段取消"
            )
        if name == "record":
            cmd.add_argument("--batch", required=True)
            cmd.add_argument("--role", choices=REFERENCE, required=True)
            cmd.add_argument(
                "--status", choices=("copied", "installed", "confirmed", "unchanged"), required=True
            )
            cmd.add_argument("--observed", help="版本未变时在机身菜单核实的版本")
        if name == "export":
            cmd.add_argument("file", type=Path)
    s.add_parser("import", help="导入本地记录").add_argument("file", type=Path)
    v = s.add_parser("verify", help="独立核对 DAT 的角色、版本和完整性")
    v.add_argument("file", type=Path)
    v.add_argument("--role", choices=REFERENCE, required=True)
    v.add_argument("--version", dest="target", required=True)
    return p


def dispatch(args, db):
    cmd = args.action
    if cmd == "list":
        return db.profiles()
    if cmd == "import":
        return db.restore(args.file)
    cam = args.camera
    if cmd == "profile":
        return db.register(cam, args.current, args.origin)
    if cmd == "history":
        return db.snapshot(cam)
    if cmd == "record":
        return db.record(cam, args.batch, args.role, args.status, args.observed)
    if cmd == "export":
        db.export(cam, args.file)
        return {"export": str(args.file)}
    profile = db.profile(cam)
    db.check_pending(cam)
    selection = plan(profile["current"], args.target, args.rescue)
    require(0 <= args.features <= 15, "功能组合超出范围")
    selection["features"] = args.features
    if cmd == "plan":
        return selection
    from .engine import make_pair

    def progress(stage, role=None):
        if args.cancel_file and args.cancel_file.exists():
            raise InterruptedError("已取消")
        output("progress", stage=stage, role=role)

    output("plan", camera=cam, **selection)
    dest, receipt = make_pair(
        args.dat,
        args.out,
        selection,
        progress,
        lambda: db.lock_profile(profile),
    )
    try:
        db.generated(cam, dest, receipt)
    except sqlite3.Error as exc:
        raise RuntimeError(f"两包已验收并保存在 {dest}，本地记录写入失败") from exc
    return {"directory": str(dest), **receipt}


def main():
    if sys.stdout is not None:
        sys.stdout.reconfigure(encoding="utf-8")
    try:
        args = parser().parse_args()
    except SystemExit as exc:
        if exc.code == 2:
            output("error", code="Arguments", message="参数错误，请检查命令格式")
        return exc.code
    try:
        if args.action == "verify":
            from .engine import verify
            from .history import number

            n = number(args.target)
            require(
                1 <= n <= 97 if args.role == "main" else 2 <= n <= 98,
                "版本超出允许范围",
            )
            result = verify(args.file, args.role, args.target)
        else:
            default = (
                Path(os.environ.get("LOCALAPPDATA", Path.home() / ".local/share"))
                / "A7RVToolbox"
                / "history.sqlite3"
            )
            db = History(args.db or default)
            try:
                result = dispatch(args, db)
            finally:
                db.close()
        output("result", data=result)
        return 0
    except (KeyboardInterrupt, InterruptedError):
        output("cancelled")
        return 130
    except Exception as exc:
        output("error", code=type(exc).__name__, message=str(exc) or "验证失败")
        return 1
