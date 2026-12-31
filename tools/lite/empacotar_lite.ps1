param(
    [string]$Version = "1.0.0",
    [ValidateSet("Todas", "PS1", "PS2")]
    [string]$Plataforma = "Todas",
    [switch]$RebuildPs1Sdk,
    [switch]$RebuildPs2Sdk,
    [switch]$Rebuild2dSdk,
    [switch]$GerarZips
)

$ErrorActionPreference = "Stop"

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$Dotnet = "dotnet"
$Python = "python"
$LiteRoot = Join-Path $RepoRoot "VektorEngineLite"
$DistRoot = Join-Path $LiteRoot "Distribuicao"
$StagingRoot = Join-Path ([System.IO.Path]::GetTempPath()) "vektor_lite_pub"

if (-not (Test-Path $Dotnet)) { throw "dotnet SDK não encontrado em $Dotnet" }
if (-not (Test-Path $Python)) { throw "Python não encontrado em $Python" }

if ($RebuildPs1Sdk) {
    $MakeExe = "C:\w64devkit\bin\make.exe"
    if (-not (Test-Path $MakeExe)) { throw "make.exe não encontrado em $MakeExe" }
    $fso = New-Object -ComObject Scripting.FileSystemObject
    $rootShort = $fso.GetFolder($RepoRoot).ShortPath.Replace('\', '/')

    # Sincroniza headers públicos da engine 3D antes de compilar as bibliotecas
    $engIncSrc = Join-Path $RepoRoot "engines\ps1\include"
    $engIncDst = Join-Path $LiteRoot "PS1\include\engine"
    New-Item -ItemType Directory -Force -Path $engIncDst | Out-Null
    Copy-Item -Force (Join-Path $engIncSrc "*.h") $engIncDst

    $projRef = Join-Path $RepoRoot "projects\MeuJogoPS1"
    $ps1Mk = "$rootShort/tools/lite/ps1/Makefile"
    foreach ($variant in @("dev", "final", "diario", "vivo", "gravar", "repetir", "dev_demo", "final_demo", "diario_demo", "vivo_demo")) {
        Write-Host "==> PS1 Lite: recompilando variante $variant..."
        & $MakeExe -C $projRef -f $ps1Mk "ROOT=$rootShort" "LITE_VARIANT=$variant" -j4
        if ($LASTEXITCODE -ne 0) { throw "Falha ao recompilar a variante PS1 Lite '$variant'." }
    }
}

if ($RebuildPs2Sdk -or $Rebuild2dSdk) {
    $fso = New-Object -ComObject Scripting.FileSystemObject
    $ps2DevShort = $fso.GetFolder((Join-Path $RepoRoot "tools\ps2\ps2dev\ps2dev")).ShortPath.Replace('\', '/')
    $env:PS2DEV = $ps2DevShort
    $env:PS2SDK = "$ps2DevShort/ps2sdk"
    $env:PATH = "$ps2DevShort\ee\bin;$ps2DevShort\dvp\bin;$ps2DevShort\iop\bin;$env:PATH"
}

if ($RebuildPs2Sdk) {
    $MakeExe = "C:\w64devkit\bin\make.exe"
    if (-not (Test-Path $MakeExe)) { throw "make.exe não encontrado em $MakeExe" }
    $fso = New-Object -ComObject Scripting.FileSystemObject
    $rootShort = $fso.GetFolder($RepoRoot).ShortPath.Replace('\', '/')
    $ps2DevShort = $fso.GetFolder((Join-Path $RepoRoot "tools\ps2\ps2dev\ps2dev")).ShortPath.Replace('\', '/')
    & $MakeExe -C (Join-Path $RepoRoot "tools\lite\ps2") "ROOT=$rootShort" "PS2DEV=$ps2DevShort" "PS2SDK=$ps2DevShort/ps2sdk"
    if ($LASTEXITCODE -ne 0) { throw "Falha ao recompilar SDK Lite PS2." }
}

if ($Rebuild2dSdk) {
    $MakeExe = "C:\w64devkit\bin\make.exe"
    if (-not (Test-Path $MakeExe)) { throw "make.exe não encontrado em $MakeExe" }
    $fso = New-Object -ComObject Scripting.FileSystemObject
    $rootShort = $fso.GetFolder($RepoRoot).ShortPath.Replace('\', '/')
    $ps12dMk = "$rootShort/tools/lite/ps1/Makefile_2d"
    & $MakeExe -C (Join-Path $RepoRoot "projects\MeuJogoPS1_2D") -f $ps12dMk "ROOT=$rootShort" -j4
    if ($LASTEXITCODE -ne 0) { throw "Falha ao recompilar libvektor_ps1_2d.a." }

    $ps2DevShort = $fso.GetFolder((Join-Path $RepoRoot "tools\ps2\ps2dev\ps2dev")).ShortPath.Replace('\', '/')
    $ps22dMk = "$rootShort/tools/lite/ps2/Makefile_2d"
    & $MakeExe -C (Join-Path $RepoRoot "engines\ps2\modelo2d") -f $ps22dMk "ROOT=$rootShort" "PS2DEV=$ps2DevShort" "PS2SDK=$ps2DevShort/ps2sdk" -j4
    if ($LASTEXITCODE -ne 0) { throw "Falha ao recompilar libvektor_ps2_2d.a." }
}

function Sync-SharedAssets {
    param([string]$Platform, [string]$TargetDir)

    $toolsDir = Join-Path $TargetDir "tools"
    New-Item -ItemType Directory -Force -Path $toolsDir | Out-Null

    # Fontes OFL
    $fontsSrc = Join-Path $RepoRoot "tools\fonts"
    $fontsDst = Join-Path $toolsDir "fonts"
    if (Test-Path $fontsDst) { Remove-Item -Recurse -Force $fontsDst }
    if (Test-Path $fontsSrc) {
        Copy-Item -Recurse -Force $fontsSrc $fontsDst
    }

    # IA Workers (.py + scripts de instalação .sh) + workers-manifesto.json
    $workersSrc = Join-Path $RepoRoot "tools\ia_workers"
    $workersDst = Join-Path $toolsDir "ia_workers"
    if (Test-Path $workersDst) { Remove-Item -Recurse -Force $workersDst }
    New-Item -ItemType Directory -Force -Path $workersDst | Out-Null
    Get-ChildItem -Path $workersSrc -File | Where-Object { $_.Extension -in @(".py", ".sh") } | ForEach-Object {
        Copy-Item -Force $_.FullName (Join-Path $workersDst $_.Name)
    }

    # Scripts de instalação de fotogrametria (COLMAP + OpenMVS)
    $fotoSetupSrc = Join-Path $RepoRoot "tools\fotogrametria_setup"
    if (Test-Path $fotoSetupSrc) {
        $fotoSetupDst = Join-Path $toolsDir "fotogrametria_setup"
        if (Test-Path $fotoSetupDst) { Remove-Item -Recurse -Force $fotoSetupDst }
        Copy-Item -Recurse -Force $fotoSetupSrc $fotoSetupDst
    }

    # APK PS2Scan3D v1.9 pré-compilado + output-metadata.json em AMBOS (PS1 e PS2 usam o app)
    $apkSrc = Join-Path $RepoRoot "tools\ps2_captura_android\app\build\outputs\apk\release\app-release.apk"
    $apkMetaSrc = Join-Path $RepoRoot "tools\ps2_captura_android\app\build\outputs\apk\release\output-metadata.json"
    if (Test-Path $apkSrc) {
        $apkDst = Join-Path $toolsDir "ps2_captura_android\apk"
        New-Item -ItemType Directory -Force -Path $apkDst | Out-Null
        Copy-Item -Force $apkSrc (Join-Path $apkDst "app-release.apk")
        if (Test-Path $apkMetaSrc) { Copy-Item -Force $apkMetaSrc (Join-Path $apkDst "output-metadata.json") }
    }

    # Validador Lua e lua_pc no PS2
    if ($Platform -eq "PS2") {
        $luaSrc = Join-Path $RepoRoot "tools\ps2_lua\validar.lua"
        $luaDstDir = Join-Path $toolsDir "ps2_lua"
        New-Item -ItemType Directory -Force -Path $luaDstDir | Out-Null
        if (Test-Path $luaSrc) {
            Copy-Item -Force $luaSrc (Join-Path $luaDstDir "validar.lua")
        }

        $luaPcSrc = Join-Path $RepoRoot "tools\ps2\lua_pc"
        $luaPcDst = Join-Path $toolsDir "ps2\lua_pc"
        New-Item -ItemType Directory -Force -Path $luaPcDst | Out-Null
        foreach ($fn in @("lua.exe", "LEIAME_LUA.txt")) {
            $fp = Join-Path $luaPcSrc $fn
            if (Test-Path $fp) {
                Copy-Item -Force $fp (Join-Path $luaPcDst $fn)
            }
        }
    }

    # Licenças
    $licSrc = Join-Path $LiteRoot "docs\LICENSES_THIRD_PARTY.md"
    if (Test-Path $licSrc) {
        Copy-Item -Force $licSrc (Join-Path $TargetDir "LICENSES_THIRD_PARTY.md")
    }

    # Dependências portáveis compartilhadas (make, ffmpeg Win64, soundfont, assets base, captura scripts)
    $makeDst = Join-Path $toolsDir "make"
    if (Test-Path "C:\w64devkit\bin\make.exe") {
        if (Test-Path $makeDst) { Remove-Item -Recurse -Force $makeDst }
        New-Item -ItemType Directory -Force -Path $makeDst | Out-Null
        foreach ($fn in @("make.exe", "busybox.exe", "sh.exe", "cp.exe", "rm.exe", "mkdir.exe", "printf.exe", "cat.exe", "sed.exe", "tr.exe", "test.exe")) {
            $fp = Join-Path "C:\w64devkit\bin" $fn
            if (Test-Path $fp) { Copy-Item -Force $fp (Join-Path $makeDst $fn) }
        }
    }

    $ffBinSrc = Get-ChildItem (Join-Path $RepoRoot "tools\ffmpeg") -Recurse -Filter "ffmpeg.exe" -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match "win64" } | Select-Object -First 1
    if ($ffBinSrc) {
        $ffDst = Join-Path $toolsDir "ffmpeg\bin"
        if (Test-Path (Join-Path $toolsDir "ffmpeg")) { Remove-Item -Recurse -Force (Join-Path $toolsDir "ffmpeg") }
        New-Item -ItemType Directory -Force -Path $ffDst | Out-Null
        Copy-Item -Force $ffBinSrc.FullName (Join-Path $ffDst "ffmpeg.exe")
        if ($Platform -eq "PS2") {
            $ffProbe = Join-Path $ffBinSrc.DirectoryName "ffprobe.exe"
            if (Test-Path $ffProbe) { Copy-Item -Force $ffProbe (Join-Path $ffDst "ffprobe.exe") }
        }
    }

    $sf2Src = Join-Path $RepoRoot "tools\soundfonts\FluidR3_GM.sf2"
    if (Test-Path $sf2Src) {
        $sf2Dst = Join-Path $toolsDir "soundfonts"
        New-Item -ItemType Directory -Force -Path $sf2Dst | Out-Null
        Copy-Item -Force $sf2Src (Join-Path $sf2Dst "FluidR3_GM.sf2")
    }

    foreach ($assetDir in @("texture_packs", "modelos_padrao", "sprites", "captura_pc")) {
        $aSrc = Join-Path $RepoRoot "tools\$assetDir"
        $aDst = Join-Path $toolsDir $assetDir
        if (Test-Path $aSrc) {
            if (Test-Path $aDst) { Remove-Item -Recurse -Force $aDst }
            Copy-Item -Recurse -Force $aSrc $aDst
        }
    }

    # captura_webcam: apenas scripts .py (sem .venv pesada)
    $cwSrc = Join-Path $RepoRoot "tools\captura_webcam"
    if (Test-Path $cwSrc) {
        $cwDst = Join-Path $toolsDir "captura_webcam"
        if (Test-Path $cwDst) { Remove-Item -Recurse -Force $cwDst }
        New-Item -ItemType Directory -Force -Path $cwDst | Out-Null
        Get-ChildItem -Path $cwSrc -Filter "*.py" -File | ForEach-Object {
            Copy-Item -Force $_.FullName (Join-Path $cwDst $_.Name)
        }
    }

    $pyEmbed = Join-Path ([System.IO.Path]::GetTempPath()) "python_embed"
    if (Test-Path (Join-Path $pyEmbed "python.exe")) {
        $pyDst = Join-Path $toolsDir "python"
        if (Test-Path $pyDst) { Remove-Item -Recurse -Force $pyDst }
        Copy-Item -Recurse -Force $pyEmbed $pyDst
    }

    # Dependências exclusivas do PS1 Lite (árvore canônica 6.2)
    if ($Platform -eq "PS1") {
        $binDst = Join-Path $TargetDir "bin"
        New-Item -ItemType Directory -Force -Path $binDst | Out-Null
        foreach ($bf in @("elf2exe.exe", "cdrom_master.py", "bin_para_vcd.py")) {
            $bp = Join-Path $RepoRoot "tools\$bf"
            if (Test-Path $bp) { Copy-Item -Force $bp (Join-Path $binDst $bf) }
        }

        $gccSrc = Join-Path $RepoRoot "tools\toolchains\ps1"
        $gccDst = Join-Path $toolsDir "toolchains\ps1"
        if (Test-Path $gccSrc) {
            if (Test-Path $gccDst) { Remove-Item -Recurse -Force $gccDst }
            New-Item -ItemType Directory -Force -Path (Join-Path $toolsDir "toolchains") | Out-Null
            Copy-Item -Recurse -Force $gccSrc $gccDst
        }

        $psxAvSrc = Join-Path $RepoRoot "tools\psxavenc\bin\psxavenc.exe"
        if (Test-Path $psxAvSrc) {
            $psxAvDst = Join-Path $toolsDir "psxavenc\bin"
            New-Item -ItemType Directory -Force -Path $psxAvDst | Out-Null
            Copy-Item -Force $psxAvSrc (Join-Path $psxAvDst "psxavenc.exe")
        }

        $obSrc = Join-Path $RepoRoot "tools\openbios"
        $obDst = Join-Path $toolsDir "openbios"
        if (Test-Path $obSrc) {
            if (Test-Path $obDst) { Remove-Item -Recurse -Force $obDst }
            Copy-Item -Recurse -Force $obSrc $obDst
        }

        $bibSrc = Join-Path $RepoRoot "tools\biblioteca"
        $bibDst = Join-Path $toolsDir "biblioteca"
        if (Test-Path $bibSrc) {
            if (Test-Path $bibDst) { Remove-Item -Recurse -Force $bibDst }
            Copy-Item -Recurse -Force $bibSrc $bibDst
        }

        # Scripts Python auxiliares do PS1 (sem código-fonte da engine)
        foreach ($ps1Py in @("diario_cartao.py", "glb_para_ps1.py", "gen_font.py", "origem_assets.py", "relatorio_entrega.py")) {
            $sp = Join-Path $RepoRoot "tools\$ps1Py"
            if (Test-Path $sp) { Copy-Item -Force $sp (Join-Path $toolsDir $ps1Py) }
        }

        # DuckStation portátil limpo (SEM BIOS Sony, SEM Jogos/, SEM uninstaller/updater)
        $dsSrc = Join-Path $env:LOCALAPPDATA "Programs\DuckStation"
        if (Test-Path (Join-Path $dsSrc "duckstation-qt-x64-ReleaseLTCG.exe")) {
            $dsDst = Join-Path $toolsDir "emuladores\duckstation"
            if (Test-Path $dsDst) { Remove-Item -Recurse -Force $dsDst }
            New-Item -ItemType Directory -Force -Path $dsDst | Out-Null
            foreach ($sub in @("QtPlugins", "resources", "translations")) {
                $sp = Join-Path $dsSrc $sub
                if (Test-Path $sp) { Copy-Item -Recurse -Force $sp (Join-Path $dsDst $sub) }
            }
            $excludeDs = @("uninstaller.exe", "updater.exe", "updater.log")
            Get-ChildItem -Path $dsSrc -File | Where-Object {
                ($excludeDs -notcontains $_.Name.ToLowerInvariant()) -and
                ($_.Extension.ToLowerInvariant() -notin @(".bin", ".rom", ".iso", ".cue", ".mcd", ".mcr"))
            } | ForEach-Object {
                Copy-Item -Force $_.FullName (Join-Path $dsDst $_.Name)
            }
        }
    }

    # Dependências exclusivas do PS2 Lite (árvore canônica 6.3; tools\ps2\fontes são códigos-fonte de terceiros e não entram)
    if ($Platform -eq "PS2") {
        foreach ($ps2Sub in @("ps2dev", "play", "ps2link", "ulaunchelf")) {
            $pSrc = Join-Path $RepoRoot "tools\ps2\$ps2Sub"
            $pDst = Join-Path $toolsDir "ps2\$ps2Sub"
            if (Test-Path $pSrc) {
                if (Test-Path $pDst) { Remove-Item -Recurse -Force $pDst }
                New-Item -ItemType Directory -Force -Path (Join-Path $toolsDir "ps2") | Out-Null
                Write-Host "    Copiando tools\ps2\$ps2Sub..."
                Copy-Item -Recurse -Force $pSrc $pDst
            }
        }

        $mpSrc = Join-Path $RepoRoot "biblioteca_ps2\modelos_padrao"
        $mpDst = Join-Path $toolsDir "modelos_padrao"
        if (Test-Path $mpSrc) {
            if (Test-Path $mpDst) { Remove-Item -Recurse -Force $mpDst }
            Write-Host "    Copiando biblioteca_ps2\modelos_padrao -> tools\modelos_padrao..."
            Copy-Item -Recurse -Force $mpSrc $mpDst
        }

        foreach ($extraDir in @("ps2_opl_arte", "ps2_musica", "ps2_personagem")) {
            $eSrc = Join-Path $RepoRoot "tools\$extraDir"
            $eDst = Join-Path $toolsDir $extraDir
            if (Test-Path $eSrc) {
                if (Test-Path $eDst) { Remove-Item -Recurse -Force $eDst }
                Copy-Item -Recurse -Force $eSrc $eDst
            }
        }

        # Scripts de setup PS2 (ps2link, lua_pc, soundfont, etc.)
        $ps2SetupSrc = Join-Path $RepoRoot "tools\ps2_setup"
        if (Test-Path $ps2SetupSrc) {
            $ps2SetupDst = Join-Path $toolsDir "ps2_setup"
            if (Test-Path $ps2SetupDst) { Remove-Item -Recurse -Force $ps2SetupDst }
            Copy-Item -Recurse -Force $ps2SetupSrc $ps2SetupDst
        }

        # Scripts Python auxiliares do PS2
        foreach ($ps2Py in @("modelos_proprios.py", "texturas_ps2.py", "ps2_seriais.py", "origem_assets.py", "relatorio_entrega.py")) {
            $sp = Join-Path $RepoRoot "tools\$ps2Py"
            if (Test-Path $sp) { Copy-Item -Force $sp (Join-Path $toolsDir $ps2Py) }
        }

        # Scripts Blender (sem binários)
        $blSrc = Join-Path $RepoRoot "tools\blender"
        if (Test-Path $blSrc) {
            $blDst = Join-Path $toolsDir "blender"
            if (Test-Path $blDst) { Remove-Item -Recurse -Force $blDst }
            New-Item -ItemType Directory -Force -Path $blDst | Out-Null
            Get-ChildItem -Path $blSrc -Filter "*.py" -File | ForEach-Object {
                Copy-Item -Force $_.FullName (Join-Path $blDst $_.Name)
            }
        }
    }

    # Instalador rápido Windows (1 clique via winget) dentro do pacote Lite
    $batPath = Join-Path $TargetDir "INSTALAR_DEPENDENCIAS.bat"
    if ($Platform -eq "PS1") {
        $batTxt = @"
@echo off
chcp 65001 >nul
echo === Vektor Engine PS1 Lite - Instalador de Dependencias (Windows) ===
echo.
winget install --id Microsoft.VCRedist.2015+.x64 -e --accept-package-agreements --accept-source-agreements
winget install --id Google.PlatformTools -e --accept-package-agreements --accept-source-agreements
winget install --id Git.Git -e --accept-package-agreements --accept-source-agreements
winget install --id Python.Python.3.12 -e --accept-package-agreements --accept-source-agreements
winget install --id BlenderFoundation.Blender -e --accept-package-agreements --accept-source-agreements
echo.
echo Concluido! Abra PS1VektorStudioLite.exe -^> Diagnostico ^& Instalar Dependencias.
echo Para baixar as IAs opcionais (compativeis com qualquer GPU: CPU/Intel/NVIDIA/AMD),
echo clique em "Baixar / Instalar IAs Opcionais" (Gerenciador de IAs) dentro do Studio.
pause
"@
    } else {
        $batTxt = @"
@echo off
chcp 65001 >nul
echo === Vektor Engine PS2 Lite - Instalador de Dependencias (Windows) ===
echo.
winget install --id Microsoft.VCRedist.2015+.x64 -e --accept-package-agreements --accept-source-agreements
winget install --id Google.PlatformTools -e --accept-package-agreements --accept-source-agreements
winget install --id PCSX2Team.PCSX2 -e --accept-package-agreements --accept-source-agreements
winget install --id Git.Git -e --accept-package-agreements --accept-source-agreements
winget install --id Python.Python.3.12 -e --accept-package-agreements --accept-source-agreements
winget install --id BlenderFoundation.Blender -e --accept-package-agreements --accept-source-agreements
echo.
echo Concluido! Abra PS2VektorStudioLite.exe -^> Diagnostico ^& Instalar Dependencias.
echo Para baixar as IAs opcionais (compativeis com qualquer GPU: CPU/Intel/NVIDIA/AMD),
echo clique em "Baixar / Instalar IAs Opcionais" (Gerenciador de IAs) dentro do Studio.
pause
"@
    }
    [System.IO.File]::WriteAllText($batPath, $batTxt.Replace("`n", "`r`n"), (New-Object System.Text.UTF8Encoding($false)))

    # Manuais em PDF (Hardware + Uso + Principal)
    $manSrcDir = Join-Path $RepoRoot "docs\ps2\manuais"
    $manDstDir = Join-Path $TargetDir "docs\manuais"
    New-Item -ItemType Directory -Force -Path $manDstDir | Out-Null
    $pdfs = if ($Platform -eq "PS1") {
        @("Manual_Hardware_PS1.pdf", "Manual_Uso_PS1.pdf", "Manual_Principal_PS1_e_PS2.pdf")
    } else {
        @("Manual_Hardware_PS2.pdf", "Manual_Uso_PS2.pdf", "Manual_Principal_PS1_e_PS2.pdf")
    }
    foreach ($pdf in $pdfs) {
        $fp = Join-Path $manSrcDir $pdf
        if (Test-Path $fp) {
            Copy-Item -Force $fp (Join-Path $manDstDir $pdf)
        }
    }
}

function Remove-Bloat {
    param([string]$Dir)
    Get-ChildItem -Path $Dir -Recurse -Include "*.pdb","*.xml" -File -ErrorAction SilentlyContinue | Remove-Item -Force
}

function Publish-LiteProject {
    param(
        [string]$Csproj,
        [string]$OutDir,
        [bool]$SelfContained
    )
    if (Test-Path $OutDir) { Remove-Item -Recurse -Force $OutDir }
    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

    $commonArgs = @(
        "publish", $Csproj,
        "-c", "Release",
        "-r", "win-x64",
        "-o", $OutDir,
        "-p:DebugType=none",
        "-p:DebugSymbols=false"
    )
    if ($SelfContained) {
        $modeArgs = @("--self-contained", "true", "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true")
    } else {
        $modeArgs = @("--self-contained", "false")
    }

    & $Dotnet @commonArgs @modeArgs --no-restore
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Tentando publish com restore para $Csproj..."
        & $Dotnet @commonArgs @modeArgs
        if ($LASTEXITCODE -ne 0) { throw "dotnet publish falhou para $Csproj (selfContained=$SelfContained)" }
    }
    Remove-Bloat -Dir $OutDir
}

function Clean-BaseBinaryArea {
    param([string]$Dir)
    $preserveDirs = @("bin", "docs", "include", "lib", "templates", "tools")
    $preserveFiles = @("README.md", "README.txt", "LICENSES_THIRD_PARTY.md", "INSTALAR_DEPENDENCIAS.bat")
    Get-ChildItem -Path $Dir -Force | ForEach-Object {
        if ($_.PSIsContainer) {
            if ($preserveDirs -notcontains $_.Name) {
                Remove-Item -Recurse -Force $_.FullName
            }
        } else {
            if ($preserveFiles -notcontains $_.Name) {
                Remove-Item -Force $_.FullName
            }
        }
    }
}

Write-Host "==> Sincronizando recursos compartilhados nas pastas base..."
if ($Plataforma -in @("Todas", "PS1")) { Sync-SharedAssets -Platform "PS1" -TargetDir (Join-Path $LiteRoot "PS1") }
if ($Plataforma -in @("Todas", "PS2")) { Sync-SharedAssets -Platform "PS2" -TargetDir (Join-Path $LiteRoot "PS2") }

$fdPs1 = Join-Path $StagingRoot "fd\PS1"
$fdPs2 = Join-Path $StagingRoot "fd\PS2"
$scPs1 = Join-Path $StagingRoot "sc\PS1"
$scPs2 = Join-Path $StagingRoot "sc\PS2"
$scCli = Join-Path $StagingRoot "sc\ps1cli"

$projPs1 = Join-Path $RepoRoot "src\Ps1Engine.EntradaPs1Lite\Ps1Engine.EntradaPs1Lite.csproj"
$projPs2 = Join-Path $RepoRoot "src\Ps1Engine.EntradaPs2Lite\Ps1Engine.EntradaPs2Lite.csproj"

if ($Plataforma -in @("Todas", "PS1")) {
    Write-Host "==> Publicando binários PS1 Lite (framework-dependent e self-contained single-file)..."
    Publish-LiteProject -Csproj $projPs1 -OutDir $fdPs1 -SelfContained $false
    Publish-LiteProject -Csproj $projPs1 -OutDir $scPs1 -SelfContained $true
    Publish-LiteProject -Csproj (Join-Path $RepoRoot "src\Ps1Engine.Cli\Ps1Engine.Cli.csproj") -OutDir $scCli -SelfContained $true

    # O painel de ferramentas PS1 invoca o ps1cli compilado e autocontido em bin/ (árvore canônica 6.2).
    $cliDst = Join-Path $LiteRoot "PS1\bin"
    New-Item -ItemType Directory -Force -Path $cliDst | Out-Null
    Copy-Item -Path (Join-Path $scCli "ps1cli.exe") -Destination (Join-Path $cliDst "ps1cli.exe") -Force
    $legacyCliDir = Join-Path $LiteRoot "PS1\tools\bin"
    if (Test-Path $legacyCliDir) { Remove-Item -Recurse -Force $legacyCliDir }

    Clean-BaseBinaryArea -Dir (Join-Path $LiteRoot "PS1")
    Copy-Item -Path (Join-Path $fdPs1 "*") -Destination (Join-Path $LiteRoot "PS1") -Recurse -Force
    Remove-Bloat -Dir (Join-Path $LiteRoot "PS1")
}

if ($Plataforma -in @("Todas", "PS2")) {
    Write-Host "==> Publicando binários PS2 Lite (framework-dependent, self-contained single-file, ps1cli e ps2servidor)..."
    Publish-LiteProject -Csproj $projPs2 -OutDir $fdPs2 -SelfContained $false
    Publish-LiteProject -Csproj $projPs2 -OutDir $scPs2 -SelfContained $true
    if (-not (Test-Path (Join-Path $scCli "ps1cli.exe"))) {
        Publish-LiteProject -Csproj (Join-Path $RepoRoot "src\Ps1Engine.Cli\Ps1Engine.Cli.csproj") -OutDir $scCli -SelfContained $true
    }
    $scSrv = Join-Path $StagingRoot "sc\ps2servidor"
    Publish-LiteProject -Csproj (Join-Path $RepoRoot "src\Ps2Servidor\Ps2Servidor.csproj") -OutDir $scSrv -SelfContained $true

    $ps2BinDst = Join-Path $LiteRoot "PS2\bin"
    New-Item -ItemType Directory -Force -Path $ps2BinDst | Out-Null
    Copy-Item -Path (Join-Path $scCli "ps1cli.exe") -Destination (Join-Path $ps2BinDst "ps1cli.exe") -Force
    Copy-Item -Path (Join-Path $scSrv "ps2servidor.exe") -Destination (Join-Path $ps2BinDst "ps2servidor.exe") -Force

    Clean-BaseBinaryArea -Dir (Join-Path $LiteRoot "PS2")
    Copy-Item -Path (Join-Path $fdPs2 "*") -Destination (Join-Path $LiteRoot "PS2") -Recurse -Force
    Remove-Bloat -Dir (Join-Path $LiteRoot "PS2")
}

# Reconstrói VektorEngineLite\Distribuicao\PS1 e/ou PS2 limpos
$distPairs = @()
if ($Plataforma -in @("Todas", "PS1")) { $distPairs += @{ Name = "PS1"; BinSrc = $scPs1; BaseDir = (Join-Path $LiteRoot "PS1"); Dst = (Join-Path $DistRoot "PS1") } }
if ($Plataforma -in @("Todas", "PS2")) { $distPairs += @{ Name = "PS2"; BinSrc = $scPs2; BaseDir = (Join-Path $LiteRoot "PS2"); Dst = (Join-Path $DistRoot "PS2") } }
foreach ($pair in $distPairs) {
    if (Test-Path $pair.Dst) { Remove-Item -Recurse -Force $pair.Dst }
    New-Item -ItemType Directory -Force -Path $pair.Dst | Out-Null
    Copy-Item -Path (Join-Path $pair.BinSrc "*") -Destination $pair.Dst -Recurse -Force
    foreach ($sub in @("bin", "docs", "include", "lib", "templates", "tools")) {
        $srcSub = Join-Path $pair.BaseDir $sub
        if (Test-Path $srcSub) {
            Copy-Item -Recurse -Force $srcSub (Join-Path $pair.Dst $sub)
        }
    }
    Copy-Item -Force (Join-Path $LiteRoot "docs\LICENSES_THIRD_PARTY.md") (Join-Path $pair.Dst "LICENSES_THIRD_PARTY.md")
    $readmeBase = Join-Path $pair.BaseDir "README.txt"
    if (Test-Path $readmeBase) { Copy-Item -Force $readmeBase (Join-Path $pair.Dst "README.txt") }
    $batBase = Join-Path $pair.BaseDir "INSTALAR_DEPENDENCIAS.bat"
    if (Test-Path $batBase) { Copy-Item -Force $batBase (Join-Path $pair.Dst "INSTALAR_DEPENDENCIAS.bat") }
    # Remove runtimeconfig.json solto ao lado do single-file exe
    $looseRc = Join-Path $pair.Dst "Ps1Engine.Studio.runtimeconfig.json"
    if (Test-Path $looseRc) { Remove-Item -Force $looseRc }
    Remove-Bloat -Dir $pair.Dst
}

Write-Host "==> Gerando workers-manifesto.json e lite-manifesto.json com hashes SHA-256..."
$targetFilter = if ($Plataforma -eq "PS1") { "('ps1',)" } elseif ($Plataforma -eq "PS2") { "('ps2',)" } else { "('ps1', 'ps2')" }
$pyScript = @"
import datetime, hashlib, json, os

lite_root = r'$LiteRoot'
dist_root = r'$DistRoot'
version = r'$Version'
allowed_plats = set($targetFilter)

def sha256_file(path):
    h = hashlib.sha256()
    with open(path, 'rb') as f:
        while True:
            chunk = f.read(1024 * 1024)
            if not chunk:
                break
            h.update(chunk)
    return h.hexdigest()

all_targets = [
    ('ps1', 'PS1VektorStudioLite.exe', os.path.join(lite_root, 'PS1')),
    ('ps2', 'PS2VektorStudioLite.exe', os.path.join(lite_root, 'PS2')),
    ('ps1', 'PS1VektorStudioLite.exe', os.path.join(dist_root, 'PS1')),
    ('ps2', 'PS2VektorStudioLite.exe', os.path.join(dist_root, 'PS2')),
]
targets = [t for t in all_targets if t[0] in allowed_plats]

now_utc = datetime.datetime.now(datetime.timezone.utc).strftime('%Y-%m-%dT%H:%M:%SZ')

for plat, exe_name, folder in targets:
    workers_dir = os.path.join(folder, 'tools', 'ia_workers')
    w_entries = []
    for name in sorted(os.listdir(workers_dir)):
        if name.endswith('.py'):
            full = os.path.join(workers_dir, name)
            w_entries.append({'caminho': name, 'bytes': os.path.getsize(full), 'sha256': sha256_file(full)})
    with open(os.path.join(workers_dir, 'workers-manifesto.json'), 'w', encoding='utf-8') as f:
        json.dump({'schemaVersion': 1, 'workers': w_entries}, f, indent=2)

    # Assina o conteúdo inteiro do pacote (SDK, includes, starters e ferramentas), não só a lista parcial antiga.
    # O próprio manifesto não entra para evitar uma assinatura autorreferente.
    rel_paths = []
    for root_d, _, files in os.walk(folder):
        for fn in files:
            full = os.path.join(root_d, fn)
            rel = os.path.relpath(full, folder).replace('\\\\', '/')
            if rel.lower() != 'lite-manifesto.json':
                rel_paths.append(rel)

    arquivos = []
    for rel in sorted(set(rel_paths)):
        full = os.path.join(folder, rel.replace('/', os.sep))
        arquivos.append({'caminho': rel, 'sha256': sha256_file(full), 'tamanho': os.path.getsize(full)})

    man = {
        'schemaVersion': 1,
        'plataforma': plat,
        'versao': version,
        'dataUtc': now_utc,
        'executavel': exe_name,
        'arquivos': arquivos,
    }
    with open(os.path.join(folder, 'lite-manifesto.json'), 'w', encoding='utf-8') as f:
        json.dump(man, f, indent=2)

    total_bytes = sum(os.path.getsize(os.path.join(r, fn)) for r, _, fs in os.walk(folder) for fn in fs)
    print(f'{plat.upper()} ({os.path.relpath(folder, lite_root)}): {len(arquivos)} itens no manifesto, total {total_bytes / (1024*1024):.2f} MiB')
"@

$pyScript | & $Python -
if ($LASTEXITCODE -ne 0) { throw "Falha ao gerar manifestos Lite." }

if ($GerarZips) {
    Write-Host "==> Gerando arquivos .zip versionados e SHA256SUMS.txt em Distribuicao/releases..."
    $ReleasesDir = Join-Path $DistRoot "releases"
    $pyZip = @"
import datetime, hashlib, json, os, zipfile

dist_root = r'$DistRoot'
rel_dir = r'$ReleasesDir'
version = r'$Version'
os.makedirs(rel_dir, exist_ok=True)

pacotes = []
sha_lines = []
for plat in ('PS1', 'PS2'):
    src_dir = os.path.join(dist_root, plat)
    zip_name = f'VektorEngineLite-{plat}-v{version}-win-x64.zip'
    zip_path = os.path.join(rel_dir, zip_name)
    with zipfile.ZipFile(zip_path, 'w', compression=zipfile.ZIP_DEFLATED, compresslevel=6) as zf:
        for r, _, fs in os.walk(src_dir):
            for fn in sorted(fs):
                full = os.path.join(r, fn)
                arc = os.path.relpath(full, src_dir).replace('\\\\', '/')
                zf.write(full, arc)
    h = hashlib.sha256()
    with open(zip_path, 'rb') as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b''):
            h.update(chunk)
    digest = h.hexdigest().lower()
    size_b = os.path.getsize(zip_path)
    sha_lines.append(f'{digest}  {zip_name}')
    pacotes.append({'plataforma': plat.lower(), 'arquivo': zip_name, 'bytes': size_b, 'sha256': digest})
    print(f'ZIP {zip_name}: {size_b / (1024*1024):.2f} MiB sha256={digest[:16]}...')

with open(os.path.join(rel_dir, 'SHA256SUMS.txt'), 'w', encoding='utf-8') as f:
    f.write('\n'.join(sha_lines) + '\n')

versao_json = {
    'schemaVersion': 1,
    'versao': version,
    'dataUtc': datetime.datetime.now(datetime.timezone.utc).strftime('%Y-%m-%dT%H:%M:%SZ'),
    'pacotes': pacotes,
}
with open(os.path.join(rel_dir, 'lite-versao.json'), 'w', encoding='utf-8') as f:
    json.dump(versao_json, f, indent=2)
"@
    $pyZip | & $Python -
    if ($LASTEXITCODE -ne 0) { throw "Falha ao gerar zips de release." }
}

Write-Host "==> Empacotamento concluído com sucesso."
