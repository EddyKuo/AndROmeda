"""Files that only the player's own account of this computer may read. The client does the same (private_file.cpp)."""

from __future__ import annotations

import os
import re
import sys
from pathlib import Path

if sys.platform == "win32":
    import ctypes
    from ctypes import wintypes

    _TOKEN_QUERY, _TOKEN_USER = 0x8, 1
    _GENERIC_WRITE, _CREATE_NEW, _NORMAL = 0x40000000, 1, 0x80
    _DACL = 0x4
    _kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    _security = ctypes.WinDLL("advapi32", use_last_error=True)
    _kernel.GetCurrentProcess.restype = wintypes.HANDLE
    _kernel.CloseHandle.argtypes = (wintypes.HANDLE,)
    _kernel.LocalFree.argtypes = (ctypes.c_void_p,)
    _kernel.CreateFileW.restype = wintypes.HANDLE
    _security.OpenProcessToken.argtypes = (wintypes.HANDLE, wintypes.DWORD, ctypes.POINTER(wintypes.HANDLE))
    _security.GetFileSecurityW.argtypes = (
        wintypes.LPCWSTR,
        wintypes.DWORD,
        ctypes.c_void_p,
        wintypes.DWORD,
        ctypes.POINTER(wintypes.DWORD),
    )

    class _Attributes(ctypes.Structure):
        _fields_ = (("size", wintypes.DWORD), ("descriptor", ctypes.c_void_p), ("inherit", wintypes.BOOL))

    def _check(done: object) -> None:
        if not done:
            raise ctypes.WinError(ctypes.get_last_error())

    def _my_sid() -> str:
        token = wintypes.HANDLE()
        _check(_security.OpenProcessToken(_kernel.GetCurrentProcess(), _TOKEN_QUERY, ctypes.byref(token)))
        try:
            # Aligned for the pointer that TOKEN_USER begins with.
            buffer, size = (ctypes.c_void_p * 32)(), wintypes.DWORD()
            _check(_security.GetTokenInformation(token, _TOKEN_USER, buffer, ctypes.sizeof(buffer), ctypes.byref(size)))
            text = wintypes.LPWSTR()
            _check(_security.ConvertSidToStringSidW(ctypes.c_void_p(buffer[0]), ctypes.byref(text)))
            try:
                return str(text.value)
            finally:
                _kernel.LocalFree(text)
        finally:
            _kernel.CloseHandle(token)

    def _create_for_me(path: Path) -> None:
        descriptor = ctypes.c_void_p()
        # P: nothing is taken over from the folder, whose files others may be allowed to read.
        rule = f"D:P(A;;FA;;;{_my_sid()})"
        _check(_security.ConvertStringSecurityDescriptorToSecurityDescriptorW(rule, 1, ctypes.byref(descriptor), None))
        try:
            attributes = _Attributes(ctypes.sizeof(_Attributes), descriptor, False)
            handle = _kernel.CreateFileW(
                str(path), _GENERIC_WRITE, 0, ctypes.byref(attributes), _CREATE_NEW, _NORMAL, None
            )
            _check(handle != wintypes.HANDLE(-1).value)
            _kernel.CloseHandle(wintypes.HANDLE(handle))
        finally:
            _kernel.LocalFree(descriptor)

    def _rules(path: Path) -> str:
        """The file's access list as SDDL text."""
        size = wintypes.DWORD()
        _security.GetFileSecurityW(str(path), _DACL, None, 0, ctypes.byref(size))
        buffer = ctypes.create_string_buffer(max(size.value, 1))
        _check(_security.GetFileSecurityW(str(path), _DACL, buffer, size, ctypes.byref(size)))
        text = wintypes.LPWSTR()
        _check(
            _security.ConvertSecurityDescriptorToStringSecurityDescriptorW(buffer, 1, _DACL, ctypes.byref(text), None)
        )
        try:
            return str(text.value)
        finally:
            _kernel.LocalFree(text)

    def is_private(path: Path) -> bool:
        """Nobody but this user, the system and its administrators may read it. Raises OSError."""
        allowed = {_my_sid(), "SY", "BA", "LA"}
        rules = _rules(path)
        # No list at all ("D:NO_ACCESS_CONTROL" or nothing) lets everybody in.
        return "(" in rules and all(who in allowed for who in re.findall(r"\((?:A|XA|OA);[^)]*;([^;)]+)\)", rules))

else:

    def _create_for_me(path: Path) -> None:
        os.close(os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600))

    def is_private(path: Path) -> bool:
        """Nobody but this user may read it. Raises OSError."""
        return path.stat().st_mode & 0o077 == 0


def write_private(path: Path, text: str, *, newline: str = "\n") -> None:
    """Replaces the file as a whole. What is written is never readable for others, not even for a moment."""
    path.parent.mkdir(parents=True, exist_ok=True)
    new = path.with_name(f"{path.name}.{os.getpid()}.tmp")
    new.unlink(missing_ok=True)
    try:
        _create_for_me(new)
        new.write_text(text, encoding="utf-8", newline=newline)
        new.replace(path)
    finally:
        new.unlink(missing_ok=True)
