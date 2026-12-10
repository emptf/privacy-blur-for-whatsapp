<#
.SYNOPSIS
  Gera extension\selectors.js a partir de config\selectors.json (fonte única dos seletores).
.DESCRIPTION
  Rode sempre que alterar config\selectors.json. O teste ExtensionTests falha se os dois divergirem.
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$json = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'config\selectors.json') | ConvertFrom-Json | ConvertTo-Json -Depth 10 -Compress
$out = "// GERADO por scripts\sync-extension-selectors.ps1 a partir de config\selectors.json. Não edite.`n'use strict';`nglobalThis.WPB_SELECTORS = $json;`n"
[IO.File]::WriteAllText((Join-Path $root 'extension\selectors.js'), $out, [Text.UTF8Encoding]::new($false))
Write-Host 'extension\selectors.js atualizado.'
