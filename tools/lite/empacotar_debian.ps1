param(
    [ValidateSet("todas", "ps1", "ps2")]
    [string]$Plataforma = "todas",
    [string]$Versao = "1.0.0"
)

$ErrorActionPreference = "Stop"
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$DotnetExe = "<TEMP_DIR>\dotnet-sdk\dotnet.exe"
if (-not (Test-Path $DotnetExe)) {
    $DotnetExe = "dotnet"
}

Write-Host "=== Empacotador Universal Debian (.deb) — Vektor Engine Lite v$Versao ==="
wsl dpkg-deb --version | Select-Object -First 1

$StageWin = "<TEMP_DIR>\vektor_debian_publish"
if (Test-Path $StageWin) { Remove-Item -Recurse -Force $StageWin }
New-Item -ItemType Directory -Force -Path $StageWin | Out-Null

$ReleaseDir = Join-Path $RepoRoot "VektorEngineLite\Distribuicao\releases"
New-Item -ItemType Directory -Force -Path $ReleaseDir | Out-Null

# Gera ícone PNG 256x256 limpo para /usr/share/icons/hicolor/256x256/apps/
$IconPng = Join-Path $StageWin "vektor_icon_256.png"
$IcoSrc = Join-Path $RepoRoot "src\Ps1Engine.Studio\Assets\app.ico"
@'
import sys, struct, zlib

out_png = sys.argv[1]
w, h = 256, 256
rows = []
for y in range(h):
    row = bytearray([0])
    for x in range(w):
        dx, dy = x - 128, y - 128
        r2 = dx*dx + dy*dy
        if r2 > 120*120:
            row.extend((17, 17, 27, 0))
        elif r2 > 112*112:
            row.extend((137, 180, 250, 255))
        else:
            # Simbolo V estilizado em azul/verde Catppuccin sobre fundo escuro
            in_v = (abs(dx) - (160 - y)*0.38)
            if 56 <= y <= 196 and -14 <= in_v <= 14:
                row.extend((166, 227, 161, 255) if x >= 128 else (137, 180, 250, 255))
            else:
                row.extend((24, 24, 37, 255))
    rows.append(bytes(row))

raw = b"".join(rows)
def chunk(tag, data):
    return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xffffffff)

png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")
open(out_png, "wb").write(png)
print("Icone PNG 256x256 gerado:", out_png, len(png), "bytes")
'@ | C:\Python314\python.exe - $IconPng

# Publica CLI linux-x64 uma vez (usado em ambos os pacotes)
$CliOut = Join-Path $StageWin "cli_linux"
Write-Host "-> Publicando ps1cli (linux-x64 self-contained)..."
& $DotnetExe publish (Join-Path $RepoRoot "src\Ps1Engine.Cli\Ps1Engine.Cli.csproj") -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=false -o $CliOut --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "Falha ao publicar ps1cli linux-x64" }

if ($Plataforma -in @("todas", "ps1")) {
    $Ps1Pub = Join-Path $StageWin "ps1_app"
    Write-Host "-> Publicando PS1VektorStudioLite (linux-x64 self-contained)..."
    & $DotnetExe publish (Join-Path $RepoRoot "src\Ps1Engine.EntradaPs1Lite\Ps1Engine.EntradaPs1Lite.csproj") -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=false -o $Ps1Pub --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "Falha ao publicar PS1VektorStudioLite linux-x64" }

    # Mescla ps1cli + bin_para_vcd.py + cdrom_master.py + templates + docs + TODOS os recursos multiplataforma
    New-Item -ItemType Directory -Force -Path (Join-Path $Ps1Pub "bin") | Out-Null
    Copy-Item -Force (Join-Path $CliOut "*") (Join-Path $Ps1Pub "bin")
    foreach ($bf in @("cdrom_master.py", "bin_para_vcd.py")) {
        $bp = Join-Path $RepoRoot "tools\$bf"
        if (Test-Path $bp) { Copy-Item -Force $bp (Join-Path $Ps1Pub "bin\$bf") }
    }

    $ps1LiteSrc = Join-Path $RepoRoot "VektorEngineLite\PS1"
    foreach ($sub in @("templates", "include", "lib", "docs")) {
        $s = Join-Path $ps1LiteSrc $sub
        if (Test-Path $s) {
            Copy-Item -Recurse -Force $s (Join-Path $Ps1Pub $sub)
        }
    }
    foreach ($md in @("README.md", "LEIAME.txt", "LICENSES_THIRD_PARTY.md")) {
        $f = Join-Path $ps1LiteSrc $md
        if (Test-Path $f) { Copy-Item -Force $f (Join-Path $Ps1Pub $md) }
    }
    # Copia todas as ferramentas/assets independentes de SO (fonts, ia_workers, soundfonts, openbios, apk v1.9, captura, etc.)
    foreach ($tSub in @("fonts", "ia_workers", "soundfonts", "openbios", "texture_packs", "modelos_padrao", "biblioteca", "sprites", "captura_pc", "captura_webcam", "fotogrametria_setup", "ps2_captura_android")) {
        $ts = Join-Path $ps1LiteSrc "tools\$tSub"
        if (Test-Path $ts) {
            $td = Join-Path $Ps1Pub "tools\$tSub"
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $td) | Out-Null
            Copy-Item -Recurse -Force $ts $td
        }
    }
    foreach ($ps1Py in @("diario_cartao.py", "glb_para_ps1.py", "gen_font.py", "origem_assets.py", "relatorio_entrega.py")) {
        $sp = Join-Path $RepoRoot "tools\$ps1Py"
        if (Test-Path $sp) { Copy-Item -Force $sp (Join-Path $Ps1Pub "tools\$ps1Py") }
    }
    # Remove qualquer .exe residual de templates/ferramentas Windows
    Get-ChildItem -Path $Ps1Pub -Recurse -Filter "*.exe" | Remove-Item -Force
}

