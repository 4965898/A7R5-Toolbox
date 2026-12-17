# SPDX-License-Identifier: GPL-3.0-only
import unittest

from backup_cleanup import bind


class FileResultError(ValueError):
    def __init__(self, result=0x10000006, action="read", path="/etc/ld.so.preload"):
        self.result, self.action, self.path = result, action, path


def clean_report():
    return dict(upload_stage="not_started", fixed_writes_attempted=0,
                trigger_attempts=0, partition_writes=0,
                camera_file_write_commands_sent=False, preload_written=False,
                debug_commands_sent=False, loader_upload_attempted=False,
                upload_complete=False, loader_execution_observed=False)


class CleanupTests(unittest.TestCase):
    def run_case(self, report, error, may_have_written=False):
        class Operation:
            safe_to_stop = False

            def __call__(self, driver, output, log, supplied_report):
                if error is not None:
                    raise error
                return "unchanged"

        bind(Operation, FileResultError)
        operation = Operation()
        operation.may_have_written = may_have_written
        if error is None:
            self.assertEqual(operation(None, None, None, report), "unchanged")
        else:
            with self.assertRaises(type(error)) as caught:
                operation(None, None, None, report)
            self.assertIs(caught.exception, error)
        return operation.safe_to_stop, report.get("backup_pre_upload_cleanup")

    def test_pre_upload_failure(self):
        self.assertEqual(self.run_case(clean_report(), FileResultError()), (True, True))

    def test_unknown_or_changed_report(self):
        for key, value in clean_report().items():
            for replacement in (None, "unknown", True if value is False else 1):
                report = clean_report()
                report[key] = replacement
                with self.subTest(key=key, replacement=replacement):
                    self.assertEqual(self.run_case(report, FileResultError()), (False, None))
            report = clean_report()
            del report[key]
            self.assertEqual(self.run_case(report, FileResultError()), (False, None))

    def test_other_errors_and_operation_state(self):
        for error in (ValueError("other"), FileResultError(action="write"),
                      FileResultError(path="/other"), FileResultError(result=8)):
            self.assertEqual(self.run_case(clean_report(), error), (False, None))
        for state in (True, None, 0):
            self.assertEqual(self.run_case(clean_report(), FileResultError(), state), (False, None))

    def test_success_unchanged(self):
        report = clean_report()
        self.assertEqual(self.run_case(report, None), (False, None))
        self.assertEqual(report, clean_report())


if __name__ == "__main__":
    unittest.main()
