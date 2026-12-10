<#
.SYNOPSIS
  Testa, publica (self-contained, single-file, win-x64) e gera o ZIP de distribuição em dist\.
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    dotnet test WhatsAppPrivacyBlur.slnx -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'Testes falharam; publicação cancelada.' }

    $publish = Join-Path $root 'dist\publish'
    if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
    dotnet publish src\WhatsAppPrivacyBlur.App -c Release -r win-x64 --self-contained true `
        /p:PublishSingleFile=true /p:DebugType=none -o $publish -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish falhou.' }

    $version = (Get-Item (Join-Path $publish 'WhatsAppPrivacyBlur.exe')).VersionInfo.ProductVersion -replace '\+.*$', ''
    $name = "WhatsAppPrivacyBlur-$version-win-x64"
    $stage = Join-Path $root "dist\$name"
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    New-Item -ItemType Directory -Force (Join-Path $stage 'docs'), (Join-Path $stage 'scripts') | Out-Null

    Copy-Item (Join-Path $publish 'WhatsAppPrivacyBlur.exe') $stage
    Copy-Item README.md $stage
    Copy-Item docs\SECURITY.md, docs\TROUBLESHOOTING.md (Join-Path $stage 'docs')
    Copy-Item scripts\install-debug-bridge.ps1, scripts\uninstall-debug-bridge.ps1 (Join-Path $stage 'scripts')

    $zip = Join-Path $root "dist\$name.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    Compress-Archive -Path $stage -DestinationPath $zip
    $hash = (Get-FileHash $zip -Algorithm SHA256).Hash
    "$hash  $name.zip" | Set-Content (Join-Path $root "dist\$name.zip.sha256") -Encoding ascii

    Write-Host "Pacote: $zip"
    Write-Host "SHA-256: $hash"

    # Extensão do Chrome/Edge (sem a pasta de testes).
    $extVersion = (Get-Content -Raw extension\manifest.json | ConvertFrom-Json).version
    $extName = "privacy-blur-extension-$extVersion"
    $extStage = Join-Path $root "dist\$extName"
    if (Test-Path $extStage) { Remove-Item $extStage -Recurse -Force }
    Copy-Item extension $extStage -Recurse
    Remove-Item (Join-Path $extStage 'tests') -Recurse -Force
    $extZip = Join-Path $root "dist\$extName.zip"
    if (Test-Path $extZip) { Remove-Item $extZip -Force }
    Compress-Archive -Path (Join-Path $extStage '*') -DestinationPath $extZip
    $extHash = (Get-FileHash $extZip -Algorithm SHA256).Hash
    "$extHash  $extName.zip" | Set-Content (Join-Path $root "dist\$extName.zip.sha256") -Encoding ascii
    Write-Host "Extensão: $extZip"
    Write-Host "SHA-256: $extHash"
}
finally {
    Pop-Location
}
