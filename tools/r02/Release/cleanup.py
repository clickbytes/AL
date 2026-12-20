"""Remove build directories without following links out of the tree."""
import os
from pathlib import Path
import shutil
import stat
import sys
import time

REPARSE_POINT = getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 0)


def is_redirected(path):
    """True for symbolic links and NTFS junctions, which must never be traversed."""
    try:
        info = path.lstat()
    except OSError:
        return False
    return path.is_symlink() or bool(getattr(info, "st_file_attributes", 0) & REPARSE_POINT)


def _clear_read_only(function, target, *_):
    os.chmod(target, stat.S_IWRITE)
    function(target)


def _rmtree(path):
    if sys.version_info >= (3, 12):
        shutil.rmtree(path, onexc=_clear_read_only)
    else:
        shutil.rmtree(path, onerror=_clear_read_only)


def remove_tree(path, *, attempts=3, pause=0.25):
    """Delete a directory. A link is removed itself and its target is left alone.

    Anti-virus and indexing services may hold a file briefly, so retry before giving up.
    Returns True when the path no longer exists.
    """
    path = Path(path)
    for attempt in range(attempts):
        try:
            if is_redirected(path):
                os.rmdir(path) if path.is_dir() else path.unlink()
            elif path.exists():
                _rmtree(path)
            return not path.exists()
        except OSError:
            if attempt + 1 == attempts:
                return False
            time.sleep(pause)
    return False
