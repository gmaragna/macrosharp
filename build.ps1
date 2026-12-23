# Prepara in dist\ l'IDE, l'SDK del linguaggio e l'estensione per Visual Studio 2026.
# Uso: .\build.ps1 [-SoloSdk] [-SenzaIde] [-SenzaEstensione]
param([switch]$SoloSdk, [switch]$SenzaIde, [switch]$SenzaEstensione)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = "$root\dist"
function Publish-Part($project, $target) {
    dotnet publish "$root\src\$project" -c Release -o $target --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "Compilazione di $project non riuscita" }
}
Publish-Part 'MacroSharp.Compiler' "$dist\sdk\msc"
Publish-Part 'MacroSharp.Runtime' "$dist\sdk\runtime"
Copy-Item "$root\sdk\MacroSharp.targets" "$dist\sdk\" -Force
if (-not $SoloSdk) {
    if (-not $SenzaIde) { Publish-Part 'MacroSharp.Ide' $dist }
    if (-not $SenzaEstensione) {
        $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
        $msbuild = if (Test-Path $vswhere) { & $vswhere -latest -version '[18.0,19.0)' -find 'MSBuild\**\Bin\amd64\MSBuild.exe' | Select-Object -First 1 }
        if (-not $msbuild) { Write-Output "Visual Studio 2026 non trovato: estensione non compilata" }
        else {
            Publish-Part 'MacroSharp.Server' "$dist\server"
            dotnet pack "$root\src\MacroSharp.Templates" -c Release -o "$dist\templates" --nologo -v q
            if ($LASTEXITCODE -ne 0) { throw 'Creazione dei modelli di progetto non riuscita' }
            dotnet "$dist\sdk\msc\msc.dll" --guida "$dist\guida.html"
            & $msbuild "$root\src\MacroSharp.VisualStudio\MacroSharp.VisualStudio.csproj" -restore -p:Configuration=Release -nologo -v:q
            if ($LASTEXITCODE -ne 0) { throw "Compilazione dell'estensione non riuscita" }
            Copy-Item "$root\src\MacroSharp.VisualStudio\bin\Release\net472\MacroSharp.VisualStudio.vsix" $dist -Force
        }
    }
}
Write-Output "Pronto in $dist"
