"""One local SQLite ledger per Windows user. Camera identifiers are offline aliases."""

import datetime
import json
import re
import sqlite3
from pathlib import Path
from .format import REFERENCE, require, read_json, write_json


def number(text):
    require(
        isinstance(text, str) and re.fullmatch(r"4\.[0-9]{2}", text),
        "版本格式应为 4.xx",
    )
    return int(text[2:])


def version(n):
    return f"4.{n:02}"


def plan(current, target="auto", rescue=None):
    now = number(current)
    main = (
        now + 1 if target == "auto" else (number(REFERENCE["main"][0]) if target == "release" else number(target))
    )
    default = number(REFERENCE["rescue"][0]) if target == "release" else main + 1
    backup = default if rescue is None else number(rescue)
    require(now < main, "目标版本必须高于机身已确认版本")
    require(main < backup, "恢复版本必须高于功能版本")
    require(backup <= 98, "版本空间不足。请保留 4.99 并为恢复包留出更高版本")
    return dict(current=current, main=version(main), rescue=version(backup))


def alias(name):
    require(
        isinstance(name, str)
        and name == name.strip()
        and 0 < len(name) <= 64
        and all(c.isprintable() for c in name),
        "请填写 1 至 64 字的本机别名",
    )
    return name


def timestamp():
    return datetime.datetime.now(datetime.timezone.utc).isoformat(
        timespec="milliseconds"
    )


