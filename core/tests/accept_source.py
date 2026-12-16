"""Run from an unpacked source tree. Build and remove both standard DATs."""

import json
import sys
from pathlib import Path
import tempfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from r5core.engine import make_pair
from r5core.format import REFERENCE, require
from r5core.history import plan


def main():
    if len(sys.argv) != 3:
        raise SystemExit("python tests/accept_source.py R5_DAT CR_DAT")
    with tempfile.TemporaryDirectory(dir=Path.cwd()) as work:
        directory, pair = make_pair(
            [Path(p) for p in sys.argv[1:]],
            Path(work),
            plan("4.43", "release"),
            lambda *args: print(*args, flush=True),
        )
        require(
            json.loads((directory / "pair.json").read_bytes()) == pair, "回执读回不一致"
        )
        require(
            [row["role"] for row in pair["artifacts"]] == ["main", "rescue"], "配对错误"
        )
        for row in pair["artifacts"]:
            require(
                (row["version"], row["sha256"]) == REFERENCE[row["role"]],
                "标准组与参考摘要不符",
            )
            require(row["frames"] == 736841 and row["members"] == 147, "读回数量不符")
            print(row["role"], row["version"], row["sha256"])
    print("PASS")


if __name__ == "__main__":
    main()
