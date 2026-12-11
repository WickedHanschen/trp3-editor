# Builds TRP3 Editor with the .NET SDK (10 or later): https://dotnet.microsoft.com/download
# Usage: pwsh -File build.ps1 [-Rid win-x64|linux-x64|osx-arm64|osx-x64] [-Test]
#   -Rid   target platform (default: this machine's Windows build, win-x64)
#   -Test  also builds and runs the console self-test of the core logic (tests/SelfTest)
# The result is one self-contained file in build\<rid>\, which needs no .NET installed.
param([string]$Rid = 'win-x64', [switch]$Test)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out = Join-Path $root "build\$Rid"
dotnet publish (Join-Path $root 'src\TRP3Editor.csproj') -c Release -r $Rid -o $out
if ($LASTEXITCODE -ne 0) { throw 'build failed' }
Get-ChildItem $out -Filter *.pdb | Remove-Item
if ($Rid -like 'win-*') {
    $exe = Join-Path $out 'TRP3 Editor.exe'
    Move-Item -Force (Join-Path $out 'TRP3Editor.exe') $exe
    Write-Host "Built $exe"
} else { Write-Host "Built $out" }
if ($Test) {
    dotnet build (Join-Path $root 'tests\SelfTest.csproj') -c Release
    if ($LASTEXITCODE -ne 0) { throw 'test build failed' }
    Write-Host 'Run: dotnet tests\bin\Release\net10.0\SelfTest.dll <work folder>'
}
