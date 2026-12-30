<#
  Baut Glut wie im Download, führt den Selbsttest aus und packt die ZIP. Läuft lokal und auf GitHub.
  Builds Glut as distributed, runs the self-test and creates the ZIP. Used locally and on GitHub.
#>
param([string]$OutDir = "$PSScriptRoot/dist")
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'Please run this script with PowerShell 7 (pwsh).' }

$version = ([xml](Get-Content "$PSScriptRoot/Directory.Build.props")).Project.PropertyGroup.Version
$OutDir = (New-Item -ItemType Directory -Force $OutDir).FullName
$app = Join-Path $OutDir 'Glut'
if (Test-Path $app) { Remove-Item $app -Recurse -Force }
New-Item -ItemType Directory $app | Out-Null

@('Glut.csproj', 'mcp/GlutMcp.csproj') | ForEach-Object -Parallel {
    $log = dotnet publish "$using:PSScriptRoot/$_" -c Release -r win-x64 --self-contained true -o "$using:app" `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none 2>&1
    if ($LASTEXITCODE) { $log | Out-Host; throw "Build failed: $_" }
}
Copy-Item "$PSScriptRoot/LICENSE", "$PSScriptRoot/README.md", "$PSScriptRoot/README.de.md", "$PSScriptRoot/CHANGELOG.md" $app
Copy-Item "$PSScriptRoot/licenses" $app -Recurse
foreach ($exe in 'Glut.exe', 'GlutMcp.exe') {
    if (-not (Test-Path "$app/$exe")) { throw "$exe was not built" }
    $v = (Get-Item "$app/$exe").VersionInfo.ProductVersion
    if ($v -notlike "$version*") { throw "$exe has version $v instead of $version" }
}

# Selbsttest / self-test
$test = Join-Path $OutDir 'selftest'
$p = Start-Process "$app/Glut.exe" -ArgumentList '--selftest', "`"$test`"" -PassThru
if (-not $p.WaitForExit(120000)) { $p.Kill(); throw 'Self-test timed out' }
Get-Content "$test/bericht.txt" -Encoding utf8 | Out-Host
if ($p.ExitCode -ne 0) { throw 'Self-test failed' }

# MCP-Server
$ask = '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2024-11-05","capabilities":{},"clientInfo":{"name":"build","version":"1"}}}'
$info = ($ask | & "$app/GlutMcp.exe" | ConvertFrom-Json).result.serverInfo
if ($info.version -ne $version) { throw "MCP server reports version $($info.version) instead of $version" }
# Ungültige Anfragen dürfen den Server nicht beenden / invalid requests must not stop the server
$replies = @('[]', '5', '{"id":1,"method":7}', '{"jsonrpc":"2.0","id":2,"method":"ping"}' | & "$app/GlutMcp.exe" | ConvertFrom-Json)
if ($replies.Count -ne 3 -or $replies[-1].id -ne 2) { throw 'MCP server did not survive invalid requests' }

$zip = Join-Path $OutDir "Glut-$version-win-x64.zip"
Compress-Archive -Path $app -DestinationPath $zip -Force
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
Set-Content "$zip.sha256" "$hash  $(Split-Path $zip -Leaf)"
"OK  $zip  ($([math]::Round((Get-Item $zip).Length / 1MB, 1)) MB, SHA-256 $hash)"
