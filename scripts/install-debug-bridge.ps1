<#
.SYNOPSIS
  Habilita a depuração local (127.0.0.1) do WebView2 SOMENTE para o WhatsApp Desktop detectado.
.DESCRIPTION
  Alternativa ao menu da bandeja. Executa WhatsAppPrivacyBlur.exe --elevated-enable-bridge <porta> com UAC.
  O executável valida o WhatsApp em execução, grava apenas o valor do(s) executável(is) detectado(s) e salva
  o estado anterior em %LOCALAPPDATA%\WhatsAppPrivacyBlur\registry-backup.json antes de alterar.
  AVISO: enquanto a porta estiver ativa, programas da sua conta do Windows podem controlar o WhatsApp por ela.
#>
[CmdletBinding()]
param(
    [ValidateRange(1024, 65535)]
    [int]$Port = 9222
)
$ErrorActionPreference = 'Stop'

$exe = Join-Path (Split-Path $PSScriptRoot -Parent) 'WhatsAppPrivacyBlur.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw "WhatsAppPrivacyBlur.exe não encontrado em $exe" }

Write-Warning 'Enquanto a porta de depuração estiver ativa, qualquer programa executado na sua conta do Windows poderá controlar o WhatsApp por ela (o acesso pela rede é bloqueado).'
$answer = Read-Host "Gravar a política do WebView2 para o WhatsApp na porta $Port? [s/N]"
if ($answer -ne 's') { Write-Host 'Cancelado.'; exit 1 }

$p = Start-Process -FilePath $exe -ArgumentList '--elevated-enable-bridge', $Port -Verb RunAs -Wait -PassThru
switch ($p.ExitCode) {
    0 { Write-Host 'Configurado. Reinicie o WhatsApp para ativar a depuração local.' }
    2 { Write-Error 'WhatsApp Desktop não está em execução; abra-o e tente novamente.' }
    6 { Write-Error 'Já existe configuração de depuração de outro programa; nada foi alterado. Veja o log técnico.' }
    default { Write-Error "Falha (código $($p.ExitCode)). Veja %LOCALAPPDATA%\WhatsAppPrivacyBlur\logs\app.log" }
}
exit $p.ExitCode
