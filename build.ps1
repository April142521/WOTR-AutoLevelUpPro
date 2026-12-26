param(
    [switch]$DataOnly
)

$ErrorActionPreference = "Stop"

$projectDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$gameDir = "D:\Steam\steamapps\common\Pathfinder Second Adventure"
$gameManaged = Join-Path $gameDir "Wrath_Data\Managed"
$ummDll = Join-Path $gameManaged "UnityModManager\UnityModManager.dll"
$modsDir = Join-Path $gameDir "Mods"
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

$distDir = Join-Path $projectDir "dist"
$outDll = Join-Path $distDir "AutoLevelUpPro.dll"

if ($DataOnly) {
    if (-not (Test-Path $outDll)) { throw "DataOnly mode requires an existing compiled DLL at $outDll" }
    $savedDllBytes = [System.IO.File]::ReadAllBytes($outDll)
    Remove-Item $distDir -Recurse -Force
    New-Item -ItemType Directory -Path "$distDir\Builds" -Force | Out-Null
    [System.IO.File]::WriteAllBytes($outDll, $savedDllBytes)
    Write-Host "DataOnly mode: reusing precompiled AutoLevelUpPro.dll ($($savedDllBytes.Length) bytes)"
} else {
    if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc" }
    if (-not (Test-Path $gameManaged)) { throw "Game Managed directory not found at $gameManaged (use -DataOnly for JSON/data-only repackaging)" }
    if (-not (Test-Path $ummDll)) { throw "UnityModManager.dll not found at $ummDll (please install UMM for WOTR first)" }

    if (Test-Path $distDir) { Remove-Item $distDir -Recurse -Force }
    New-Item -ItemType Directory -Path "$distDir\Builds" -Force | Out-Null

    $refs = @(
        "$gameManaged\0Harmony.dll",
        $ummDll,
        "$gameManaged\Assembly-CSharp.dll",
        "$gameManaged\Assembly-CSharp-firstpass.dll",
        "$gameManaged\Owlcat.Runtime.Core.dll",
        "$gameManaged\Owlcat.Runtime.UI.dll",
        "$gameManaged\Owlcat.Runtime.UniRx.dll",
        "$gameManaged\Owlcat.Runtime.Validation.dll",
        "$gameManaged\Owlcat.SharedTypes.dll",
        "$gameManaged\Newtonsoft.Json.dll",
        "$gameManaged\UnityEngine.CoreModule.dll",
        "$gameManaged\UnityEngine.IMGUIModule.dll",
        "$gameManaged\UnityEngine.TextRenderingModule.dll",
        "$gameManaged\netstandard.dll"
    )

    $srcFiles = Get-ChildItem (Join-Path $projectDir "src") -Filter "*.cs" | Select-Object -ExpandProperty FullName
    if (-not $srcFiles -or $srcFiles.Count -eq 0) { throw "No .cs source files found under src/" }

    $rspLines = @(
        '/nologo',
        '/target:library',
        '/optimize+',
        '/utf8output',
        "/out:`"$outDll`""
    )
    foreach ($r in $refs) {
        if (Test-Path $r) {
            $rspLines += "/reference:`"$r`""
        }
    }
    foreach ($s in $srcFiles) {
        $rspLines += "`"$s`""
    }

    $rspPath = Join-Path $projectDir "build.rsp"
    [System.IO.File]::WriteAllLines($rspPath, $rspLines, [System.Text.Encoding]::UTF8)

    Write-Host "Compiling WOTR AutoLevelUpPro.dll..."
    & $csc "@$rspPath"
    if ($LASTEXITCODE -ne 0) {
        Remove-Item $rspPath -Force -ErrorAction SilentlyContinue
        throw "Compilation failed with exit code $LASTEXITCODE"
    }
    Remove-Item $rspPath -Force -ErrorAction SilentlyContinue
}

Copy-Item (Join-Path $projectDir "Info.json") (Join-Path $distDir "Info.json") -Force
if (Test-Path (Join-Path $projectDir "README.md")) {
    Copy-Item (Join-Path $projectDir "README.md") (Join-Path $distDir "README.md") -Force
}

$buildsSrc = Join-Path $projectDir "Builds"
if (Test-Path $buildsSrc) {
    Get-ChildItem $buildsSrc -Filter "*.json" | ForEach-Object {
        Copy-Item $_.FullName (Join-Path "$distDir\Builds" $_.Name) -Force
    }
}

# Install into WOTR Mods\AutoLevelUpPro if game is installed (preserving Settings.json and imported_builds.json)
$installDir = Join-Path $modsDir "AutoLevelUpPro"
if (Test-Path $gameDir) {
    if (-not (Test-Path $modsDir)) { New-Item -ItemType Directory -Path $modsDir -Force | Out-Null }
    $settingsPath = Join-Path $installDir "Settings.json"
    $importedPath = Join-Path $installDir "Builds\imported_builds.json"
    $savedSettings = $null
    $savedImported = $null
    if (Test-Path $settingsPath) {
        $savedSettings = [System.IO.File]::ReadAllBytes($settingsPath)
    }
    if (Test-Path $importedPath) {
        $savedImported = [System.IO.File]::ReadAllBytes($importedPath)
    }
    if (Test-Path $installDir) { Remove-Item $installDir -Recurse -Force }
    New-Item -ItemType Directory -Path $installDir -Force | Out-Null
    Copy-Item "$distDir\*" $installDir -Recurse -Force
    if ($null -ne $savedSettings) {
        [System.IO.File]::WriteAllBytes($settingsPath, $savedSettings)
    }
    if ($null -ne $savedImported) {
        [System.IO.File]::WriteAllBytes($importedPath, $savedImported)
    }
} else {
    Write-Host "Game directory not present ($gameDir); skipping local Mods install."
}

# Package Nexus-ready ZIP under d:\gemini\mods\pathfinder-wotr\archives\
$modVersion = (Get-Content (Join-Path $projectDir "Info.json") -Raw -Encoding UTF8 | ConvertFrom-Json).Version
$archivesDir = Join-Path (Split-Path -Parent $projectDir) "archives"
if (-not (Test-Path $archivesDir)) { New-Item -ItemType Directory -Path $archivesDir -Force | Out-Null }
$zipPath = Join-Path $archivesDir "AutoLevelUpPro_WOTR_$modVersion.zip"
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }

# UMM Nexus packages expect a top-level folder <ModId>/ inside the zip
$stageRoot = Join-Path $projectDir "dist_stage"
if (Test-Path $stageRoot) { Remove-Item $stageRoot -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $stageRoot "AutoLevelUpPro") -Force | Out-Null
Copy-Item "$distDir\*" (Join-Path $stageRoot "AutoLevelUpPro") -Recurse -Force
Push-Location $stageRoot
& 7z a -tzip $zipPath "AutoLevelUpPro" | Out-Null
$zipExit = $LASTEXITCODE
Pop-Location
Remove-Item $stageRoot -Recurse -Force -ErrorAction SilentlyContinue
if ($zipExit -ne 0) { throw "7z packaging failed with exit code $zipExit" }

& 7z t $zipPath | Select-Object -Last 5
if ($LASTEXITCODE -ne 0) { throw "7z verification failed with exit code $LASTEXITCODE" }

Write-Host "Build and install succeeded!"
Write-Host "  Installed to: $installDir"
Write-Host "  Nexus ZIP:    $zipPath"
