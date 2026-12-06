$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$out = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $out | Out-Null
$args2 = @(
  '-nologo', '-codepage:65001', '-optimize+', '-target:winexe',
  "-out:$out\OnceHumanBlueprint.exe",
  "-win32manifest:$root\src\app.manifest",
  '-r:System.dll', '-r:System.Core.dll', '-r:System.Drawing.dll', '-r:System.Windows.Forms.dll',
  '-r:Microsoft.CSharp.dll', '-r:System.Web.Extensions.dll', "-r:$fw\System.Runtime.WindowsRuntime.dll"
)
$icon = Join-Path $root 'src\app.ico'
if (Test-Path $icon) { $args2 += "-win32icon:$icon" }
$args2 += (Get-ChildItem "$root\src\*.cs" | ForEach-Object { $_.FullName })
& "$fw\csc.exe" @args2
if ($LASTEXITCODE -ne 0) { throw "컴파일 실패" }
Write-Host "OK: $out\OnceHumanBlueprint.exe"
