# Prepara o ambiente de build da Vektor Engine na sessão ATUAL do PowerShell.
# Uso:  . .\tools\env.ps1
# Não altera o PATH do sistema, só o desta sessão.

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Add-ToPathIfExists([string]$dir) {
    if (Test-Path $dir) {
        if (-not ($env:PATH -split ';' | Where-Object { $_ -eq $dir })) { $env:PATH = "$dir;$env:PATH" }
        return $true
    }
    Write-Warning "Diretório não encontrado: $dir"
    return $false
}

$mipsLocal = Join-Path $PSScriptRoot 'toolchains\ps1\bin'
$mipsBin = if ($env:PS1_GCC_BIN) { $env:PS1_GCC_BIN } elseif (Test-Path $mipsLocal) { $mipsLocal } else { Join-Path $env:USERPROFILE 'Downloads\gcc-mipsel-none-elf-12.3.0-windows\bin' }
$null = Add-ToPathIfExists $mipsBin
$null = Add-ToPathIfExists 'C:\w64devkit\bin'
$null = Add-ToPathIfExists (Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet')

$env:PS1_GCC_BIN = $mipsBin
$env:PS1_DUCKSTATION = Join-Path $env:LOCALAPPDATA 'Programs\DuckStation\duckstation-qt-x64-ReleaseLTCG.exe'
$env:PS1_BIOS = Join-Path $root 'bios\SCPH1001.BIN'
$env:DOTNET_ROOT = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'

Write-Host "Vektor Engine: ambiente configurado (raiz: $root)"