if ($Plataforma -in @("todas", "ps2")) {
    $Ps2Pub = Join-Path $StageWin "ps2_app"
    Write-Host "-> Publicando PS2VektorStudioLite (linux-x64 self-contained)..."
    & $DotnetExe publish (Join-Path $RepoRoot "src\Ps1Engine.EntradaPs2Lite\Ps1Engine.EntradaPs2Lite.csproj") -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=false -o $Ps2Pub --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "Falha ao publicar PS2VektorStudioLite linux-x64" }

    $SrvOut = Join-Path $StageWin "srv_linux"
    Write-Host "-> Publicando ps2servidor (linux-x64 self-contained)..."
    & $DotnetExe publish (Join-Path $RepoRoot "src\Ps2Servidor\Ps2Servidor.csproj") -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=false -o $SrvOut --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "Falha ao publicar ps2servidor linux-x64" }

    New-Item -ItemType Directory -Force -Path (Join-Path $Ps2Pub "bin") | Out-Null
    Copy-Item -Force (Join-Path $CliOut "*") (Join-Path $Ps2Pub "bin")
    Copy-Item -Force (Join-Path $SrvOut "*") (Join-Path $Ps2Pub "bin")

    $ps2LiteSrc = Join-Path $RepoRoot "VektorEngineLite\PS2"
    foreach ($sub in @("templates", "include", "lib", "docs")) {
        $s = Join-Path $ps2LiteSrc $sub
        if (Test-Path $s) {
            Copy-Item -Recurse -Force $s (Join-Path $Ps2Pub $sub)
        }
    }
    # Copia todas as ferramentas/assets independentes de SO do PS2 (inclui app-release.apk v1.9, ps2link, ulaunchelf, ia_workers, soundfonts, captura, blender, etc.)
    foreach ($tSub in @("fonts", "ia_workers", "soundfonts", "texture_packs", "modelos_padrao", "sprites", "captura_pc", "captura_webcam", "blender", "ps2_lua", "ps2_opl_arte", "ps2_musica", "ps2_personagem", "ps2_setup", "fotogrametria_setup", "ps2_captura_android")) {
        $ts = Join-Path $ps2LiteSrc "tools\$tSub"
        if (Test-Path $ts) {
            $td = Join-Path $Ps2Pub "tools\$tSub"
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $td) | Out-Null
            Copy-Item -Recurse -Force $ts $td
        }
    }
    foreach ($pSub in @("ps2link", "ulaunchelf")) {
        $ps = Join-Path $ps2LiteSrc "tools\ps2\$pSub"
        if (Test-Path $ps) {
            $pd = Join-Path $Ps2Pub "tools\ps2\$pSub"
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $pd) | Out-Null
            Copy-Item -Recurse -Force $ps $pd
        }
    }
    foreach ($ps2Py in @("modelos_proprios.py", "texturas_ps2.py", "ps2_seriais.py", "origem_assets.py", "relatorio_entrega.py")) {
        $sp = Join-Path $RepoRoot "tools\$ps2Py"
        if (Test-Path $sp) { Copy-Item -Force $sp (Join-Path $Ps2Pub "tools\$ps2Py") }
    }
    foreach ($md in @("README.md", "LEIAME.txt", "LICENSES_THIRD_PARTY.md")) {
        $f = Join-Path $ps2LiteSrc $md
        if (Test-Path $f) { Copy-Item -Force $f (Join-Path $Ps2Pub $md) }
    }
    Get-ChildItem -Path $Ps2Pub -Recurse -Filter "*.exe" | Remove-Item -Force
}

# Garante LF puro no script WSL antes de invocar bash
$ShWin = Join-Path $PSScriptRoot "montar_deb_wsl.sh"
$shTxt = [System.IO.File]::ReadAllText($ShWin).Replace("`r`n", "`n")
[System.IO.File]::WriteAllText($ShWin, $shTxt, (New-Object System.Text.UTF8Encoding($false)))

$wslScript = (wsl wslpath -a ($ShWin.Replace('\', '/'))).Trim()
$wslStage  = (wsl wslpath -a ($StageWin.Replace('\', '/'))).Trim()
$wslOutDir = (wsl wslpath -a ($ReleaseDir.Replace('\', '/'))).Trim()

wsl bash $wslScript $Plataforma $Versao $wslStage $wslOutDir
if ($LASTEXITCODE -ne 0) { throw "Falha ao montar pacotes .deb no WSL" }

# Atualiza SHA256SUMS.txt com todos os artefatos de release (.zip e .deb)
$shaLines = @()
Get-ChildItem -Path $ReleaseDir -File | Where-Object { $_.Extension -in @(".zip", ".deb") } | Sort-Object Name | ForEach-Object {
    $h = (Get-FileHash -Algorithm SHA256 $_.FullName).Hash.ToLowerInvariant()
    $shaLines += "$h  $($_.Name)"
}
[System.IO.File]::WriteAllLines((Join-Path $ReleaseDir "SHA256SUMS.txt"), $shaLines, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "=== Pacotes Debian (.deb) e SHA256SUMS.txt prontos em $ReleaseDir ==="
Get-Content (Join-Path $ReleaseDir "SHA256SUMS.txt")
