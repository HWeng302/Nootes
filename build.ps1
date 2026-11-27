# Build Nootes.exe with the .NET Framework C# compiler that ships with Windows.
# Usage:  powershell -ExecutionPolicy Bypass -File .\build.ps1
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
Set-Location $root

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) {
    $csc = 'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path $csc)) { throw 'C# compiler (csc.exe) not found.' }

$refs = @(
    '/r:System.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    '/r:System.Xml.dll'
)

$sources = @('src\Core.cs', 'src\AppContext.cs', 'src\MainForm.cs', 'src\EditorForm.cs')
foreach ($f in $sources) { if (-not (Test-Path $f)) { throw "Missing source: $f" } }

$cscArgs = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    '/platform:anycpu',
    '/win32icon:src\app.ico',
    '/win32manifest:src\app.manifest',
    '/out:Nootes.exe'
) + $refs + $sources

& $csc $cscArgs
if ($LASTEXITCODE -ne 0) { throw "Build failed (exit $LASTEXITCODE)." }

$exe = Get-Item .\Nootes.exe
Write-Host ("Built {0}  ({1:N0} bytes)" -f $exe.FullName, $exe.Length)
