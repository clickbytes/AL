"""One definition of the compiler inputs used for both publication and runtime reuse."""
import hashlib
import json

from .projects import GUI, HOST


# The one version of AL. The programs, the package and the release take it from here.
VERSION = "0.1.0-preview.2"
RID = "win-x64"


def properties(app, version, core, *, fixture_variant=None):
    options = dict(PublishAot="true", IlcTreatWarningsAsErrors="true", TreatWarningsAsErrors="true",
                   CorePath=str(core), Version=version)
    if app in (GUI, HOST):
        options["RestoreLockedMode"] = "true"
    if fixture_variant:
        options["ALFixtureVariant"] = fixture_variant
    return [f"-p:{key}={value}" for key, value in options.items()]


def host_contract():
    # Physical stage paths and console/log options do not affect the session protocol.
    # The actual core DLL, SDK, NuGet graph and shared files are pinned separately.
    # A new version alone does not replace a host that has running terminals.
    values = [RID, properties(HOST, "<version>", "<core>")]
    return hashlib.sha256(json.dumps(values).encode()).hexdigest()
