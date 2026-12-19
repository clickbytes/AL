"""One definition of the compiler inputs used for both publication and runtime reuse."""
import hashlib
import json

from .projects import GUI, HOST


VERSION = "0.2.0"
RID = "win-x64"


def properties(app, version, core, *, uncapped=False, fixture_variant=None):
    options = dict(PublishAot="true", IlcTreatWarningsAsErrors="true", TreatWarningsAsErrors="true",
                   CorePath=str(core), Version=version)
    if app in (GUI, HOST):
        options["RestoreLockedMode"] = "true"
    if uncapped:
        options["ALMeasureUncapped"] = "true"
    if fixture_variant:
        options["ALFixtureVariant"] = fixture_variant
    return [f"-p:{key}={value}" for key, value in options.items()]


def host_contract():
    # Physical stage paths and console/log options do not affect the session protocol.
    # The actual core DLL, SDK, NuGet graph and shared files are pinned separately.
    values = [RID, properties(HOST, VERSION, "<core>")]
    return hashlib.sha256(json.dumps(values).encode()).hexdigest()
