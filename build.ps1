$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'src'
$outExe = Join-Path $root 'LeftDesk.exe'

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpfDir = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF'

if (-not (Test-Path $csc)) {
    throw "Compiler not found: $csc"
}

# Gracefully close any running LeftDesk instance so desktop icons restore cleanly
$running = Get-Process -Name 'LeftDesk' -ErrorAction SilentlyContinue
if ($running) {
    try {
        $ev = [System.Threading.EventWaitHandle]::OpenExisting('Local\LeftDesk_GracefulExit_v1')
        $ev.Set() | Out-Null
        $ev.Dispose()
        $running | Wait-Process -Timeout 2 -ErrorAction SilentlyContinue
    } catch { }
}

$argsList = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    '/platform:anycpu',
    "/out:$outExe",
    "/r:$wpfDir\PresentationCore.dll",
    "/r:$wpfDir\PresentationFramework.dll",
    "/r:$wpfDir\WindowsBase.dll",
    '/r:System.Xaml.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    (Join-Path $src 'NativeMethods.cs'),
    (Join-Path $src 'ConfigStore.cs'),
    (Join-Path $src 'DesktopManager.cs'),
    (Join-Path $src 'CategoryWindow.cs'),
    (Join-Path $src 'SidebarWindow.cs'),
    (Join-Path $src 'SettingsWindow.cs'),
    (Join-Path $src 'Program.cs')
)

& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

$info = Get-Item $outExe
Write-Output ("Build succeeded: {0} ({1:N1} KB)" -f $info.FullName, ($info.Length / 1KB))
