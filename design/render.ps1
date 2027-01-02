# Draws mod\About\Preview.png and ModIcon.png, and the storytellers that run in the Story tab, with the Edge that comes with Windows.
# The title is the mod's name in About.xml, up to a colon. ./design/render.ps1 -Title "Another name" tries a different one.
param([string]$Title = ([xml](Get-Content "$PSScriptRoot\..\mod\About\About.xml" -Raw -Encoding utf8)).ModMetaData.name.Split(':')[0])
$ErrorActionPreference = 'Stop'
$edge = (Get-Item "${env:ProgramFiles(x86)}\Microsoft\Edge*\*\msedge.exe")[-1].FullName
$mod = (Resolve-Path "$PSScriptRoot\..\mod").Path
$running = 'Storyteller', 'Martha', 'Selma', 'Jasper', 'Viktor', 'Drusilla' | ForEach-Object { , @('running.html', "Textures\Unwritten\$($_)Running.png", '1024,96', $_) }
foreach ($picture in @(@('preview.html', 'About\Preview.png', '640,360', $Title), @('icon.svg', 'About\ModIcon.png', '64,64', $Title)) + $running) {
    $png = "$mod\$($picture[1])"
    Remove-Item $png -ErrorAction SilentlyContinue
    $url = ([Uri]"$PSScriptRoot\$($picture[0])").AbsoluteUri + '#' + [Uri]::EscapeDataString($picture[3])
    Start-Process $edge -Wait -ArgumentList '--headless=new', '--disable-gpu', '--hide-scrollbars', '--allow-file-access-from-files', '--default-background-color=00000000', "--window-size=$($picture[2])", '--virtual-time-budget=3000', "`"--screenshot=$png`"", "`"$url`""
    if (-not (Test-Path $png)) { throw "Edge did not draw $($picture[1])" }
    if ((Get-Item $png).Length -ge 1MB) { throw "$($picture[1]) is too large for the Workshop" }
}
