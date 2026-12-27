<#
  Erstellt die Paketbeschreibung für winget zu einem veröffentlichten Release und prüft sie. Reicht nichts ein.
  Creates and validates the winget manifest for a published release. Does not submit anything.

  ./winget.ps1 -Version 1.2.3
#>
param([Parameter(Mandatory)][version]$Version, [string]$OutDir = "$PSScriptRoot/dist/winget")
$ErrorActionPreference = 'Stop'

$id = 'ezlikeasundaymorning.Glut'
$repo = 'https://github.com/ezlikeasundaymorning/glut-screenshot'
$zip = "$repo/releases/download/v$Version/Glut-$Version-win-x64.zip"
$sum = (Invoke-WebRequest "$zip.sha256" -UserAgent 'Glut').Content
if ($sum -is [byte[]]) { $sum = [Text.Encoding]::UTF8.GetString($sum) }
$hash = ($sum -split '\s+')[0].ToUpper()
if ($hash -notmatch '^[0-9A-F]{64}$') { throw 'No valid SHA-256 found for this release' }

$dir = Join-Path $OutDir "$Version"
New-Item -ItemType Directory -Force $dir | Out-Null
function Write-Manifest([string]$suffix, [string]$type, [string]$body) {
    $text = "# yaml-language-server: `$schema=https://aka.ms/winget-manifest.$type.1.28.0.schema.json`n`n" +
        "PackageIdentifier: $id`nPackageVersion: $Version`n$($body.Trim())`nManifestType: $type`nManifestVersion: 1.28.0`n"
    [IO.File]::WriteAllText((Join-Path $dir "$id$suffix.yaml"), $text.Replace("`r`n", "`n"))
}

Write-Manifest '' 'version' 'DefaultLocale: en-US'
Write-Manifest '.installer' 'installer' @"
Platform:
- Windows.Desktop
MinimumOSVersion: 10.0.19041.0
InstallerType: zip
NestedInstallerType: portable
NestedInstallerFiles:
- RelativeFilePath: Glut\Glut.exe
  PortableCommandAlias: glut
- RelativeFilePath: Glut\GlutMcp.exe
  PortableCommandAlias: glutmcp
Installers:
- Architecture: x64
  InstallerUrl: $zip
  InstallerSha256: $hash
"@
Write-Manifest '.locale.en-US' 'defaultLocale' @"
PackageLocale: en-US
Publisher: Alexander Janetzke
PublisherUrl: https://github.com/ezlikeasundaymorning
PublisherSupportUrl: $repo/issues
PackageName: Glut
PackageUrl: $repo
License: MIT
LicenseUrl: $repo/blob/main/LICENSE
ShortDescription: Screenshot app that sends captures straight to your AI chat, with offline redaction of sensitive data.
Tags:
- ai
- mcp
- ocr
- redaction
- screenshot
ReleaseNotesUrl: $repo/releases/tag/v$Version
"@
Write-Manifest '.locale.de-DE' 'locale' @"
PackageLocale: de-DE
ShortDescription: Screenshot-App, die Aufnahmen direkt an deinen KI-Chat sendet und sensible Daten vorher offline schwärzt.
"@

winget validate --manifest $dir | Out-Host
if ($LASTEXITCODE) { throw 'Manifest is not valid' }
"OK  $dir"
