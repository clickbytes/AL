"""Remove an installed host as a whole: rename it to a name no reader accepts, then delete it."""
import uuid

from Release.cleanup import remove_tree
from .lock import installation_lock

REMOVED = ".removed-"


def set_aside(directory, running):
    """Rename a host that no process runs from. Returns its new folder, or None when it stays where it is.

    The caller holds the installation lock. Windows renames a folder although a program runs from it, so the processes
    are listed before the rename, and again for a program that started in between.
    """
    if running.fresh().using(directory):
        return None
    gone = directory.with_name(REMOVED + uuid.uuid4().hex)
    try:
        directory.rename(gone)
    except OSError:
        return None
    kept = True
    try:
        late = running.fresh()
        kept = late.using(directory) or late.using(gone)
    finally:
        if kept:
            gone.rename(directory)
    return None if kept else gone


def uninstall(directory, running, unused):
    """Remove one host under the installation lock. `unused` is asked again there. Returns True when it is gone."""
    with installation_lock(directory.parent):
        gone = set_aside(directory, running) if unused(directory) else None
        # A rest that cannot be deleted now keeps its new name, and the next cleanup removes it.
        return gone is not None and remove_tree(gone)


def remove_rest(directory, running):
    """Delete what an interrupted removal left. Under the lock, because `set_aside` may still rename it back."""
    with installation_lock(directory.parent):
        if not directory.exists():
            return True
        return not running.fresh().using(directory) and remove_tree(directory)