class History:
    def __init__(self, path):
        path.parent.mkdir(parents=True, exist_ok=True)
        db = self.db = sqlite3.connect(path, timeout=10)
        db.row_factory = sqlite3.Row
        db.execute("PRAGMA foreign_keys=ON")
        db.executescript(
            """
        CREATE TABLE IF NOT EXISTS cameras(
           name TEXT PRIMARY KEY, current TEXT NOT NULL, origin TEXT NOT NULL,
           rev INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS packages(
           batch TEXT NOT NULL,role TEXT NOT NULL,cam TEXT NOT NULL REFERENCES cameras(name),
           version TEXT NOT NULL,baseline TEXT NOT NULL,sha256 TEXT NOT NULL,
           status TEXT NOT NULL,folder TEXT,PRIMARY KEY(batch,role));
        CREATE TABLE IF NOT EXISTS events(
           seq INTEGER PRIMARY KEY,cam TEXT NOT NULL REFERENCES cameras(name),
           time TEXT NOT NULL,kind TEXT NOT NULL,version TEXT NOT NULL,
           origin TEXT NOT NULL,batch TEXT,role TEXT);
        """
        )

    def close(self):
        self.db.close()

    def profiles(self):
        return [dict(r) for r in self.db.execute("SELECT * FROM cameras ORDER BY name")]

    def profile(self, name):
        r = self.db.execute(
            "SELECT * FROM cameras WHERE name=?", (alias(name),)
        ).fetchone()
        require(r is not None, "机身尚未登记，请先确认机身显示版本")
        return dict(r)

    def _event(self, name, kind, v, origin, batch=None, role=None):
        self.db.execute(
            "INSERT INTO events(cam,time,kind,version,origin,batch,role) VALUES(?,?,?,?,?,?,?)",
            (name, timestamp(), kind, v, origin, batch, role),
        )

    def register(self, name, current, origin):
        alias(name)
        alias(origin)
        number(current)
        with self.db:
            self.db.execute(
                """INSERT INTO cameras VALUES(?,?,?,1)
                ON CONFLICT(name) DO UPDATE SET current=excluded.current,origin=excluded.origin,rev=rev+1""",
                (name, current, origin),
            )
            self._event(name, "declared", current, origin)
        return self.profile(name)

    def snapshot(self, name):
        def rows(sql):
            return [dict(r) for r in self.db.execute(sql, (name,))]

        return dict(
            schema=1,
            camera=self.profile(name),
            packages=rows("SELECT * FROM packages WHERE cam=? ORDER BY rowid"),
            events=rows("SELECT * FROM events WHERE cam=? ORDER BY seq"),
        )

    def check_pending(self, name):
        pending = self.db.execute(
            """SELECT 1 FROM packages p JOIN cameras c ON p.cam=c.name
               WHERE p.cam=? AND p.status='installed' AND p.version>c.current LIMIT 1""",
            (name,),
        ).fetchone()
        require(not pending, "有待核实的安装。请先到「本地记录」核对实际机身版本。")

    def lock_profile(self, profile):
        self.db.execute("BEGIN IMMEDIATE")
        self.check_pending(profile["name"])
        require(
            self.profile(profile["name"]) == profile,
            "生成期间机身记录有变化，请重新规划",
        )

    def generated(self, name, folder, manifest):
        with self.db:
            for item in manifest["artifacts"]:
                v = item["version"]
                batch = manifest["batch"]
                role = item["role"]
                self.db.execute(
                    "INSERT INTO packages VALUES(?,?,?,?,?,?,?,?)",
                    (
                        batch,
                        role,
                        name,
                        v,
                        item["baseline"],
                        item["sha256"],
                        "generated",
                        str(folder),
                    ),
                )
                self._event(name, "generated", v, "R5 Core", batch, role)

    def record(self, name, batch, role, status, observed=None):
        # These are explicit user reports. No device or card is queried here.
        with self.db:
            self.db.execute("BEGIN IMMEDIATE")
            profile = self.profile(name)
            key = (name, batch, role)
            item = self.db.execute(
                "SELECT * FROM packages WHERE cam=? AND batch=? AND role=?", key
            ).fetchone()
            require(item is not None, "当前机身无此生成记录")
            if status == "unchanged":
                require(item["status"] == "installed" and observed == profile["current"]
                        and number(observed) < number(item["version"]),
                        "只有待核实的安装可登记版本未变，请重新核对机身版本")
                self.db.execute(
                    "UPDATE packages SET status='unchanged' WHERE cam=? AND batch=? AND role=?", key
                )
                self.db.execute("UPDATE cameras SET rev=rev+1 WHERE name=?", (name,))
                self._event(name, "unchanged", observed, "user", batch, role)
                return self.profile(name)
            order = ["generated", "copied", "installed", "confirmed"]
            require(
                status in order and item["status"] in order and order.index(item["status"]) < order.index(status),
                "状态重复或倒退",
            )
            v = item["version"]
            require(number(v) > number(profile["current"]), "旧包无法推进该机身版本")
            self.db.execute(
                "UPDATE packages SET status=? WHERE cam=? AND batch=? AND role=?",
                (status, *key),
            )
            if status == "confirmed":
                self.db.execute(
                    "UPDATE cameras SET current=?,origin=?,rev=rev+1 WHERE name=?",
                    (v, "R5 Core " + item["baseline"], name),
                )
            self._event(name, status, v, "user", batch, role)
        return self.profile(name)

    def export(self, name, path):
        state = self.snapshot(name)
        for row in state["packages"]:
            row["folder"] = None
        write_json(path, state)

    def restore(self, path):
        require(path.stat().st_size <= 16 << 20, "记录过大")
        data = read_json(path)
        require(data["schema"] == 1, "记录格式不支持")
        c = data["camera"]
        name = alias(c["name"])
        number(c["current"])
        with self.db:
            self.db.execute("BEGIN IMMEDIATE")
            require(
                not self.db.execute(
                    "SELECT 1 FROM cameras WHERE name=?", (name,)
                ).fetchone(),
                "已有同名机身，不覆盖",
            )
            self.db.execute(
                "INSERT INTO cameras VALUES(?,?,?,1)",
                (name, c["current"], alias(c["origin"])),
            )
            for row in data["packages"]:
                require(
                    row["cam"] == name
                    and row["role"] in ("main", "rescue")
                    and row["status"]
                    in ("generated", "copied", "installed", "confirmed", "unchanged")
                    and re.fullmatch("[a-f0-9]{32}", row["batch"])
                    and re.fullmatch("[a-f0-9]{64}", row["sha256"]),
                    "无效的包记录",
                )
                number(row["version"])
                require(
                    (
                        row["baseline"] in ("4.47", "4.48") or re.fullmatch(r"4\.44(?:-M(?:0[0-9]|1[0-4]))?", row["baseline"])
                        if row["role"] == "main"
                        else row["baseline"] in ("4.38", "4.44")
                    ),
                    "功能基线错误",
                )
                self.db.execute(
                    "INSERT INTO packages VALUES(?,?,?,?,?,?,?,NULL)",
                    tuple(
                        row[k]
                        for k in (
                            "batch",
                            "role",
                            "cam",
                            "version",
                            "baseline",
                            "sha256",
                            "status",
                        )
                    ),
                )
            for event in data["events"]:
                require(
                    event["cam"] == name
                    and event["kind"]
                    in (
                        "declared",
                        "generated",
                        "copied",
                        "installed",
                        "confirmed",
                        "unchanged",
                        "imported",
                    ),
                    "记录不属于此机身",
                )
                number(event["version"])
                self.db.execute(
                    "INSERT INTO events(cam,time,kind,version,origin,batch,role) VALUES(?,?,?,?,?,?,?)",
                    tuple(
                        event[k]
                        for k in (
                            "cam",
                            "time",
                            "kind",
                            "version",
                            "origin",
                            "batch",
                            "role",
                        )
                    ),
                )
            self._event(name, "imported", c["current"], c["origin"])
        return self.profile(name)
