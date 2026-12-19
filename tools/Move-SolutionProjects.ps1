#requires -Version 7.4
<#
.SYNOPSIS
Preview the AL project folder migration. Pass -Apply to move directories.
.DESCRIPTION
Run with builds stopped. AL.slnx provides logical folders and the CSV confirms
each destination. Move whole project folders with local additions and already
refactored feature folders. Never merge existing destinations.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Root, [switch]$Apply)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$rootItem = Get-Item -LiteralPath $Root -Force
if ($rootItem -isnot [IO.DirectoryInfo] -or !$rootItem.Parent) { throw 'Expected an AL checkout or private copy.' }
$base = $rootItem.FullName
$utf8 = [Text.UTF8Encoding]::new($false, $true)
$moves = [ordered]@{}
$edits = [Collections.Generic.List[object]]::new()

function Get-CheckedPath([string]$Relative) {
    if (!$Relative -or [IO.Path]::IsPathRooted($Relative) -or $Relative -match '[:*?]|(^|[/\\])\.\.?([/\\]|$)') {
        throw "Unsafe relative path: $Relative"
    }
    $absolute = [IO.Path]::GetFullPath($Relative, $base)
    if (!$absolute.StartsWith($base + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Outside checkout: $absolute"
    }
    for ($cursor = $absolute; $cursor; $cursor = [IO.Path]::GetDirectoryName($cursor)) {
        $item = Get-Item -LiteralPath $cursor -Force -ErrorAction SilentlyContinue
        if ($item -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Redirected path: $cursor"
        }
    }
    return $absolute
}

function Get-MappedPath([string]$Relative) {
    foreach ($old in $moves.Keys) {
        if ($Relative -ceq $old -or $Relative.StartsWith("$old/", [StringComparison]::Ordinal)) {
            return $moves[$old] + $Relative.Substring($old.Length)
        }
    }
    return $Relative
}

function Read-Source([string]$Relative) {
    return $utf8.GetString([IO.File]::ReadAllBytes((Get-CheckedPath $Relative)))
}

function Add-Edit([string]$Relative, [string]$Before, [string]$After) {
    if ($Before -cne $After) {
        $edits.Add([pscustomobject]@{ File = Get-MappedPath $Relative; Before = $Before; After = $After })
    }
}

function Update-Project([string]$Project) {
    $oldDir = [IO.Path]::GetDirectoryName((Get-CheckedPath $Project))
    $newDir = [IO.Path]::GetDirectoryName((Get-CheckedPath (Get-MappedPath $Project)))
    $text = Read-Source $Project
    $next = $text
    $xml = [xml]$text.TrimStart([char]0xfeff)
    foreach ($element in $xml.SelectNodes('//*[@Include or @Update]')) {
        if ($element.LocalName -notin 'ProjectReference','Compile','None','Content','EmbeddedResource','AdditionalFiles') { continue }
        $attribute = if ($element.HasAttribute('Include')) { 'Include' } else { 'Update' }
        $include = $element.GetAttribute($attribute)
        # Keep external properties and virtual Link names untouched.
        if ($include.StartsWith('$(')) { continue }
        if ([IO.Path]::IsPathRooted($include) -or $include -match '[$*?;]') { throw "Unsupported item in $Project : $include" }
        $oldTarget = [IO.Path]::GetFullPath($include.Replace('\','/'), $oldDir)
        $relative = [IO.Path]::GetRelativePath($base, $oldTarget).Replace('\','/')
        if (![IO.File]::Exists((Get-CheckedPath $relative))) { throw "Missing item in $Project : $relative" }
        $newTarget = Get-CheckedPath (Get-MappedPath $relative)
        $replacement = [IO.Path]::GetRelativePath($newDir, $newTarget).Replace('\','/')
        if ($replacement -ceq $include) { continue }
        $original = '{0}="{1}"' -f $attribute,$include
        if (!$text.Contains($original)) { throw "Unsupported XML formatting in $Project : $original" }
        $next = $next.Replace($original, ('{0}="{1}"' -f $attribute,$replacement))
    }
    Add-Edit $Project $text $next
}

function Move-CheckedProject([string]$From, [string]$To) {
    $source = Get-CheckedPath $From
    $target = Get-CheckedPath $To
    if (![IO.Directory]::Exists($source) -or (Test-Path -LiteralPath $target)) {
        throw "Missing source or occupied destination: $source -> $target"
    }
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
    Move-Item -LiteralPath $source -Destination $target -ErrorAction Stop
}

function Write-CheckedFile([string]$Name, [string]$Expected, [string]$Replacement) {
    $path = Get-CheckedPath $Name
    $stream = [IO.File]::Open($path, 'Open', 'ReadWrite', 'None')
    try {
        $bytes = [byte[]]::new($stream.Length)
        $stream.ReadExactly($bytes)
        if (!$utf8.GetString($bytes).Equals($Expected, [StringComparison]::Ordinal)) {
            throw "File changed during migration: $path"
        }
        try {
            $stream.Position = 0
            $stream.Write($utf8.GetBytes($Replacement))
            $stream.SetLength($stream.Position)
            $stream.Flush()
        } catch {
            $stream.Position = 0
            $stream.Write($bytes)
            $stream.SetLength($bytes.Length)
            throw
        }
    } finally { $stream.Dispose() }
}

# Build and validate every destination before changing anything.
$solutionText = Read-Source 'AL.slnx'
$solution = [xml]$solutionText.TrimStart([char]0xfeff)
$projects = @($solution.SelectNodes('/Solution/Folder/Project'))
$destinations = @{}
foreach ($row in (Import-Csv -LiteralPath (Get-CheckedPath 'docs/plans/REPO-TREE-MAP.csv'))) {
    if ($row.docelowa_sciezka -notlike '*.csproj') { continue }
    $id = [IO.Path]::GetFileNameWithoutExtension($row.docelowa_sciezka)
    $destinations.Add($id, $row)
}
$byId = @{}
foreach ($project in $projects) {
    $path = $project.GetAttribute('Path').Replace('\','/')
    $id = [IO.Path]::GetFileNameWithoutExtension($path)
    $logical = $project.ParentNode.GetAttribute('Name').Trim('/')
    $old = [IO.Path]::GetDirectoryName($path).Replace('\','/')
    $new = "$logical/$id"
    $row = $destinations[$id]
    if (!$row -or $path -cne "$old/$id.csproj" -or [IO.Path]::GetFileName($old) -cne $id -or
        $logical -cnotmatch '^(src/|tests/(Integration|Unit)/)[A-Za-z]+$' -or
        $row.docelowa_sciezka -cne "$new/$id.csproj" -or
        ($old -cne $new -and $path -cne $row.obecna_sciezka) -or ![IO.File]::Exists((Get-CheckedPath $path))) {
        throw "Unexpected solution project or mapping: $path"
    }
    $byId.Add($id, $old)
    if ($old -ceq $new) { continue }
    if (Test-Path -LiteralPath (Get-CheckedPath $new)) { throw "Destination already exists: $new" }
    $moves.Add($old, $new)
}
if (@($byId.Values -like 'src/*').Count -ne 14 -or @($byId.Values -like 'tests/*').Count -ne 21 -or
    $byId.Count -ne $destinations.Count) { throw 'Expected all 14 production and 21 test projects.' }
if (!$moves.Count) { Write-Output 'All 35 projects are already in their logical folders.'; return }

foreach ($project in $projects) { Update-Project $project.GetAttribute('Path') }
$map = 'tools/r02/Release/projects.json'
$mapText = Read-Source $map
foreach ($item in ($mapText | ConvertFrom-Json).projects) {
    if ($item.path -cne $byId[$item.id]) { throw "Inconsistent R02 mapping for $($item.id)" }
}

# Limit textual edits to current consumers. Archived evidence, the source CSV,
# historical R01/R02 replays and nested repositories retain original paths.
$paths = @('AL.slnx', $map, 'README.md', 'CLONING.md', 'docs/ROADMAP.md', 'docs/VALIDATION.md',
    'tools/r02/check_scope.py', 'tools/r02/test_release_sources.py')
$pattern = '(?<![\w.-])(?:' + (($moves.Keys | ForEach-Object { [regex]::Escape($_) }) -join '|') + ')(?=/|[^\w.-]|$)'
foreach ($file in $paths) {
    $text = switch ($file) {
        'AL.slnx' { $solutionText }
        $map { $mapText }
        default { Read-Source $file }
    }
    $next = [regex]::Replace($text, $pattern, { param($match) $moves[$match.Value] })
    if ($file -eq 'tools/r02/test_release_sources.py') {
        # Keep the hypothetical relocation distinct from the real host location.
        $next = $next.Replace('path=f"src/Apps/{host.id}"', 'path=f"src/Relocated/{host.id}"')
    }
    Add-Edit $file $text $next
}
$desktop = $byId['AL.Desktop']
if ($moves.Contains($desktop)) {
    $text = Read-Source "$desktop/README.md"
    Add-Edit "$desktop/README.md" $text $text.Replace('](../../', '](../../../')
}

foreach ($old in $moves.Keys) { Write-Output "$old -> $($moves[$old])" }
Write-Output "$($moves.Count) directories, $($edits.Count) files to update."
if (!$Apply) { Write-Output 'Preview only. Use -Apply to move the projects.'; return }

$completedMoves = [Collections.Generic.Stack[string]]::new()
$completedEdits = [Collections.Generic.Stack[object]]::new()
try {
    foreach ($old in $moves.Keys) {
        Move-CheckedProject $old $moves[$old]
        $completedMoves.Push($old)
    }
    foreach ($edit in $edits) {
        Write-CheckedFile $edit.File $edit.Before $edit.After
        $completedEdits.Push($edit)
    }
} catch {
    $problem = $_
    while ($completedEdits.Count) {
        $edit = $completedEdits.Pop()
        try { Write-CheckedFile $edit.File $edit.After $edit.Before } catch { Write-Warning $_ }
    }
    while ($completedMoves.Count) {
        $old = $completedMoves.Pop()
        try { Move-CheckedProject $moves[$old] $old } catch { Write-Warning $_ }
    }
    throw $problem
}
Write-Output 'Migration complete.'
