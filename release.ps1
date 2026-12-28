# Makes the downloads for one version, each to unpack into RimWorld's Mods folder: the mod, and its add-on for custom events. They go to the folder release.
# Builds what is committed in an empty folder of its own, so nothing old or unfinished gets in. Stops if a build or a check fails.
#   ./release.ps1           from the present commit. Uploads nothing
#   ./release.ps1 -Publish  from the newest main, and puts them on GitHub as release v<version>
param([switch]$Publish)
$ErrorActionPreference = 'Stop'
function Assert-Success($what) { if ($LASTEXITCODE) { throw "$what failed, so there is no release." } }

$work = Join-Path ([IO.Path]::GetFullPath($env:TEMP)) 'unwritten-release'
$out = "$PSScriptRoot\release"
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
git -C $PSScriptRoot worktree prune; Assert-Success 'Removing the last build'
if ($Publish) { git -C $PSScriptRoot fetch --quiet origin main; Assert-Success 'Getting the newest main' }
$commit = git -C $PSScriptRoot rev-parse $(if ($Publish) { 'origin/main' } else { 'HEAD' })
git -C $PSScriptRoot worktree add --quiet --detach $work $commit; Assert-Success 'The checkout'
try {
    $version = ([xml](Get-Content "$work\mod\About\About.xml" -Raw -Encoding utf8)).ModMetaData.modVersion
    if ($Publish) {
        $taken = git -C $PSScriptRoot ls-remote --tags origin "v$version"; Assert-Success 'Looking for older releases'
        if ($taken) { throw "Version $version is released already. Raise modVersion in both About.xml files first." }
    }

    dotnet build "$work\custom-events\compiler" -c Release -nologo -v quiet; Assert-Success 'The build of the compiler'
    dotnet build "$work\custom-events\src" -c Release -nologo -v quiet; Assert-Success 'The build of the mods'
    dotnet run -c Release --project "$work\tests"; Assert-Success 'A check'
    $libraries = (Get-ChildItem "$work\mod", "$work\custom-events\mod" -Recurse -Filter *.dll | Sort-Object Name | ForEach-Object Name) -join ', '
    # The files of the game and of Harmony may not be published.
    if ($libraries -ne 'Microsoft.CodeAnalysis.CSharp.dll, Microsoft.CodeAnalysis.dll, Unwritten.Compiler.dll, Unwritten.CustomEvents.dll, Unwritten.dll') { throw "These are not the libraries that belong in the downloads: $libraries" }

    Move-Item "$work\mod" "$work\Unwritten"
    Move-Item "$work\custom-events\mod" "$work\UnwrittenCustomEvents"
    New-Item -ItemType Directory -Force $out | Out-Null
    $zips = foreach ($folder in 'Unwritten', 'UnwrittenCustomEvents') {
        $zip = "$out\$folder-$version.zip"
        Remove-Item $zip -ErrorAction SilentlyContinue
        # Not Compress-Archive: Windows PowerShell's writes backslashes, which Linux and Mac don't take for folders.
        & "$env:SystemRoot\System32\tar.exe" -a -cf $zip -C $work $folder; Assert-Success "Packing $folder"
        $zip
    }
    Write-Host "Made from commit $($commit.Substring(0, 7)):`n$($zips -join "`n")"
}
finally { git -C $PSScriptRoot worktree remove --force $work }

if ($Publish) {
    $notes = "Take ``Unwritten-$version.zip``, not the source code. [How to install it, or go back to it from a newer version](https://github.com/Sy101/unwritten#go-back-to-an-older-version)."
    gh release create "v$version" $zips --repo Sy101/unwritten --target $commit --title "Unwritten $version" --notes $notes --generate-notes
    Assert-Success 'The upload'
}
