$ErrorActionPreference = 'Stop'

$dir = Join-Path $env:LOCALAPPDATA 'DesktopClock'
New-Item -ItemType Directory -Force -Path $dir | Out-Null

$csc = @(
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
) | Where-Object { Test-Path $_ } | Select-Object -First 1

if (-not $csc) {
    throw '未找到 .NET 编译器 csc.exe'
}

$srcCandidates = @(
    (Join-Path $PSScriptRoot 'DesktopClock.cs'),
    (Join-Path $dir 'DesktopClock.cs')
)
$src = $srcCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $src) {
    throw '找不到源文件 DesktopClock.cs'
}

$copiedSrc = Join-Path $dir 'DesktopClock.cs'
if (([IO.Path]::GetFullPath($src)).TrimEnd('\') -ne ([IO.Path]::GetFullPath($copiedSrc)).TrimEnd('\')) {
    Copy-Item -Path $src -Destination $copiedSrc -Force
}

Get-Process -Name 'DesktopClock' -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500

$exe = Join-Path $dir 'DesktopClock.exe'
if (Test-Path $exe) {
    Remove-Item $exe -Force
}

& $csc /nologo /target:winexe /platform:anycpu /optimize+ "/out:$exe" /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll $copiedSrc
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $exe)) {
    throw '编译失败'
}

$startup = [Environment]::GetFolderPath('Startup')
$lnkPath = Join-Path $startup 'DesktopClock.lnk'
$wshell = New-Object -ComObject WScript.Shell
$shortcut = $wshell.CreateShortcut($lnkPath)
$shortcut.TargetPath = $exe
$shortcut.WorkingDirectory = $dir
$shortcut.WindowStyle = 7
$shortcut.Description = 'Desktop Clock'
$shortcut.Save()

Start-Process -FilePath $exe

Write-Output "INSTALLED=$exe"
Write-Output "STARTUP=$lnkPath"
