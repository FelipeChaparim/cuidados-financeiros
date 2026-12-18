#requires -Version 7.2
param([Parameter(Mandatory)][string]$Directory)
$ErrorActionPreference = 'Stop'
if (!$env:PGHOST -or !$env:PGUSER -or !$env:PGDATABASE -or $env:PGSSLMODE -ne 'verify-full') {
    throw 'Defina PGHOST, PGUSER, PGDATABASE e PGSSLMODE=verify-full.'
}
$folder = Get-Item -LiteralPath $Directory
if (!$folder.PSIsContainer) { throw 'Informe uma pasta protegida existente.' }
$name = 'cf-' + [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssZ') + '-' + [guid]::NewGuid().ToString('N')
$file = Join-Path $folder.FullName "$name.dump"
pg_dump --no-password --format=custom --file=$file
if ($LASTEXITCODE) { throw 'Falha no dump. Não use o arquivo incompleto.' }
pg_restore --list $file | Out-Null
if ($LASTEXITCODE) { throw 'Índice do backup inválido.' }
(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash | Set-Content -LiteralPath "$file.sha256" -Encoding ascii
$file
