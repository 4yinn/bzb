<#
.SYNOPSIS
    Gera pacotes de release do Bzb.App para cada sistema operacional e arquitetura.

.DESCRIPTION
    Publica o projeto src/app/Bzb.App.csproj para os alvos especificados (Windows, Linux e macOS),
    aplicando a versão informada e compactando cada saída em arquivos .zip dentro do diretório de saída.

.EXAMPLE
    .\scripts\publish-release.ps1 -Version 1.0.0

.EXAMPLE
    .\scripts\publish-release.ps1 -Version 1.2.0 -Targets win-x64,linux-x64 -SkipTests
#>
[CmdletBinding()]
param(
    [Parameter()]
    [string]$Version = "1.0.0",

    [Parameter()]
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",

    [Parameter()]
    [ValidateSet("win-x64", "win-arm64", "linux-x64", "linux-arm64", "osx-x64", "osx-arm64")]
    [string[]]$Targets = @("win-x64", "win-arm64", "linux-x64", "linux-arm64", "osx-x64", "osx-arm64"),

    [Parameter()]
    [string]$OutputDir = "dist",

    [Parameter()]
    [bool]$SelfContained = $true,

    [Parameter()]
    [bool]$SingleFile = $true,

    [Parameter()]
    [switch]$SkipTests
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$appProject = Join-Path $repoRoot "src\app\Bzb.App.csproj"
$solutionPath = Join-Path $repoRoot "bzb.slnx"
$resolvedOutputDir = if ([System.IO.Path]::IsPathRooted($OutputDir)) {
    $OutputDir
} else {
    Join-Path $repoRoot $OutputDir
}

if (-not (Test-Path $appProject)) {
    throw "Projeto não encontrado: $appProject"
}

function Get-TargetFrameworkForRid {
    param([Parameter(Mandatory)][string]$Rid)

    if ($Rid -like "win-*") {
        return "net11.0-windows10.0.19041.0"
    }

    if ($Rid -like "osx-*") {
        return "net11.0-macos"
    }

    return "net11.0"
}

Write-Host "=== Bzb Release Builder ===" -ForegroundColor Cyan
Write-Host "Versão:        $Version"
Write-Host "Configuração:  $Configuration"
Write-Host "Alvos:         $($Targets -join ', ')"
Write-Host "SelfContained: $SelfContained"
Write-Host "SingleFile:    $SingleFile"
Write-Host "Saída:         $resolvedOutputDir"
Write-Host ""

if (-not $SkipTests) {
    Write-Host "Executando testes..." -ForegroundColor Yellow
    & dotnet test $solutionPath -c $Configuration
    if ($LASTEXITCODE -ne 0) {
        throw "Os testes falharam. Geração de release cancelada."
    }
    Write-Host ""
}

if (-not (Test-Path $resolvedOutputDir)) {
    New-Item -ItemType Directory -Path $resolvedOutputDir -Force | Out-Null
}

$selfContainedValue = if ($SelfContained) { "true" } else { "false" }
$singleFileValue = if ($SingleFile) { "true" } else { "false" }
$results = @()

foreach ($rid in $Targets) {
    $tfm = Get-TargetFrameworkForRid -Rid $rid
    $publishDir = Join-Path $resolvedOutputDir "$Version\$rid"
    $archivePath = Join-Path $resolvedOutputDir "bzb-$Version-$rid.zip"

    Write-Host "Publicando para $rid ($tfm)..." -ForegroundColor Cyan

    if (Test-Path $publishDir) {
        Remove-Item -Path $publishDir -Recurse -Force
    }
    if (Test-Path $archivePath) {
        Remove-Item -Path $archivePath -Force
    }

    $publishArgs = @(
        "publish", $appProject,
        "-c", $Configuration,
        "-r", $rid,
        "-p:BzbPlatformTargetFramework=$tfm",
        "-p:Version=$Version",
        "-p:SelfContained=$selfContainedValue",
        "-p:PublishSingleFile=$singleFileValue",
        "-p:IncludeNativeLibrariesForSelfExtract=true",
        "-p:DebugType=None",
        "-p:DebugSymbols=false",
        "-p:EnableWindowsTargeting=true",
        "-o", $publishDir
    )

    & dotnet @publishArgs
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "Falha ao publicar para $rid ($tfm)."
        $results += [PSCustomObject]@{
            Target  = $rid
            Tfm     = $tfm
            Status  = "Falhou"
            Package = ""
        }
        continue
    }

    Compress-Archive -Path (Join-Path $publishDir "*") -DestinationPath $archivePath -Force
    Write-Host "Pacote gerado: $archivePath" -ForegroundColor Green

    $results += [PSCustomObject]@{
        Target  = $rid
        Tfm     = $tfm
        Status  = "OK"
        Package = $archivePath
    }
}

Write-Host ""
Write-Host "=== Resumo ===" -ForegroundColor Cyan
$results | Format-Table -AutoSize

$failed = @($results | Where-Object { $_.Status -ne "OK" })
if ($failed.Count -gt 0) {
    Write-Warning "$($failed.Count) alvo(s) falharam. Nota: alvos macOS (net11.0-macos) exigem o workload macos ou build em ambiente macOS."
    exit 1
}
