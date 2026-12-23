"""Host-side resilience for transient USB/Windows stalls.

These helpers do not change the camera protocol or the fixed-read/write
allowlists.  They only give a healthy-but-slow device more time, retry a
Windows file replace that antivirus briefly holds open, and classify the
timeout exception used by the two post-terminal fallback paths.
"""
import contextlib
import hashlib
import os
import time


# The upstream session caps a single bulk read at 8000 ms.  The first real
# stock-4.00 install returned DONE / native readback success on the camera, but
# the following host read waited exactly 8.005 s without a response header.
# Use a bounded 20 s ceiling for those reads; the session still has its own
# overall deadline and every state/allowlist check is unchanged.
BULK_READ_TIMEOUT_MS = 20000


def is_usb_timeout(error):
    """Return True for the libusb timeout raised by the bundled PyUSB."""
    return type(error).__name__ == "USBTimeoutError"


def native_write_proof(report, candidate_sha, expected_candidate):
    """Return True only for the exact native write/readback proof path.

    Used by the narrow host-timeout fallbacks. The camera must have reported
    native write complete, full readback verified and reopened readback
    verified, and the native logical partition hash and the compiled candidate
    must both match the manifest.
    """
    return (report.get("native_write_complete") is True
            and report.get("native_full_readback_verified") is True
            and report.get("native_reopened_readback_verified") is True
            and report.get("native_logical_partition_sha256") == candidate_sha
            and expected_candidate is not None
            and hashlib.sha256(expected_candidate).hexdigest() == candidate_sha)


def state_repeat_timeout_allowed(report, candidate_sha, expected_candidate, *,
                                 force, sector_readback, expected_preload_absent, error):
    """Allow only a final redundant state-repeat read to time out.

    At this point the host full-partition readback has already matched the
    candidate, so the native proof plus the already-verified host readback are
    sufficient. This deliberately does not cover forced/sector downloads or
    content-baseline paths.
    """
    return (not force and not sector_readback and expected_preload_absent
            and is_usb_timeout(error)
            and native_write_proof(report, candidate_sha, expected_candidate))


def replace_with_retry(source, target, *, attempts=8, delay=0.2):
    """Retry os.replace when Windows reports a transient sharing/permission error."""
    for attempt in range(attempts):
        try:
            os.replace(source, target)
            return
        except OSError as error:
            transient = (getattr(error, "winerror", None) in (5, 32)
                         or getattr(error, "errno", None) in (13, 16, 32))
            if not transient or attempt + 1 == attempts:
                raise
            time.sleep(delay)


@contextlib.contextmanager
def longer_bulk_reads(minimum_ms=BULK_READ_TIMEOUT_MS):
    """Give reads that hit the engine's 8000 ms cap a longer bounded wait.

    Only the exact 8000 ms values returned by session.timeout() are widened;
    shorter timeouts caused by a nearly exhausted session deadline are kept.
    A missing PyUSB installation (e.g. a pure offline test) is a no-op.
    """
    try:
        import usb.core
    except Exception:
        yield
        return
    original = usb.core.Device.read

    def read(device, endpoint, size_or_buffer, timeout=None):
        if timeout is not None and int(timeout) == 8000 and minimum_ms > 8000:
            timeout = minimum_ms
        return original(device, endpoint, size_or_buffer, timeout=timeout)

    usb.core.Device.read = read
    try:
        yield
    finally:
        usb.core.Device.read = original
