# Neon com EF Core, Npgsql e Render

O mesmo modelo PostgreSQL 18 atende desenvolvimento e produção. Não há migração de dados automática entre servidores. Selecionar outro banco muda a origem dos dados. A aplicação não executa migrations ao iniciar.

## 1. Escolha o destino antes de conectar

- No painel do Neon escolha projeto, branch, banco e papel em **Connect**. Use [PostgreSQL 18](https://neon.com/docs/postgresql/postgres-version-policy) e uma branch exclusiva para desenvolvimento. Não aponte a suíte de integração ou o Compose de desenvolvimento para produção.
- Para migrations, administração e backup, desative **Connection pooling** e copie a URL direta. Para a aplicação, prefira um usuário restrito e o endpoint com `-pooler`. O [Neon explica quando usar cada endpoint](https://neon.com/docs/connect/connection-pooling).
- Se já há dados no Neon, crie uma cópia recuperável antes de alterar o esquema e ensaie em branch isolada. Confira a tabela `"__EFMigrationsHistory"` e os totais com [Verify.sql](../ops/Verify.sql). Se existem tabelas sem o histórico esperado ou migrations divergentes, pare para reconciliar o esquema.
- Se os dados estão em outro PostgreSQL, suspenda os escritores, use pg_dump custom e restaure **em uma base vazia separada** com conexão direta, pg_restore em transação única, sem importar donos ou ACLs. Confira histórico, saldos, faturas e associações antes de trocar a conexão. Preserve a origem e mantenha um backup independente. Não inicialize as tabelas antes de importar um dump que já contém o esquema. Para rollback, volte à origem somente se não houve escritas posteriores ou após reconciliação.

## 2. Configurar a conexão

Use **ConnectionStrings__DefaultConnection**. A chave anterior `ConnectionStrings__PostgreSql` é lida somente na ausência da nova. Se a chave nova estiver vazia ou inválida, a conexão falha sem recorrer à antiga. Não configure ambas.

O valor pode ser a [URL fornecida pelo Neon](https://neon.com/docs/connect/connect-from-any-app). O exemplo abaixo usa marcadores no lugar de credenciais reais.

```text
postgresql://USUARIO:SENHA_CODIFICADA@ep-exemplo-pooler.regiao.aws.neon.tech/neondb?sslmode=require&channel_binding=require
```

Também é aceito o formato nativo do [Npgsql](https://www.npgsql.org/doc/connection-string-parameters.html).

```text
Host=ep-exemplo-pooler.regiao.aws.neon.tech;Port=5432;Database=neondb;Username=USUARIO;Password=SENHA;SSL Mode=VerifyFull;Channel Binding=Require;Maximum Pool Size=15
```

Cole só o valor, sem `psql`, aspas externas ou prefixo `DATABASE_URL=`. Preserve o escape percentual da URL, inclusive em senhas com caracteres especiais. A aplicação aceita postgres:// e postgresql://, decodifica as credenciais uma vez e usa NpgsqlConnectionStringBuilder. URLs usam VerifyFull com validação do certificado e do nome DNS. Hosts *.neon.tech em formato nativo também usam VerifyFull. Não use IP no lugar do DNS do Neon. A URL admite sslmode (require, verify-ca ou verify-full), channel_binding (require ou prefer), connect_timeout e application_name. Opções desconhecidas ou repetidas são recusadas. O limite padrão da aplicação para hosts Neon é de 15 conexões por processo.

## 3. Inicializar a base com uma conexão direta

Na raiz do projeto, use PowerShell 7 com SDK .NET 10 e um terminal privado, sem transcrição. O prompt mascarado evita escrever a URL no histórico do shell. Ela fica na memória do processo e dos comandos filhos. Use apenas uma URL de administração direta nesta etapa.

```powershell
dotnet restore
dotnet tool restore
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__DefaultConnection = Read-Host 'URL direta do Neon' -MaskInput
$ef = @('--project','src/CuidadosFinanceiros.Infrastructure','--startup-project','src/CuidadosFinanceiros.Web')
dotnet ef migrations has-pending-model-changes @ef
dotnet ef migrations list @ef
$sql = Join-Path ([IO.Path]::GetTempPath()) "cuidados-$([guid]::NewGuid()).sql"
dotnet ef migrations script --idempotent -o $sql @ef
Write-Output $sql
```

Revise o arquivo antes de aplicar. O comando de comparação verifica o modelo e o snapshot. A lista consulta o histórico do banco. Para banco vazio ou atualização já ensaiada, execute uma única vez com a web e os workers parados. Não informe uma migration anterior como destino.

```powershell
dotnet ef database update @ef
dotnet ef migrations list @ef
$env:ConnectionStrings__DefaultConnection = $null
```

Confira sete migrations até SharedFinancialSpaces nesta versão. Em uma atualização, execute novamente Verify.sql no console restrito e compare com a referência anterior. Uma falha pode deixar migrations anteriores já confirmadas. Inspecione o histórico antes de repetir.

### Papel da aplicação

Use um papel SQL sem privilégios administrativos. [Papéis criados no painel Neon podem herdar neon_superuser](https://neon.com/docs/manage/roles). Com psql 18, defina os parâmetros de conexão direta do administrador e digite a senha no prompt. Use o bloco abaixo somente se cf_web ainda não existir. Ele cria uma senha temporária aleatória sem digitar a senha real no editor.

```text
DO $setup$
BEGIN
    EXECUTE format('CREATE ROLE cf_web LOGIN PASSWORD %L', gen_random_uuid()::text || gen_random_uuid()::text);
END $setup$;
\i ops/Grants.sql
```

Inicie psql a partir da raiz, por exemplo com `$env:PGSSLMODE='verify-full'` e `psql -X -W -v ON_ERROR_STOP=1 -h HOST_DIRETO -d BANCO -U MIGRADOR`. Após criar cf_web, abra Roles no Neon e escolha Reset password apenas para o novo papel cf_web. O Neon gera a senha real. Copie a URL pelo botão Connect. O comando de troca de senha do psql gera um hash que o Neon não aceita. Execute Grants.sql como dono dos objetos após cada atualização. Se o papel já existe, verifique privilégios e preserve a credencial. Guarde a senha no cofre. Nunca use a conta de migração no Render.

## 4. Rodar localmente

Para desenvolvimento, use outra branch do Neon e execute os comandos em PowerShell na raiz do projeto.

```powershell
dotnet dev-certs https --trust
$env:ConnectionStrings__DefaultConnection = Read-Host 'URL Neon do usuário da aplicação' -MaskInput
dotnet run --project src/CuidadosFinanceiros.Web --launch-profile https
```

Confira https://localhost:7142/health/ready e espere HTTP 200 com OK. Ao terminar, feche o terminal ou limpe a variável. Não grave a URL em appsettings, launchSettings, Dockerfile, código, arquivos de exemplo ou logs.

Para uma instalação privada nova, gere uma vez um UUID com `[guid]::NewGuid()` e guarde no cofre. Em um terminal local com a URL direta de cf_web para a base privada, use o mesmo UUID planejado para o Render. O comando administrativo não inicia o servidor HTTP.

```powershell
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__DefaultConnection = Read-Host 'URL direta de cf_web no destino privado' -MaskInput
$env:PrivateAccess__OwnerId = Read-Host 'UUID do proprietário'
dotnet run --project src/CuidadosFinanceiros.Web --no-launch-profile -- owner-create
$env:ConnectionStrings__DefaultConnection = $null
```

Se já há proprietário, preserve o Id confirmado do Identity e não execute owner-create. A recuperação administrativa usa owner-reset no mesmo formato. O cadastro público permanece fechado na publicação.

## 5. Preparar o Render

Antes de publicar, obtenha autorização. Um **Web Service** do Render tem login acessível pela internet. O acesso aos dados continua exigindo o proprietário. Se a própria página precisar ficar restrita a uma rede privada, mantenha o [modelo de acesso privado](publicacao-privada.md) ou configure uma barreira de acesso adicional antes de expor o serviço.

1. Use um repositório privado revisado. Escolha Docker, raiz do projeto, Dockerfile existente e estágio final web. Preserve o valor padrão de PRIVATE_PUBLISH. Não use compose.yaml ou o job local-migrate. Deixe o comando de início do Dockerfile. Desative deploys automáticos durante a preparação e não reutilize segredos de produção em previews.
2. Em **Environment**, adicione os valores abaixo no serviço. Use o campo de valor secreto do painel e evite imprimir o ambiente no build. O processo de publicação não depende da credencial para compilar.

| Variável | Valor |
|---|---|
| `ConnectionStrings__DefaultConnection` | URL de cf_web, de preferência com pooler, SSL e channel binding. |
| `PrivateAccess__OwnerId` | UUID confirmado do proprietário na mesma base. |
| `ASPNETCORE_ENVIRONMENT` e `DOTNET_ENVIRONMENT` | Production em ambas. |
| `DataProtection__KeyRingPath` | /data/keys em disco persistente gravável pelo usuário app. |
| `PrivateAccess__FamilyInvites` | Opcional. Use `true` para habilitar convites em espaços familiares do proprietário. |

3. O [Render define RENDER e RENDER_EXTERNAL_HOSTNAME](https://render.com/docs/environment-variables). A aplicação usa o hostname padrão onrender.com como host permitido e origem HTTPS. A [porta HTTP interna](https://render.com/docs/web-services) usa PORT, com padrão 10000. O Render termina TLS. Não configure TrustedProxy, ASPNETCORE_FORWARDEDHEADERS_ENABLED ou certificado PFX nessa modalidade. O modo atual usa apenas o domínio padrão. A limitação por IP pode agrupar clientes do mesmo proxy.
4. Monte um [disco persistente](https://render.com/docs/disks) em /data/keys e confira as permissões. O banco persiste no Neon independentemente do contêiner. O [plano gratuito](https://render.com/docs/free) não suporta disco persistente e pode suspender o processo por inatividade, interrompendo temporariamente os workers. Prefira serviço sempre ativo para uso contínuo.
5. Configure a sonda HTTP em /health/ready. Após autorização e publicação, valide HTTPS, HSTS, login, /conta/cadastro e /demonstracao com 404, e persistência após reinício. Se ready retornar 503, confira migrations, base, papel, DNS, CA e latência de ativação do Neon. Sondas frequentes podem manter o compute ativo.
6. Mantenha cópia externa independente e teste a recuperação. O script de backup da VPS usa socket local e não atende diretamente o Neon. Para o banco remoto, use endpoint direto e um job separado com credenciais de backup, pg_dump 18, criptografia e retenção. Não inclua o segredo no comando. Para atualizações, repita a revisão e validação da etapa 3 antes de trocar a versão. Se o esquema divergir, preserve a origem, recupere em branch separada e reconcilie alterações antes de modificar a conexão.
