<#
.SYNOPSIS
  Bootstrap do ambiente Vektor Engine (PS1 & PS2) a partir do blueprint.
.DESCRIPTION
  Verifica pre-requisitos (.NET, Python, Git), cria pastas ignoradas,
  opcionalmente clona os repositorios open-source de referencia (-CloneRefs)
  e executa dotnet restore na solucao.
.PARAMETER SkipRestore
  Nao executa dotnet restore.
.PARAMETER ShowRefs
  Lista as toolchains e repositorios de referencia definidas em deps.manifest.json.
.PARAMETER CloneRefs
  Clona (shallow --depth 1) os repositorios de referencia com URL em deps.manifest.json.
#>
param(
    [switch]$SkipRestore,
    [switch]$ShowRefs,
    [switch]$CloneRefs
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

Write-Host "=== Vektor Engine Blueprint Bootstrap ===" -ForegroundColor Cyan

$manifestPath = Join-Path $root "deps.manifest.json"
if (-not (Test-Path $manifestPath)) {
    throw "deps.manifest.json nao encontrado em $root"
}
$manifest = Get-Content $manifestPath -Raw | ConvertFrom-Json

# 1. Verificar pre-requisitos
$missing = @()
foreach ($req in $manifest.prerequisites) {
    $cmd = ($req.checkCommand -split ' ')[0]
    if (Get-Command $cmd -ErrorAction SilentlyContinue) {
        try {
            $prevEap = $ErrorActionPreference
            $ErrorActionPreference = "Continue"
            $ver = (Invoke-Expression $req.checkCommand 2>&1 | Out-String).Trim().Split("`n")[0]
            $exitOk = ($LASTEXITCODE -eq 0 -or $null -eq $LASTEXITCODE)
            $ErrorActionPreference = $prevEap
            if ($exitOk -and $ver) {
                Write-Host "[OK] $($req.name): $ver" -ForegroundColor Green
            } else {
                Write-Host "[FALTA] $($req.name) — nao respondeu corretamente ($($req.requiredFor))" -ForegroundColor Yellow
                $missing += $req.name
            }
        } catch {
            $ErrorActionPreference = "Stop"
            Write-Host "[FALTA] $($req.name) — erro ao executar ($($req.requiredFor))" -ForegroundColor Yellow
            $missing += $req.name
        }
    } else {
        Write-Host "[FALTA] $($req.name) — $($req.requiredFor)" -ForegroundColor Yellow
        $missing += $req.name
    }
}

# 2. Criar diretorios locais ignorados pelo Git
foreach ($d in @("build","output","logs","engines/ps2/terceiros/referencias","tools/toolchains")) {
    $full = Join-Path $root $d
    if (-not (Test-Path $full)) {
        New-Item -ItemType Directory -Path $full -Force | Out-Null
    }
}

# 3. Toolchains e referencias
if ($ShowRefs -or $CloneRefs -or $true) {
    Write-Host "`n--- Toolchains externas (fora do Git) ---" -ForegroundColor Cyan
    foreach ($tc in $manifest.externalToolchains) {
        Write-Host "  * $($tc.id) [$($tc.target)]: $($tc.repo) — $($tc.notes)"
    }
    Write-Host "`n--- Repositorios de referencia opcionais ---" -ForegroundColor Cyan
    foreach ($r in $manifest.referenceRepos) {
        $dest = Join-Path $root $r.localDir
        $exists = (Test-Path $dest) -and ((Get-ChildItem $dest -Force -ErrorAction SilentlyContinue | Measure-Object).Count -gt 0)
        if ($CloneRefs -and (-not $exists) -and $r.url) {
            Write-Host "  [CLONE] $($r.name) <- $($r.url)" -ForegroundColor Cyan
            git clone --depth 1 $r.url $dest
            $exists = $true
        }
        $status = if ($exists) { "presente" } else { "ausente" }
        Write-Host "  * $($r.name) ($status) -> $($r.localDir)"
    }
}

# 4. Restaurar pacotes .NET
if (-not $SkipRestore -and (Get-Command dotnet -ErrorAction SilentlyContinue) -and (Test-Path (Join-Path $root "Ps1EngineStudio.sln"))) {
    Write-Host "`nRestaurando pacotes .NET..." -ForegroundColor Cyan
    dotnet restore Ps1EngineStudio.sln
}

if ($missing.Count -gt 0) {
    Write-Host "`nAtencao: instale os itens ausentes acima antes de compilar: $($missing -join ', ')" -ForegroundColor Yellow
    exit 1
}

Write-Host "`nBootstrap concluido. Proximo passo: dotnet build Ps1EngineStudio.sln -c Release" -ForegroundColor Green
