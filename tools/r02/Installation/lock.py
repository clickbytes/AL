"""The one lock of the runtime folder. Whoever adds, registers or removes an installed host holds it."""
from contextlib import contextmanager

from Release.cleanup import is_redirected


def plain(path):
    if is_redirected(path):
        raise ValueError(f"unexpected redirected runtime file: {path.name}")
    return path


@contextmanager
def installation_lock(root):
    import msvcrt
    root.mkdir(exist_ok=True, parents=True)
    with plain(root / ".install.lock").open("a+b") as lock:
        lock.seek(0)
        msvcrt.locking(lock.fileno(), msvcrt.LK_LOCK, 1)
        try:
            yield
        finally:
            lock.seek(0)
            msvcrt.locking(lock.fileno(), msvcrt.LK_UNLCK, 1)
