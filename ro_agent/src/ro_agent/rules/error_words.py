"""What went wrong with a file, a connection or the program itself, in words for the player. Python and Windows tell it
in English, or in whatever language the computer has."""

from __future__ import annotations

import errno
import json
import re
import sqlite3
from pathlib import Path
from typing import Final

#: By the number of an ``OSError``.
_SYSTEM: Final[dict[int, str]] = {
    errno.ENOENT: "找不到檔案或資料夾",
    errno.EACCES: "沒有權限，或檔案正被別的程式使用",
    errno.EPERM: "沒有權限",
    errno.EEXIST: "已經有同名的檔案",
    errno.EISDIR: "那是資料夾，不是檔案",
    errno.ENOTDIR: "路徑中間有一段不是資料夾",
    errno.ENOTEMPTY: "資料夾裡還有東西",
    errno.EINVAL: "名稱或內容不能用",
    errno.ENAMETOOLONG: "檔名或路徑太長",
    errno.ENOSPC: "磁碟空間不足",
    errno.EROFS: "這個磁碟只能讀取",
    errno.EIO: "磁碟讀寫失敗",
    errno.EMFILE: "開著的檔案太多",
    errno.ENOEXEC: "不是可以執行的程式",
    errno.ECONNREFUSED: "對方沒有接受連線",
    errno.ECONNRESET: "連線被切斷",
    errno.ECONNABORTED: "連線被切斷",
    errno.EPIPE: "連線已經關閉",
    errno.ETIMEDOUT: "等太久沒有回應",
    errno.EADDRINUSE: "連接埠已經有人用了",
    errno.EHOSTUNREACH: "連不到那台電腦",
    errno.ENETUNREACH: "網路不通",
}
#: The numbers of Windows for the same things, where Python leaves them as they are.
_WINDOWS: Final[dict[int, str]] = {
    32: "檔案正被別的程式使用",
    33: "檔案正被別的程式使用",
    193: "不是可以執行的程式",
    225: "被防毒軟體擋下來了",
    740: "需要系統管理員權限",
    1225: "對方沒有接受連線",
    11001: "找不到那個網址",
}
_KINDS: Final[tuple[tuple[type[BaseException], str], ...]] = (
    (TimeoutError, "等太久沒有回應"),
    (ConnectionError, "連線被切斷"),
    (UnicodeError, "不是 UTF-8 文字"),
    (json.JSONDecodeError, "內容不完整或格式不對"),
    (sqlite3.DatabaseError, "資料庫讀寫失敗"),
    (MemoryError, "記憶體不足"),
    (RecursionError, "內容的層次太深"),
)
_CJK = re.compile(r"[㐀-鿿]")


def error_text(error: BaseException) -> str:
    """Our own have their text in Chinese already."""
    if isinstance(error, OSError):
        known = _WINDOWS.get(getattr(error, "winerror", None) or 0) or _SYSTEM.get(error.errno or 0)
        if known is not None:
            return known
    if _CJK.search(text := str(error)):
        return text
    if isinstance(error, sqlite3.DatabaseError) and "disk is full" in text:
        return _SYSTEM[errno.ENOSPC]
    if (kind := next((words for kind, words in _KINDS if isinstance(error, kind)), None)) is not None:
        return kind
    if isinstance(error, OSError):
        return f"系統拒絕了，代號 {error.errno}" if error.errno else "系統拒絕了"
    return fault_text(error)


def fault_text(error: BaseException) -> str:
    """Of a fault in the program: what kind it is and where. Whoever reports it needs that, and there is nothing that a
    player could do with more. Not its own text, which is English and may hold what was sent."""
    frame, where = error.__traceback__, ""
    while frame is not None:
        path = Path(frame.tb_frame.f_code.co_filename)
        if "ro_agent" in path.parts:
            where = f"，{path.name} 第 {frame.tb_lineno} 行"
        frame = frame.tb_next
    return f"程式內部的錯誤（{type(error).__name__}{where}）"
