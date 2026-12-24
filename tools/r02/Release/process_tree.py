"""End a child process together with everything it started, through a Windows job."""
import ctypes
import os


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
        if not job or not self._kernel.AssignProcessToJobObject(job, ctypes.c_void_p(int(process._handle))):
            error = ctypes.WinError(ctypes.get_last_error())
            process.kill()
            raise error
        self._job = job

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
