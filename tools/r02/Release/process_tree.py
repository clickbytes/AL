"""End a child process together with everything it started, through a Windows job."""
import ctypes
import os
import subprocess


def _ended(process):
    # A process that is ending can already be refused.
    try:
        process.wait(timeout=1)
        return True
    except subprocess.TimeoutExpired:
        return False


class ProcessTree:
    """Holds `process` in a job of its own. A process it starts joins the job, also after its parent has ended.

    Nothing ends on its own: a build server that a successful build leaves behind stays.
    """

    def __init__(self, process):
        self._process, self._job = process, None
        if os.name != "nt":
            return
        self._kernel = ctypes.WinDLL("kernel32", use_last_error=True)
        self._kernel.CreateJobObjectW.restype = ctypes.c_void_p
        job = ctypes.c_void_p(self._kernel.CreateJobObjectW(None, None))
        if job and self._kernel.AssignProcessToJobObject(job, ctypes.c_void_p(int(process._handle))):
            self._job = job
            return
        error = ctypes.WinError(ctypes.get_last_error())
        if job:
            self._kernel.CloseHandle(job)
        # Windows refuses a process that has already ended. Its exit code and output are still the caller's.
        if not _ended(process):
            process.kill()
            raise error

    def end(self):
        if self._job:
            self._kernel.TerminateJobObject(self._job, 1)
        elif self._process.poll() is None:
            self._process.kill()
        self._process.wait()

    def close(self):
        if self._job:
            self._kernel.CloseHandle(self._job)
            self._job = None
