"""Tell whether the default instance of an installed host runs for this Windows login."""
import ctypes
from ctypes import wintypes
import hashlib
import os

SYNCHRONIZE = 0x00100000
TOKEN_QUERY, TOKEN_USER = 0x0008, 1


def user_sid():
    advapi, kernel = ctypes.WinDLL("advapi32", use_last_error=True), ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.GetCurrentProcess.restype = wintypes.HANDLE
    advapi.OpenProcessToken.argtypes = (wintypes.HANDLE, wintypes.DWORD, ctypes.POINTER(wintypes.HANDLE))
    advapi.GetTokenInformation.argtypes = (wintypes.HANDLE, ctypes.c_int, ctypes.c_void_p, wintypes.DWORD,
                                           ctypes.POINTER(wintypes.DWORD))
    advapi.ConvertSidToStringSidW.argtypes = (ctypes.c_void_p, ctypes.POINTER(wintypes.LPWSTR))
    kernel.LocalFree.argtypes = (ctypes.c_void_p,)
    kernel.CloseHandle.argtypes = (wintypes.HANDLE,)
    token = wintypes.HANDLE()
    if not advapi.OpenProcessToken(kernel.GetCurrentProcess(), TOKEN_QUERY, ctypes.byref(token)):
        raise ctypes.WinError(ctypes.get_last_error())
    try:
        buffer, length = ctypes.create_string_buffer(256), wintypes.DWORD()
        if not advapi.GetTokenInformation(token, TOKEN_USER, buffer, len(buffer), ctypes.byref(length)):
            raise ctypes.WinError(ctypes.get_last_error())
        text = wintypes.LPWSTR()
        # TOKEN_USER starts with the pointer to the SID.
        if not advapi.ConvertSidToStringSidW(ctypes.c_void_p.from_buffer(buffer), ctypes.byref(text)):
            raise ctypes.WinError(ctypes.get_last_error())
        try:
            return text.value
        finally:
            kernel.LocalFree(text)
    finally:
        kernel.CloseHandle(token)


def session_id():
    identifier = wintypes.DWORD()
    ctypes.WinDLL("kernel32").ProcessIdToSessionId(os.getpid(), ctypes.byref(identifier))
    return identifier.value


def upper_invariant(text):
    """ToUpperInvariant of .NET: one character stays one, and these two keep their form."""
    return "".join(char if len(char.upper()) != 1 or char in "\u0131\u017f" else char.upper() for char in text)


def folder_key(folder):
    """AL.Session.Transport.Installation.FolderKey. Both have a test with the same value."""
    path = os.path.normpath(str(folder)).rstrip("\\") + "\\"
    return hashlib.sha256(upper_invariant(path).encode("utf-8")).hexdigest().upper()[:24]


def owner_mutex(folder):
    """The name the default instance of the host in this folder gives its mutex."""
    return f"AL-R02-{user_sid()}-{session_id()}-{folder_key(folder)}-{'0' * 32}"


def default_owner(folder):
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.OpenMutexW.restype = wintypes.HANDLE
    kernel.OpenMutexW.argtypes = (wintypes.DWORD, wintypes.BOOL, wintypes.LPCWSTR)
    kernel.CloseHandle.argtypes = (wintypes.HANDLE,)
    handle = kernel.OpenMutexW(SYNCHRONIZE, False, owner_mutex(folder))
    if handle:
        kernel.CloseHandle(handle)
    return bool(handle)
