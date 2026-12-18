#requires -Version 7.4
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Set-Location (Join-Path $PSScriptRoot '..')
$previous = @($env:ASPNETCORE_ENVIRONMENT, $env:DOTNET_ENVIRONMENT, $env:ConnectionStrings__DefaultConnection)
try {
    $env:DOTNET_ENVIRONMENT = $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $env:ConnectionStrings__DefaultConnection = 'Host=localhost;Database=design'
    $version = 'cuidados-' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')
    $out = "artifacts/$version"
    New-Item -ItemType Directory -Path $out | Out-Null
    $ef = @('--project','src/CuidadosFinanceiros.Infrastructure','--startup-project','src/CuidadosFinanceiros.Web','--configuration','Release','--no-build')
    dotnet build src/CuidadosFinanceiros.Web -c Release --no-restore
    dotnet ef migrations has-pending-model-changes @ef
    dotnet ef migrations script --idempotent -o "$out/schema.sql" @ef
    dotnet publish src/CuidadosFinanceiros.Web -c Release --no-restore -p:PrivatePublish=true -p:UseAppHost=false -o "$out/web"
    $dll = [IO.File]::ReadAllBytes((Resolve-Path "$out/web/CuidadosFinanceiros.Web.dll"))
    if ([Text.Encoding]::ASCII.GetString($dll).Contains('DemoCatalog') -or
        [Text.Encoding]::Unicode.GetString($dll).Contains('Supermercado Vila')) { throw 'Catálogo de demonstração incluído.' }
    if (Get-ChildItem "$out/web" -Force -Recurse | Where-Object Name -Match '(^\.local|^\.env|^appsettings\..+\.json|^secrets\.json|\.(key|pem|pgpass|pfx|crt|env|eml|dump|backup))$') {
        throw 'Conteúdo privado ou configuração local no pacote.'
    }
    New-Item -ItemType Directory "$out/ops/private" | Out-Null
    Copy-Item ops/Verify.sql,ops/Grants.sql "$out/ops/"
    foreach ($name in 'backup.sh','cuidados.service','cuidados-backup.service','cuidados-backup.timer','web.env.example','backup.env.example') {
        Copy-Item "ops/private/$name" "$out/ops/private/"
    }
    $archive = "artifacts/$version.zip"
    Compress-Archive -Path "$out/*" -DestinationPath $archive
    $digest = (Get-FileHash $archive).Hash.ToLowerInvariant()
    "$digest  $version.zip" | Set-Content "$archive.sha256" -Encoding ascii
    Write-Output "$archive $digest"
} finally {
    $env:ASPNETCORE_ENVIRONMENT, $env:DOTNET_ENVIRONMENT, $env:ConnectionStrings__DefaultConnection = $previous
}
