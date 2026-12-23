#requires -Version 7.4
<#
.SYNOPSIS
Build and verify the Windows release package from a committed game/ tree. No publication.
.DESCRIPTION
Requires the session SDK on PATH and a populated package cache. Leaves the source snapshot,
test runner and synthetic renders in a separate verification folder. Never reuses output.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{40}$')][string]$Revision,
    [string]$PackageSource = (Join-Path $env:USERPROFILE '.nuget\packages')
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$out = [IO.Path]::GetFullPath($OutputDirectory)
$cache = (Resolve-Path -LiteralPath $PackageSource).Path
$short = $Revision.Substring(0,7)
$stage = Join-Path $out "verify-$short"
# Name the package after the version recorded in the committed project file.
$project = [xml](git -C $repo show "${Revision}:game/src/GameTierList.Desktop/GameTierList.Desktop.csproj" | Out-String)
$name = "GameTierList-$($project.SelectSingleNode('//Version').InnerText)-win-x64"
$build = Join-Path $out $name
$archive = "$build.zip"
$runner = Join-Path $stage 'runtime-tests'
foreach ($path in @($stage, $build, $archive, "$archive.sha256")) {
    if (Test-Path -LiteralPath $path) { throw "Use a fresh destination. Already exists $path" }
}
New-Item -ItemType Directory -Path $stage | Out-Null
git -C $repo archive --format=zip -o "$stage\source.zip" $Revision -- game
[IO.Compression.ZipFile]::ExtractToDirectory("$stage\source.zip", $stage)
$source = Join-Path $stage 'game'
& "$source\tools\release\Build-Release.ps1" -OutputDirectory $out -Revision $Revision -PackageSource $cache

$version = (Select-Xml -Path "$source\src\GameTierList.Desktop\GameTierList.Desktop.csproj" -XPath '//Version').Node.InnerText
$stamp = (Get-Item -LiteralPath "$build\GameTierList.exe").VersionInfo.ProductVersion
if ($stamp -cne "$version+$Revision") { throw "Unexpected version $stamp" }
foreach ($doc in @('LICENSE', 'THIRD_PARTY_NOTICES.md', 'README.md')) {
    if ((Get-FileHash -LiteralPath "$build\$doc").Hash -ne (Get-FileHash -LiteralPath "$source\$doc").Hash) {
        throw "Mismatched guide or notice $doc"
    }
}
if (!(Get-ChildItem -LiteralPath "$build\licenses" -Recurse -File)) { throw 'Empty licenses folder' }
$hash = (Get-FileHash -LiteralPath $archive).Hash
if ((Get-Content -LiteralPath "$archive.sha256" -Raw).Trim() -ne "$hash  $name.zip") { throw 'Incorrect ZIP checksum' }
$zip = [IO.Compression.ZipFile]::OpenRead($archive)
try {
    $files = Get-ChildItem -LiteralPath $build -Recurse -File -Force
    if ($files.Count -ne $zip.Entries.Count) { throw 'ZIP entry count mismatch' }
    foreach ($file in $files) {
        $id = [IO.Path]::GetRelativePath($out, $file.FullName).Replace('\','/')
        if ($id -match 'GameTierListData|\.pdb$|WebView2|LiveChart|\.sqlite(?:-wal|-shm|-journal)?$|\.gamerankx?$|\.html?$|\.log$|settings\.json$|CrashWorker|\.Tests\.|\.env$|\.key$') {
            throw "Unexpected packaged file $id"
        }
        $entry = $zip.GetEntry($id)
        if (!$entry -or $entry.Length -ne $file.Length) { throw "Missing or truncated $id" }
        $stream = $entry.Open()
        try {
            if ((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash) {
                throw "ZIP content mismatch $id"
            }
        } finally { $stream.Dispose() }
    }
} finally { $zip.Dispose() }

$previous = $env:GTL_PREVIEW_IMAGES
Push-Location $source
try {
    # RID-specific test restore belongs only to this disposable source copy.
    $tests = 'tests/GameTierList.Desktop.Tests'
    dotnet restore $tests -r win-x64 --source $cache -p:SelfContained=true --force-evaluate -v:q
    dotnet publish $tests -c Release -r win-x64 --self-contained true --no-restore --disable-build-servers -m:1 -o $runner -p:DebugType=None -p:DebugSymbols=false -p:SourceRevisionId=$Revision -v:q
    foreach ($file in (Get-ChildItem -LiteralPath $build -File -Filter '*.dll')) {
        Copy-Item -LiteralPath $file.FullName -Destination $runner
    }
    $env:GTL_PREVIEW_IMAGES = Join-Path $stage 'runtime-render'
    & "$runner\GameTierList.Desktop.Tests.exe"
    "Verified $stamp, $($files.Count) matching files and SHA-256 $hash"
} finally {
    $env:GTL_PREVIEW_IMAGES = $previous
    Pop-Location
}
