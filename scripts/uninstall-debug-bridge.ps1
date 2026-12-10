<#
.SYNOPSIS
  Restaura o Registro alterado pelo WhatsApp Privacy Blur (somente as entradas que ele criou/alterou).
.DESCRIPTION
  Executa WhatsAppPrivacyBlur.exe --elevated-restore-bridge com UAC, usando o backup em
  %LOCALAPPDATA%\WhatsAppPrivacyBlur\registry-backup.json. Valores preexistentes voltam exatamente como eram;
  valores alterados por outros programas depois da gravação NÃO são sobrescritos.
  A porta de depuração já aberta só fecha quando o WhatsApp for reiniciado.
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'

$exe = Join-Path (Split-Path $PSScriptRoot -Parent) 'WhatsAppPrivacyBlur.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw "WhatsAppPrivacyBlur.exe não encontrado em $exe" }

$p = Start-Process -FilePath $exe -ArgumentList '--elevated-restore-bridge' -Verb RunAs -Wait -PassThru
switch ($p.ExitCode) {
    0 { Write-Host 'Registro restaurado. Reinicie o WhatsApp para fechar a porta de depuração.' }
    6 { Write-Warning 'Restaurado, mas um valor foi alterado por outro programa e foi mantido. Veja o log técnico.' }
    default { Write-Error "Falha (código $($p.ExitCode)). Veja %LOCALAPPDATA%\WhatsAppPrivacyBlur\logs\app.log" }
}

Write-Host 'Verifique depois de reiniciar o WhatsApp (sem saída = porta fechada):'
Write-Host '  Get-NetTCPConnection -LocalPort 9222 -State Listen -ErrorAction SilentlyContinue'
exit $p.ExitCode
