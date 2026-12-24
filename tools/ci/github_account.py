"""Run one `gh` command that writes to the repository as its owner, and leave the active account as it was.

The owner has to be signed in to `gh` on this machine. `gh` holds the logins; no token is read here.
"""
import json


def accounts(run):
    """Return whether each account of `gh` on github.com is the active one."""
    done = run(["gh", "auth", "status", "--hostname", "github.com", "--json", "hosts"])
    try:
        return {each["login"]: each["active"] for each in json.loads(done.output)["hosts"]["github.com"]}
    except (ValueError, KeyError, TypeError):
        return {}


def switch(login, run):
    return not run(["gh", "auth", "switch", "--hostname", "github.com", "--user", login]).code


def write(slug, arguments, run):
    known = accounts(run)
    owner = next((login for login in known if login.lower() == slug.split("/")[0].lower()), None)
    active = next((login for login, chosen in known.items() if chosen), None)
    if owner is None or active in (None, owner):
        return run(arguments)
    try:
        # When the switch fails, the command runs as the active account, and its own error says what is missing.
        switch(owner, run)
        return run(arguments)
    finally:
        if not switch(active, run):
            print("The account that was active in gh before could not be restored. Use gh auth switch.")
