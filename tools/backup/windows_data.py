"""Windows account and process checks for offline snapshots."""

import csv
import ctypes
import os
from pathlib import Path
import subprocess


def require_offline():
    """Conservatively refuse a snapshot when a standard AL process is running."""
    tasklist = Path(os.environ["SystemRoot"]) / "System32" / "tasklist.exe"
    result = subprocess.run([str(tasklist), "/NH", "/FO", "CSV"], capture_output=True,
                            encoding="oem", errors="replace", timeout=15, check=True)
    rows = list(csv.reader(result.stdout.splitlines()))
    if not rows or any(len(row) != 5 for row in rows):
        raise ValueError("Cannot confirm that AL is offline.")
    if any(row[0].lower() in {"al.desktop.exe", "al.sessionhost.exe"} for row in rows):
        raise ValueError("Finish all AL sessions and close Desktop and SessionHost first.")


class _Blob(ctypes.Structure):
    _fields_ = [("length", ctypes.c_uint32), ("data", ctypes.c_void_p)]


def _blob(data):
    return _Blob(len(data), ctypes.cast(ctypes.c_char_p(data), ctypes.c_void_p))


def dpapi(data, *, protect, purpose=None, check_length=None, validate_only=False):
    """Use current-user protection. Validate secrets in place without returning a copy."""
    source, result = _blob(data), _Blob()
    salt = _blob(purpose) if purpose else None
    crypt = ctypes.WinDLL("crypt32.dll")
    transform = crypt.CryptProtectData if protect else crypt.CryptUnprotectData
    free = ctypes.WinDLL("kernel32.dll").LocalFree
    free.argtypes = [ctypes.c_void_p]
    free.restype = ctypes.c_void_p
    try:
        if not transform(ctypes.byref(source), None, ctypes.byref(salt) if salt else None,
                         None, None, 1, ctypes.byref(result)):
            raise ValueError("Cannot access protected data with this Windows account.")
        if check_length is not None:
            if result.length != check_length:
                raise ValueError("Invalid protected data length.")
            return
        if validate_only:
            return
        return ctypes.string_at(result.data, result.length)
    finally:
        if result.data:
            ctypes.memset(result.data, 0, result.length)
            free(result.data)
