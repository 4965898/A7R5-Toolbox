# A7R5 Toolbox headless installer

This adapter is licensed under GPL-3.0-only. See [LICENSE](LICENSE). The main application has its own license. This directory includes the preferred editable source and tests for the adapter.

The adapter uses the original [DaCong A7R5 v1.0 engine](https://github.com/DaCongJiang/dacong-a7r5/tree/v1.0). It preserves the upstream backup, write and complete readback transactions. The Windows GUI is not loaded.

The original engine, interpreter, templates and third-party libraries are obtained from the upstream v1.0 archive. The offline build carries an unchanged local copy of that archive under app/Components. The source tree excludes the archive. They keep their original notices. Their sources and provenance must be reviewed separately before redistributing or modifying those materials. This project does not claim that a separate process alone resolves every licensing issue.

`backend.py --job <directory>` reads one request and writes `events.jsonl` and `summary.json`. Supported actions are `info`, `probe` and `install`. Installation requires an explicit approval field and a reported original 4.00 version, then checks the actual updater preimage. The CLI has no arbitrary shell, force-write or SSH command.

The upstream backup produces a relative path. The adapter verifies that file and creates the absolute `backup_file` manifest required by the original update API. It compares the current Windows device instance and physical location against the backup result within the same continuous task. That is a continuity check, not a unique hardware identity guarantee.

Progress and local evidence can contain private device information. Users should keep the task folder and device backup private.

In 0.8.1 a completed backup must also show stable USB recovery before proceeding. A failed recovery check, unconfirmed readback or incomplete write stops the flow. Preflight failures, safe exits before writing and unresolved outcomes are recorded separately. Toolbox serializes operations across windows. The adapter checks for unfinished sibling installations if the parent exits.

Tests use synthetic receipts including both successful and contradictory reports. They do not connect to a camera or validate hardware behavior. Run from the repository root with `python -B -m unittest discover -s InstallBackend -p test_backend.py -v`.

