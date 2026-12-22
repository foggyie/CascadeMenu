# Builds the Nonsense screen shaders (shaders/NonsensePost) into
# shaders/build/nonsensepost.bundle with the game's exact Unity version.
# After this, `dotnet build` embeds the bundle in NonsenseMenu.dll.
#
# Needs: Unity Hub + editor 6000.2.9f1 (Windows Build Support is included).
# Usage:  powershell -ExecutionPolicy Bypass -File shaders\build-shaders.ps1 [-Unity "path\to\Unity.exe"]
param([string]$Unity = "")

$ErrorActionPreference = "Stop"
$version = "6000.2.9f1"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $here "NonsensePost"
$build = Join-Path $here "build"
$log = Join-Path $build "unity-build.log"

if (-not $Unity) {
    $candidates = @(
        "C:\Program Files\Unity\Hub\Editor\$version\Editor\Unity.exe",
        "D:\Program Files\Unity\Hub\Editor\$version\Editor\Unity.exe",
        "D:\Unity\$version\Editor\Unity.exe",
        "D:\Unity\Hub\Editor\$version\Editor\Unity.exe"
    )
    $Unity = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $Unity -or -not (Test-Path $Unity)) {
    Write-Host "Unity $version was not found. Install it from Unity Hub (Installs > Install Editor > Archive > $version)," -ForegroundColor Red
    Write-Host "or pass its path:  -Unity 'X:\...\$version\Editor\Unity.exe'" -ForegroundColor Red
    exit 1
}

New-Item -ItemType Directory -Force $build | Out-Null
Write-Host "Building shader bundle with $Unity ..."
$p = Start-Process -FilePath $Unity -PassThru -NoNewWindow -ArgumentList @(
    "-batchmode", "-nographics", "-quit",
    "-projectPath", "`"$project`"",
    "-executeMethod", "NonsensePostBuild.Build",
    "-logFile", "`"$log`""
)
# Wait for Unity itself only: -Wait would also wait for helper processes it leaves running.
# Touching Handle first keeps the exit code readable afterwards.
$null = $p.Handle
$p.WaitForExit()

$bundle = Join-Path $build "nonsensepost.bundle"
if ($p.ExitCode -ne 0 -or -not (Test-Path $bundle)) {
    Write-Host "Shader build failed (exit $($p.ExitCode)). Errors:" -ForegroundColor Red
    Select-String $log -Pattern "error|Shader error|FAILED" | Select-Object -First 30 | ForEach-Object { $_.Line }
    exit 1
}
# Unity "succeeds" even when stripping removed every variant of the shader.
$stripped = Select-String $log -Pattern "After scriptable stripping:\s+0\s*$"
if ($stripped) {
    Write-Host "Shader build stripped every variant (After scriptable stripping: 0). The bundle would be empty." -ForegroundColor Red
    Remove-Item $bundle -Force
    exit 1
}
Write-Host "OK: $bundle ($((Get-Item $bundle).Length) bytes). Now run: dotnet build -c Release" -ForegroundColor Green
