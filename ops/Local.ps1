#requires -Version 7.2
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
$folder = '.local/compose'
New-Item -ItemType Directory -Force $folder | Out-Null
if (!(Test-Path "$folder/local.env")) {
    if (Test-Path "$folder/local.pfx") { throw 'Já existe um certificado sem arquivo de configuração.' }
    $db = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    $cert = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    dotnet dev-certs https --export-path "$folder/local.pfx" --password $cert --trust
    if ($LASTEXITCODE) { throw 'Falha ao exportar certificado HTTPS de desenvolvimento.' }
    @("CF_DB_PASSWORD=$db","CF_CERT_PASSWORD=$cert") | Set-Content "$folder/local.env" -Encoding ascii
}
if (!(Test-Path "$folder/local.pfx")) { throw 'Recupere o certificado HTTPS local.' }
docker compose --env-file "$folder/local.env" config --quiet
if ($LASTEXITCODE) { throw 'Compose inválido.' }
docker compose --env-file "$folder/local.env" up --build -d
if ($LASTEXITCODE) { throw 'Falha ao iniciar o ambiente local.' }
