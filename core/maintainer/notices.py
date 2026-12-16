"""Collect licenses from the exact packages used for the portable build."""

import importlib.metadata as metadata
from pathlib import Path
import shutil
import sys

dest = Path(sys.argv[1]) / "runtime"
dest.mkdir(parents=True, exist_ok=True)
shutil.copyfile(Path(sys.base_prefix) / "LICENSE.txt", dest / "Python-LICENSE.txt")
for name in (
    "numpy",
    "cryptography",
    "pycryptodomex",
    "cffi",
    "pycparser",
    "pyinstaller",
    "pyinstaller-hooks-contrib",
):
    dist = metadata.distribution(name)
    for item in dist.files:
        if ".dist-info/" in str(item) and item.name.upper().startswith(
            ("LICENSE", "NOTICE", "COPYING")
        ):
            shutil.copyfile(
                dist.locate_file(item), dest / f"{name}-{dist.version}-{item.name}"
            )
