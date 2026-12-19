"""Prepare an independent R01 experiment from the local AL working tree."""
from pathlib import Path
import shutil
import sys

root = Path(__file__).resolve().parents[3]
out = Path(sys.argv[1]).resolve()
out.mkdir(parents=True, exist_ok=False)

for name in ("src/AL.Contracts", "src/AL.Runtime", "tests/Unit/AL.Composition.Tests",
             "tests/Unit/AL.Runtime.Tests", "tests/PublishedAot", "tools/r01"):
    shutil.copytree(root / name, out / name, ignore=shutil.ignore_patterns("bin", "obj", "__pycache__"))
integration = out / "tests/Integration"
integration.mkdir()
for file in (root / "tests/Integration").glob("*.py"):
    shutil.copyfile(file, integration / file.name)

core = out / "src/AL.Modules.Core"
(out / "src/AL.Runtime/Composition").rename(core)
(core / "AL.Modules.Core.csproj").write_text("""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <IsAotCompatible>true</IsAotCompatible>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
    <InternalsVisibleTo Include="AL.Runtime" />
    <InternalsVisibleTo Include="AL.Runtime.Tests" />
    <InternalsVisibleTo Include="AL.Composition.Tests" />
  </ItemGroup>
</Project>
""", encoding="utf-8")


def replace(file, old, new):
    path = out / file
    data = path.read_text(encoding="utf-8")
    if data.count(old) != 1:
        raise ValueError(f"Check source version of {file}")
    path.write_text(data.replace(old, new), encoding="utf-8")


replace("src/AL.Runtime/AL.Runtime.csproj", "../AL.Resources/AL.Resources.csproj",
        "../AL.Modules.Core/AL.Modules.Core.csproj")
replace("tests/Unit/AL.Composition.Tests/AL.Composition.Tests.csproj",
        '<Compile Include="../../../src/AL.Runtime/Composition/*.cs" Link="Composition/%(Filename)%(Extension)" />',
        '<ProjectReference Include="../../../src/AL.Modules.Core/AL.Modules.Core.csproj" />')
replace("tests/PublishedAot/verify_runtime.py", 'ROOT/"src/AL.Contracts",',
        'ROOT/"src/AL.Contracts",ROOT/"src/AL.Modules.Core",')
print(out)
