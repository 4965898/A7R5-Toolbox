# A7R5 Toolbox headless installer

This adapter is licensed under GPL-3.0-only. See [LICENSE](LICENSE). The main application has its own license. This directory includes the preferred editable source and tests for the adapter.

The adapter uses the original [DaCong A7R5 v1.0 engine](https://github.com/DaCongJiang/dacong-a7r5/tree/v1.0). It preserves the upstream backup, write and complete readback transactions. The Windows GUI is not loaded.

The original engine, interpreter, templates and third-party libraries are obtained from the upstream v1.0 archive. The offline build carries an unchanged local copy of that archive under app/Components. The source tree excludes the archive. They keep their original notices. Their sources and provenance must be reviewed separately before redistributing or modifying those materials. This project does not claim that a separate process alone resolves every licensing issue.

`backend.py --job <directory>` reads one request and writes `events.jsonl` and `summary.json`. Supported actions are `info`, `probe` and `install`. Installation requires an explicit approval field and a reported original 4.00 version, then checks the actual updater preimage. The CLI has no arbitrary shell, force-write or SSH command.

The upstream backup produces a relative path. The adapter verifies that file and creates the absolute `backup_file` manifest required by the original update API. It compares the current Windows device instance and physical location against the backup result within the same continuous task. That is a continuity check, not a unique hardware identity guarantee.

### Windows USB 端口 / Windows USB ports

安装后端在单次任务的 Python 进程内成对适配 v1.0 的端口编码和解码。自检、备份、写入前核对和 USB 恢复观察共用同一条物理路径。端口号均在 1–15 时沿用原整数 ID。出现更高端口号时，用 `usb8:` 加上总线及各级端口的十六进制字节串，例如总线 2 的 19 号口为 `usb8:0213`。路径仍限 1–5 级，每级 1–255。不改上游 ZIP、机身内容或驱动。端口变化会中止连续性检查。

The adapter binds both v1.0 Windows location functions in the job process. Legacy paths retain their integer IDs. Higher port numbers use a tagged `usb8:` hex string with one byte for the bus and one per port, up to five levels. Probing, backup, update preparation and recovery checks use the same path. The upstream archive stays intact. A change of USB path still fails the continuity check.

Progress and local evidence can contain private device information. Users should keep the task folder and device backup private.

In 0.8.1 a completed backup must also show stable USB recovery before proceeding. A failed recovery check, unconfirmed readback or incomplete write stops the flow. Preflight failures, safe exits before writing and unresolved outcomes are recorded separately. Toolbox serializes operations across windows. The adapter checks for unfinished sibling installations if the parent exits.

Tests use synthetic receipts including both successful and contradictory reports. They do not connect to a camera or validate hardware behavior. Run from the repository root with `python -B -m unittest discover -s InstallBackend -p test_backend.py -v`.

