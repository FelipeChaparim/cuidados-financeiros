# Instalação, publicação e recuperação

Em Production e Staging siga também o [guia privado](publicacao-privada.md). O identificador do proprietário é obrigatório. A criação e a recuperação da conta passam pelo console. O Compose local continua em Development para testes de colaboração.

Para o PostgreSQL gerenciado siga [Neon e Render](neon-render.md). A variável `ConnectionStrings__DefaultConnection` tem prioridade sobre a chave anterior. Use apenas uma em cada ambiente.

Todos os exemplos partem da raiz do repositório em PowerShell 7.2 ou posterior. Execute cada etapa somente após sucesso da anterior. Para interromper comandos nativos com erro em PowerShell 7.4+, use `$ErrorActionPreference = 'Stop'` e `$PSNativeCommandUseErrorActionPreference = $true`. Em versões anteriores confira `$LASTEXITCODE` após cada comando. Não cole senhas em comandos, tickets ou arquivos do projeto.

## Desenvolvimento com Docker no Windows

1. Instale o [SDK .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0), [PowerShell](https://learn.microsoft.com/powershell/scripting/install/installing-powershell-on-windows) e [Docker Desktop](https://docs.docker.com/desktop/setup/install/windows-install/). Ative contêineres Linux. Confira `dotnet --version` (10.0.x), `docker version` (cliente e servidor) e `docker compose version` (v2 ou posterior). Reserve a porta 7142. Libere a leitura dos registros MCR, Docker Hub e NuGet para o build.
2. Use um perfil privado. Rode o bloco abaixo e aceite a confiança no certificado **de desenvolvimento** do .NET somente na estação local. O script cria senhas aleatórias na primeira execução e reutiliza `.local/compose/local.env` e `local.pfx`. Restrinja essa pasta ao seu usuário. O Docker local consegue inspecionar as variáveis. Não use dados reais aqui.

```powershell
./ops/Local.ps1
$dc = @('compose','--env-file','.local/compose/local.env')
docker @dc ps -a
Invoke-RestMethod https://localhost:7142/health/ready
```

3. Espere `db` saudável, `migrate` encerrado com código 0, `web` em execução e a resposta `OK`. O banco fica na rede privada do Compose. Apenas o HTTPS em loopback é publicado. O job aplica o SQL idempotente antes do servidor web. Desenvolvimento usa um usuário local único e conexão interna sem TLS.
4. Abra [cadastro](https://localhost:7142/conta/cadastro), use um endereço de teste e senha de pelo menos 12 caracteres. Copie a caixa local com `docker @dc cp web:/data/mail/. .local/compose/`. Abra o arquivo .eml mais recente num leitor de correio, siga o link e confirme na página. Entre em [login](https://localhost:7142/conta/entrar) e verifique o espaço pessoal vazio. Não compartilhe links ou mensagens. Nenhum SMTP externo é usado.
5. Pare com `docker @dc stop`. Execute `./ops/Local.ps1` novamente para iniciar ou reconstruir. Preserve os volumes `database`, `keys` e `mail`, o nome do projeto e as senhas. O [volume do PostgreSQL 18](https://github.com/docker-library/docs/blob/master/postgres/content.md) fica em `/var/lib/postgresql`. Perder o arquivo de ambiente exige recuperar as credenciais originais do volume. Não apague volumes para resolver erros. Em nova sessão redefina `$dc` como acima.

## Desenvolvimento sem Docker

Instale o SDK, PowerShell e [PostgreSQL 18](https://www.postgresql.org/download/) com ferramentas cliente no PATH. Inicie um servidor local restrito a loopback com autenticação SCRAM. Com uma conta administrativa local, crie um usuário e uma base novos. Os comandos pedem senhas interativamente.

```powershell
createuser -h localhost -U postgres --login --pwprompt cf_dev
createdb -h localhost -U postgres --owner=cf_dev cuidados_dev
dotnet dev-certs https --trust
dotnet restore
dotnet tool restore
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ConnectionStrings__DefaultConnection = 'Host=localhost;Database=cuidados_dev;Username=cf_dev;SSL Mode=Prefer'
$env:PGPASSWORD = Read-Host 'Senha local de cf_dev' -MaskInput
$ef = @('--project','src/CuidadosFinanceiros.Infrastructure','--startup-project','src/CuidadosFinanceiros.Web')
dotnet ef database update @ef
dotnet run --project src/CuidadosFinanceiros.Web --launch-profile https
```

Use o mesmo fluxo de cadastro, abrindo o .eml em `src/CuidadosFinanceiros.Web/.local/mail`. As chaves ficam em `.local/keys` dentro do projeto Web. Encerre com Ctrl+C e feche o terminal para descartar as variáveis. O modo de demonstração vem desligado. Não ative em instalações compartilhadas.

## Gerar uma versão

Em checkout limpo, com SDK 10 atualizado, rede para NuGet e sem credenciais de produção, use uma pasta exclusiva por versão. O ambiente de design gera SQL sem abrir a base. Para a suíte completa forneça via cofre a variável `CUIDADOSFINANCEIROS_TEST_POSTGRES` com string Npgsql para uma base administrativa em PostgreSQL 18 **dedicado aos testes**, com permissão de criar bases. As fixtures removem apenas as próprias bases aleatórias. Testes ignorados impedem aprovar a versão.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ConnectionStrings__DefaultConnection = 'Host=localhost;Database=design'
$out = "artifacts/$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory $out
dotnet restore
dotnet tool restore
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
$ef = @('--project','src/CuidadosFinanceiros.Infrastructure','--startup-project','src/CuidadosFinanceiros.Web','--configuration','Release','--no-build')
dotnet ef migrations has-pending-model-changes @ef
dotnet ef migrations script --idempotent -o "$out/schema.sql" @ef
dotnet publish src/CuidadosFinanceiros.Web -c Release --no-restore -p:UseAppHost=false -p:PrivatePublish=true -o "$out/web"
Get-FileHash "$out/schema.sql"
```

Guarde SQL revisado, hash, versão de origem, resultado dos testes, scripts de operação e pacote imutável. Para imagem execute `docker build --pull --target web -t cuidados-web:local .` no mesmo checkout. Registre o digest da imagem aprovada, verifique dependências e imagens base antes de promover e mantenha a versão anterior. A imagem final usa o usuário sem privilégios `app`. O estágio `local-migrate` serve apenas ao Compose. Nunca envie senhas como argumentos de build.

## Preparar produção ou homologação

Use um processo por instalação inicialmente. Separe rede, usuários, volumes, segredos e domínios de cada ambiente. Use uma sessão nova, sem as variáveis de desenvolvimento. Restrinja o PostgreSQL à rede de serviço e gestão. Exija TLS no servidor e autenticação SCRAM. Baixe a CA do provedor por canal confiável e valide o nome DNS com o certificado. O [Npgsql](https://www.npgsql.org/doc/security.html) aceita arquivos de senha. Prefira um cofre montando arquivos com leitura exclusiva pelo processo. Variáveis secretas devem ser injetadas em execução sem impressão. Restrinja inspeção de processos, dumps e logs.

### Banco e privilégios

Num servidor novo, defina `PGHOST` com o DNS, `PGPORT` com a porta, `PGSSLMODE=verify-full`, `PGSSLROOTCERT` com o caminho da CA e `PGPASSFILE` com um arquivo protegido para o operador. Use `host:porta:base:usuario:senha` por linha, escapando dois-pontos e barras invertidas com barra invertida. Em Unix use modo 0600. Inclua a base administrativa postgres para criação e as bases necessárias. Use arquivos distintos por papel. Com um administrador, crie apenas os recursos ausentes.

```powershell
createuser -U postgres --login --pwprompt cf_migrator
createuser -U postgres --login --pwprompt cf_web
createdb -U postgres --owner=cf_migrator cuidados
```

Em serviço gerenciado use o administrador equivalente. O migrador é dono dos objetos e precisa criar tabelas no schema public. O usuário web deve ser comum, sem herança administrativa, propriedade, CREATE no schema ou permissão de criar bases. Use uma base exclusiva. Para instalação existente identifique antes o proprietário, o histórico de migrations e os privilégios herdados. Não recrie usuários ou bancos existentes. Siga a seção de atualização para instalar o esquema antes de iniciar a web.

### Variáveis do processo web

| Nome | Configuração |
|---|---|
| `DOTNET_ENVIRONMENT`, `ASPNETCORE_ENVIRONMENT` | Ambos Production ou ambos Staging. Nunca Testing ou Development na rede pública. |
| `AllowedHosts` | DNS explícitos separados por ponto e vírgula, sem esquemas, portas ou curingas. Incluir o host de Email__PublicOrigin. |
| `ConnectionStrings__DefaultConnection` | Exemplo sem senha `Host=db.example.org;Port=5432;Database=cuidados;Username=cf_web;SSL Mode=VerifyFull;Root Certificate=/run/secrets/db-ca.crt;Passfile=/run/secrets/db.pgpass;Timeout=5;Command Timeout=30`. Substitua host e caminhos. A chave antiga `ConnectionStrings__PostgreSql` continua disponível se a nova estiver ausente. |
| `Email__PublicOrigin` | Origem HTTPS externa, como `https://financas.example.org`, sem subcaminho, query ou credenciais. |
| `PrivateAccess__OwnerId` | UUID não vazio do proprietário, obrigatório em ambientes publicados. SMTP é dispensado no modo privado. |
| `DataProtection__KeyRingPath` | Diretório absoluto gravável e persistente fora da área pública, como `/data/keys`. Volume criptografado com acesso exclusivo. Os XML das chaves dependem da proteção do volume. |
| `ASPNETCORE_URLS` | `https://+:8443` para TLS direto. Monte o certificado e defina `Kestrel__Certificates__Default__Path` com o PFX e `Kestrel__Certificates__Default__Password` pelo cofre. |
| `TrustedProxy` | Opcional. IP exato de um único proxy imediato controlado. Sem ele prefira HTTPS direto. |
| `Recorrencias__HorizonDays`, `Recorrencias__PollMinutes` | Opcionais. Padrões 90 e 5. Intervalos de 1 a 365 e de 1 a 60. |

O proxy deve preservar Host, descartar cabeçalhos encaminhados recebidos do cliente e escrever X-Forwarded-For e X-Forwarded-Proto. Restrinja a origem ao IP configurado. Prefira TLS também no trecho interno. Se terminar TLS no proxy e usar HTTP interno em rede isolada, configure `ASPNETCORE_URLS=http://+:8080`, bloqueie acesso direto e faça as sondas via proxy HTTPS. Não habilite ASPNETCORE_FORWARDEDHEADERS_ENABLED. Redirecione HTTP para HTTPS na borda. A aplicação rejeita requisições sem HTTPS reconhecido. Configure limites por IP na borda e valide o IP efetivo. A limitação interna é por processo.

### Instalar e atualizar

1. Teste antes numa restauração isolada. Revise o SQL, inclusive alterações de restrições e preenchimentos de dados. Compare o histórico existente com o prefixo exato das migrations esperadas. Interrompa se houver divergência. Para base nova e vazia comece diretamente pelo passo 3.
2. Agende a janela, bloqueie tráfego, pare todas as instâncias incluindo workers e outros escritores. Guarde pacote, configurações, chaves e backup verificado. Registre os resultados de `ops/Verify.sql` em área protegida para comparação. Ele exige as tabelas de cartões. Em versões anteriores adapte a consulta à estrutura existente.
3. Em terminal de operação com variáveis PG de TLS, `PGUSER=cf_migrator`, `PGDATABASE=cuidados` e arquivo de senha correspondente, defina `$out` como pasta da versão aprovada. Execute uma única vez por implantação.

```powershell
psql -X -w -v ON_ERROR_STOP=1 -f "$out/schema.sql"
psql -X -w -v ON_ERROR_STOP=1 -f ops/Grants.sql
psql -X -w -v ON_ERROR_STOP=1 -f ops/Verify.sql
```

4. Confira histórico, contagens, saldos por conta, totais de faturas, vínculos e zero restrições pendentes. Cada migration pode confirmar separadamente. Se falhar, mantenha manutenção, inspecione o histórico e resolva a causa antes de retomar. Nunca marque migration manualmente. Atualize as concessões ao adicionar tabelas.
5. Execute o pacote com ASP.NET Core Runtime 10 atualizado, usuário dedicado e diretório de trabalho igual à pasta web. O comando é `dotnet CuidadosFinanceiros.Web.dll`. Configure o supervisor para reinício com espera, parada graciosa e captura de stdout JSON. Na alternativa Docker monte a CA, passfile e PFX somente leitura, o volume de chaves gravável por app e injete as variáveis acima. Um exemplo com arquivo externo protegido, em host Linux e TLS direto, é `docker run -d --name cuidados --restart unless-stopped --env-file /etc/cuidados/runtime.env -v /etc/cuidados/secrets:/run/secrets:ro -v /srv/cuidados/keys:/data/keys -p 443:8443 cuidados-web:local`. Prepare permissões e criptografia antes de iniciar. O exemplo pressupõe que a imagem local foi verificada. Nunca use o Compose local na publicação.
6. Consulte via HTTPS `/health/live` e `/health/ready`. Espere 200 e OK em ambas. A primeira verifica o processo. A segunda consulta o histórico EF com cancelamento após 4 s e responde 503 genérico se indisponível ou incompatível. Use a primeira para reinícios, a segunda para liberar tráfego. Restrinja as rotas na borda. Elas dispensam login e não verificam SMTP, permissões de escrita ou integridade contábil.
7. Antes de abrir tráfego privado valide TLS, HSTS, CSP, sessão, 404 em /demonstracao e /conta/cadastro, login exclusivo do proprietário, leitura dos totais e separação entre espaços. Acompanhe 5xx, 429, latência, falhas de workers, disco, certificados e idade do backup. Não registre query strings, corpos, cookies, links, headers de autorização ou conteúdo financeiro no proxy, banco e APM. Correlacione erros pela referência devolvida pelo servidor.

### Backup e recuperação

Automatize em agendador protegido a cada 12 horas e antes de alterações. Meta de perda máxima de 24 h e retorno em 4 h. Alerte no primeiro erro e antes de 24 h sem cópia recuperável. Use PowerShell, clientes PostgreSQL 18, variáveis PG de TLS e credencial de backup somente leitura com acesso a todas as tabelas e sequências. Prepare um diretório criptografado fora do repositório e restrito ao operador. No exemplo ajuste o caminho ao host.

```powershell
$arquivo = ./ops/Backup.ps1 -Directory /srv/backup/cuidados
```

O script usa pg_dump em formato custom, verifica o índice e grava SHA-256 ao lado. Proteja também o hash contra alteração. Copie ambos para armazenamento externo criptografado, versionado e imutável com retenção definida pelo responsável. Preserve separadamente as chaves de Data Protection, configuração, referências ao cofre, certificados, papéis, versão e parâmetros de locale. O dump não inclui esses itens. Nunca considere volume ou leitura do índice como ensaio de recuperação.

Antes da estreia, a cada trimestre e após mudanças relevantes, cronometre da declaração do incidente à liberação de tráfego. Em servidor **isolado** da mesma versão, locale e encoding, sem saída para SMTP real, confira a procedência do arquivo. Use PGHOST do destino, TLS, usuário de recuperação sem superusuário com CREATEDB e acesso a postgres. Seu passfile deve atender às novas bases de nomes aleatórios. Use uma cópia confiável e o arquivo .sha256 correspondente.

```powershell
$arquivo = Read-Host 'Caminho absoluto do dump no destino'
$nova = ./ops/Restore.ps1 -File $arquivo
$env:PGDATABASE = $nova
psql -X -w -v ON_ERROR_STOP=1 -f ops/Verify.sql
```

O script compara SHA-256, cria uma base nova a partir de template0 e usa [pg_restore](https://www.postgresql.org/docs/18/app-pgrestore.html) em transação única sem importar proprietários e ACLs. O restaurador passa a ser o dono dos objetos. Reconfigure o papel de migração conforme essa propriedade, recrie as permissões da versão restaurada e valide totais, histórico e integridade antes de ligar os workers. Em recuperação real mantenha todos os escritores antigos parados, preserve a origem, restaure o volume de chaves correspondente e ajuste o segredo de conexão para a base aprovada. Verifique readiness, autenticação, relatórios e reconciliação de operações desde o snapshot. Identifique dados posteriores a recuperar antes do corte. Registre tempos, idade do snapshot, versão, resultado e responsável sem valores financeiros.

### Rollback e incidentes

Mantenha o tráfego bloqueado durante a decisão. Se o esquema não mudou, reponha o pacote anterior com configuração e chaves compatíveis e repita as sondas. Com histórico diferente, a prontidão exige correspondência exata. Prefira correção progressiva ou restauração em base paralela com o pacote correspondente. Não aplique Down automaticamente. Se já houve escritas, preserve ambas as bases e reconcilie as alterações antes de redirecionar. Uma reversão cega perderia dados.

| Sintoma | Verificação |
|---|---|
| Compose não inicia | Confira Docker Linux, porta, arquivo local e `docker @dc logs --tail 40 migrate` em console privado. Verifique leitura do PFX pelo usuário app. |
| 400 ou bloqueio de login coletivo | Confira Host, origem, IP imediato, protocolo encaminhado e filtros de rede. |
| 503 persistente | Confira DNS, CA, certificado, passfile, permissões e histórico EF. Não reduza a validação TLS. |
| Sessões inválidas após reinício | Confira montagem, dono e continuidade das chaves. Em caso de comprometimento revogue sessões e gire segredos. |
| Mensagem não chega | Confira pasta .eml em desenvolvimento ou STARTTLS, remetente, DNS e credenciais do relay. Solicite reenvio. |
| Restore falhou | Mantenha o destino isolado. Verifique hash, espaço, versões, locale, permissões e extensão necessária. Repita em outra base nova. |

[Resultados e limitações](validacao-publicacao.md) · [Fundação e testes](fundacao.md)
