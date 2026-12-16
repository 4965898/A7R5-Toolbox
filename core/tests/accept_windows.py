"""Optional Windows end-to-end check. Uses a throwaway database and local files only."""

import argparse
import json
import os
from pathlib import Path
import subprocess
import tempfile


def check(value):
    if not value:
        raise RuntimeError("验收不通过")


def test(args, work):
    env = {k: v for k, v in os.environ.items() if not k.upper().startswith("PYTHON")}
    windows = env["SYSTEMROOT"]
    env["PATH"] = os.path.join(windows, "System32") + ";" + windows

    def run(*items, fail=False):
        p = subprocess.run(
            [str(args.exe.resolve()), "--db", "test.db", *items],
            env=env,
            cwd=work,
            capture_output=True,
        )
        if (p.returncode == 0) == fail:
            raise RuntimeError(
                p.stdout.decode("utf8", "replace") + p.stderr.decode("utf8", "replace")
            )
        data = json.loads(p.stdout.splitlines()[-1])
        check(data["event"] == ("error" if fail else "result"))
        return data.get("data")

    cam = ["--camera", "离线验收 A"]
    run("profile", *cam, "--current", "4.50")
    check(run("plan", *cam)["main"] == "4.51")
    run("plan", *cam, "--target", "release", fail=True)
    r = run(
        "build",
        *cam,
        str(args.first.resolve()),
        str(args.second.resolve()),
        "--out",
        "测试输出",
        "--target",
        "4.63",
        "--rescue",
        "4.80"
    )
    check(
        [p["sha256"] for p in r["artifacts"]]
        == [
            "b9eeebd7d03524cc79b35e8224562204d0a7a6aac7964efe29b1d695726c1e35",
            "5ed1de79eefcf247c7fbc8e4e15c4667b55fdbad1ba668b6d1d3a058ebde2604",
        ]
    )
    check(run("history", *cam)["camera"]["current"] == "4.50")
    run(
        "record", *cam, "--batch", r["batch"], "--role", "main", "--status", "confirmed"
    )
    check(run("plan", *cam)["main"] == "4.64")
    run(
        "verify",
        str(Path(r["directory"]) / r["artifacts"][0]["file"]),
        "--role",
        "rescue",
        "--version",
        "4.63",
        fail=True,
    )
    print("PASS")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    for key in ("exe", "first", "second"):
        parser.add_argument(key, type=Path)
    args = parser.parse_args()
    with tempfile.TemporaryDirectory(dir=Path.cwd()) as d:
        test(args, d)
