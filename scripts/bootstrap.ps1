<#
.SYNOPSIS
  Bootstrap do ambiente Vektor Engine (PS1 & PS2) a partir do blueprint.
.DESCRIPTION
  Verifica pre-requisitos (.NET, Python, Git), opcionalmente orienta/baixa
  referencias externas e executa dotnet restore na solucao.
.PARAMETER SkipRestore
  Nao executa dotnet restore.
.PARAMETER ShowRefs
  Lista os repositorios de referencia e toolchains definidas em deps.manifest.json.
#>
param(
    [switch]$SkipRestore,
    [switch]$ShowRefs
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

Write-Host "=== Vektor Engine Blueprint Bootstrap ===" -ForegroundColor Cyan

# 1. Ler manifesto
$manifestPath = Join-Path $root "deps.manifest.json"
if (-not (Test-Path $manifestPath)) {
    throw "deps.manifest.json nao encontrado em $root"
}
$manifest = Get-Content $manifestPath -Raw | ConvertFrom-Json

# 2. Verificar pre-requisitos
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

# 3. Criar diretorios locais ignorados pelo Git (se ainda nao existirem)
foreach ($d in @("build","output","logs","engines/ps2/terceiros/referencias","tools/toolchains")) {
    $full = Join-Path $root $d
    if (-not (Test-Path $full)) {
        New-Item -ItemType Directory -Path $full -Force | Out-Null
    }
}

# 4. Listar referencias externas e toolchains
if ($ShowRefs -or $true) {
    Write-Host "`n--- Toolchains externas (fora do Git) ---" -ForegroundColor Cyan
    foreach ($tc in $manifest.externalToolchains) {
        Write-Host "  * $($tc.id) [$($tc.target)]: $($tc.notes)"
    }
    Write-Host "`n--- Repositorios de referencia opcionais ---" -ForegroundColor Cyan
    foreach ($r in $manifest.referenceRepos) {
        $exists = Test-Path (Join-Path $root $r.localDir)
        $status = if ($exists) { "presente" } else { "ausente" }
        Write-Host "  * $($r.name) ($status) -> $($r.localDir)"
    }
}

# 5. Restaurar pacotes .NET
if (-not $SkipRestore -and (Get-Command dotnet -ErrorAction SilentlyContinue) -and (Test-Path (Join-Path $root "Ps1EngineStudio.sln"))) {
    Write-Host "`nRestaurando pacotes .NET..." -ForegroundColor Cyan
    dotnet restore Ps1EngineStudio.sln
}

if ($missing.Count -gt 0) {
    Write-Host "`nAtencao: instale os itens ausentes acima antes de compilar: $($missing -join ', ')" -ForegroundColor Yellow
    exit 1
}

Write-Host "`nBootstrap concluido. Proximo passo: dotnet build Ps1EngineStudio.sln -c Release" -ForegroundColor Green
