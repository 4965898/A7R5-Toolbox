# SPDX-License-Identifier: GPL-3.0-only
"""Render the stock-absent payloads without modifying the verified v1.0 ZIP."""
import hashlib
import json
from pathlib import Path
import re

HERE = Path(__file__).resolve().parent
TEMPLATES = HERE / "templates"
_MANIFEST = json.loads((HERE / "templates-stock-absent.json").read_text(encoding="utf-8"))
_FILES = _MANIFEST["files"]
_MARKER = _MANIFEST["run_marker"].encode()


def install(common):
    original = common.render_template

    def render_template(name, run, password_hash=None):
        record = _FILES.get(name)
        if record is None:
            return original(name, run, password_hash)
        if not isinstance(run, str) or not re.fullmatch("[0-9a-f]{32}", run):
            raise ValueError("本次会话号无效")
        raw = (TEMPLATES / name).read_bytes()
        if len(raw) != record["bytes"] or hashlib.sha256(raw).hexdigest() != record["sha256"]:
            raise ValueError("预编译载荷身份变化")
        if raw.count(_MARKER) != record["fields"]["run"]:
            raise ValueError("会话字段数量变化")
        if record.get("fields", {}).get("password_hash", 0):
            raise ValueError("兼容模板不含密码字段")
        return raw.replace(_MARKER, run.encode())

    common.render_template = render_template
