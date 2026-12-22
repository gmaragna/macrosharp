# Prepara in dist\ l'IDE e l'SDK del linguaggio. Uso: .\build.ps1 [-SoloSdk]
param([switch]$SoloSdk)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
function Publish-Part($project, $target) {
    dotnet publish "$root\src\$project" -c Release -o $target --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "Compilazione di $project non riuscita" }
}
Publish-Part 'MacroSharp.Compiler' "$root\dist\sdk\msc"
Publish-Part 'MacroSharp.Runtime' "$root\dist\sdk\runtime"
Copy-Item "$root\sdk\MacroSharp.targets" "$root\dist\sdk\" -Force
if (-not $SoloSdk) { Publish-Part 'MacroSharp.Ide' "$root\dist" }
Write-Output "Pronto in $root\dist"
