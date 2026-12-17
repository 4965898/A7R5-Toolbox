# SPDX-License-Identifier: GPL-3.0-only
"""Allow the existing session cleanup after a verified pre-upload read failure."""


def bind(operation_class, file_result_error):
    original = operation_class.__call__

    def pre_upload_read_cleanup(self, driver, output, log, report):
        try:
            return original(self, driver, output, log, report)
        except file_result_error as error:
            counters = ("fixed_writes_attempted", "trigger_attempts", "partition_writes")
            flags = ("camera_file_write_commands_sent", "preload_written",
                     "debug_commands_sent", "loader_upload_attempted",
                     "upload_complete", "loader_execution_observed")
            if (error.action == "read" and error.path == "/etc/ld.so.preload"
                    and type(error.result) is int and error.result == 0x10000006
                    and getattr(self, "may_have_written", None) is False
                    and isinstance(report, dict)
                    and report.get("upload_stage") == "not_started"
                    and all(type(report.get(key)) is int and report[key] == 0
                            for key in counters)
                    and all(report.get(key) is False for key in flags)):
                self.safe_to_stop = True
                report["backup_pre_upload_cleanup"] = True
            raise

    operation_class.__call__ = pre_upload_read_cleanup
