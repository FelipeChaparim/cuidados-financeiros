#requires -Version 7.2
param([Parameter(Mandatory)][string]$File)
$ErrorActionPreference = 'Stop'
if (!$env:PGHOST -or !$env:PGUSER -or $env:PGSSLMODE -ne 'verify-full') {
    throw 'Defina PGHOST, PGUSER e PGSSLMODE=verify-full no servidor de recuperação.'
}
$archive = (Get-Item -LiteralPath $File).FullName
$expected = (Get-Content -LiteralPath "$archive.sha256" -Raw).Trim()
if ($expected -ne (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash) {
    throw 'SHA-256 divergente.'
}
$target = 'cf_restore_' + [guid]::NewGuid().ToString('N')
createdb --no-password --maintenance-db=postgres --template=template0 $target
if ($LASTEXITCODE) { throw 'Não foi possível criar uma base nova.' }
pg_restore --no-password --exit-on-error --single-transaction --no-owner --no-privileges --dbname=$target $archive
if ($LASTEXITCODE) { throw "Falha ao restaurar em $target. Mantenha isolada para diagnóstico." }
$target
