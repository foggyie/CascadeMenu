# Prepares Dear ImGui for Gorilla Tag's Unity Mono runtime.
#
# ImGui.NET (netstandard2.0) references System.Numerics.Vectors for Vector2/3/4,
# which Gorilla Tag does not ship. Unity's netstandard.dll (2.1) already contains
# those types, so this retargets the references to netstandard 2.1 and writes:
#   libs\ImGui.NET.dll         (patched managed binding, embedded into NonsenseMenu.dll)
#   libs\native\cimgui.dll     (Dear ImGui native x64, embedded and extracted at runtime)
#
# Run once (or after changing the ImGui.NET version):
#   powershell -ExecutionPolicy Bypass -File tools\patch-imgui.ps1
param(
    [string]$Version = '1.91.6.1',
    [string]$Cecil = 'D:\SteamLibrary\steamapps\common\Gorilla Tag\BepInEx\core\Mono.Cecil.dll'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$pkg = Join-Path $env:USERPROFILE ".nuget\packages\imgui.net\$Version"
if (-not (Test-Path $pkg)) { throw "ImGui.NET $Version is not in the NuGet cache ($pkg). Run: dotnet add package ImGui.NET --version $Version" }

[void][Reflection.Assembly]::Load([IO.File]::ReadAllBytes($Cecil))

$src = Join-Path $pkg 'lib\netstandard2.0\ImGui.NET.dll'
$asm = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($src)
$module = $asm.MainModule

$netstandard = $module.AssemblyReferences | Where-Object { $_.Name -eq 'netstandard' } | Select-Object -First 1
$netstandard.Version = New-Object Version 2, 1, 0, 0

$vectors = $module.AssemblyReferences | Where-Object { $_.Name -eq 'System.Numerics.Vectors' } | Select-Object -First 1
if ($vectors -ne $null) {
    foreach ($t in $module.GetTypeReferences()) {
        if ($t.Scope -eq $vectors) { $t.Scope = $netstandard }
    }
    [void]$module.AssemblyReferences.Remove($vectors)
}

New-Item -ItemType Directory -Force (Join-Path $root 'libs\native') | Out-Null
$out = Join-Path $root 'libs\ImGui.NET.dll'
$asm.Write($out)
Copy-Item (Join-Path $pkg 'runtimes\win-x64\native\cimgui.dll') (Join-Path $root 'libs\native\cimgui.dll') -Force

"Patched ImGui.NET -> $out"
$check = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($out)
$check.MainModule.AssemblyReferences | ForEach-Object { '  ref ' + $_.FullName }
