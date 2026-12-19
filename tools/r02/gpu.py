"""Read Windows GPU Process Memory counters for one PID."""

import ctypes as ct
from ctypes import wintypes as wt
import os


_COUNTERS = {
    "shared": "Shared Usage",
    "dedicated": "Dedicated Usage",
    "committed": "Total Committed",
}
_MORE_DATA = 0x800007D2
_FORMAT_LARGE = 0x400
_HANDLE_REF = ct.POINTER(wt.HANDLE)
_DWORD_REF = ct.POINTER(wt.DWORD)


class _Value(ct.Structure):
    _fields_ = [("status", wt.DWORD), ("large", ct.c_longlong)]


class _Item(ct.Structure):
    _fields_ = [("name", wt.LPWSTR), ("value", _Value)]


class _Unavailable(Exception):
    pass


def _check(status, operation):
    if status:
        raise _Unavailable(f"{operation}:0x{status:08x}")


def _pdh():
    pdh = ct.WinDLL("pdh.dll", winmode=0x800)  # LOAD_LIBRARY_SEARCH_SYSTEM32
    signatures = {
        "PdhOpenQueryW": (wt.LPCWSTR, ct.c_size_t, _HANDLE_REF),
        "PdhCloseQuery": (wt.HANDLE,),
        "PdhAddEnglishCounterW": (wt.HANDLE, wt.LPCWSTR, ct.c_size_t, _HANDLE_REF),
        "PdhCollectQueryData": (wt.HANDLE,),
        "PdhGetFormattedCounterArrayW": (
            wt.HANDLE, wt.DWORD, _DWORD_REF, _DWORD_REF, ct.c_void_p
        ),
    }
    for name, signature in signatures.items():
        function = getattr(pdh, name)
        function.argtypes = signature
        function.restype = wt.DWORD
    return pdh


def _counter_rows(pdh, handle):
    size = wt.DWORD()
    count = wt.DWORD()
    get_array = pdh.PdhGetFormattedCounterArrayW
    status = get_array(handle, _FORMAT_LARGE, ct.byref(size), ct.byref(count), None)
    if status == 0 and not count.value:
        return
    for _ in range(3):
        if status != _MORE_DATA:
            break
        buffer = ct.create_string_buffer(size.value)
        status = get_array(handle, _FORMAT_LARGE, ct.byref(size), ct.byref(count), buffer)
        if status == 0:
            rows = ct.cast(buffer, ct.POINTER(_Item))
            for index in range(count.value):
                row = rows[index]
                yield row.name, row.value.status, row.value.large
            return
    _check(status, "read")


def _sum_pid(rows, pid):
    prefix = f"pid_{pid}_"
    values = []
    for name, status, value in rows:
        if name is None or not name.startswith(prefix):
            continue
        if status not in (0, 1) or value < 0:  # PDH_CSTATUS_VALID_DATA / NEW_DATA
            raise _Unavailable("invalid_pid_counter")
        values.append(value)
    if not values:
        raise _Unavailable("no_pid_instances")
    return sum(values)


def sample_gpu(pid: int) -> dict:
    """Return all three byte counts, or None for each when the sample is unavailable."""
    try:
        if type(pid) is not int or not 0 < pid <= 0xFFFFFFFF:
            raise _Unavailable("invalid_pid")
        if os.name != "nt":
            raise _Unavailable("not_windows")
        pdh = _pdh()
        query = wt.HANDLE()
        _check(pdh.PdhOpenQueryW(None, 0, ct.byref(query)), "open")
        try:
            counters = {}
            for key, name in _COUNTERS.items():
                handle = wt.HANDLE()
                path = rf"\GPU Process Memory(*)\{name}"
                _check(pdh.PdhAddEnglishCounterW(query, path, 0, ct.byref(handle)), f"add_{key}")
                counters[key] = handle
            _check(pdh.PdhCollectQueryData(query), "collect")
            return {
                **{key: _sum_pid(_counter_rows(pdh, handle), pid)
                   for key, handle in counters.items()},
                "available": True,
            }
        finally:
            pdh.PdhCloseQuery(query)
    except (_Unavailable, OSError, AttributeError) as error:
        reason = str(error) if isinstance(error, _Unavailable) else "pdh_unavailable"
        return {**dict.fromkeys(_COUNTERS), "available": False, "reason": reason}
