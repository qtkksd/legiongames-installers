$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'LegionGamesSetup'
$outDir = Join-Path (Split-Path -Parent $root) 'artifacts\windows'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$outExe = Join-Path $outDir 'LegionGames-Setup.exe'

$csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

$files = @(
    (Join-Path $src 'Program.cs'),
    (Join-Path $src 'MainForm.cs'),
    (Join-Path $src 'InstallerEngine.cs'),
    (Join-Path $src 'PublicKeys.cs')
)
$argsList = @(
    '/nologo',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    "/out:$outExe",
    "/win32manifest:$(Join-Path $src 'app.manifest')",
    '/r:System.dll',
    '/r:System.Core.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    '/r:System.Web.Extensions.dll'
) + $files

& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "csc failed with exit code $LASTEXITCODE"
}
if (-not (Test-Path $outExe)) {
    throw "installer output missing: $outExe"
}
Get-FileHash -Algorithm SHA256 $outExe
Get-Item $outExe | Select-Object FullName, Length, LastWriteTime
