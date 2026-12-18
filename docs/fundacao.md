# Fundação da aplicação

Para uma instalação nova, siga o [guia operacional](operacao.md) e o [perfil privado](publicacao-privada.md). Os resultados abaixo registram a etapa inicial. O fluxo de cadastro e os requisitos SMTP descritos aqui não se aplicam ao perfil privado.

Esta entrega implementa o primeiro recorte da fase 1 do [planejamento](planejamento.md), com identidade, associação e espaço pessoal. As decisões do [modelo financeiro](modelo-financeiro.md) e os [ADRs](decisoes-arquiteturais.md) orientam a evolução do monólito.

## Solução e responsabilidades

| Projeto | Responsabilidade |
| --- | --- |
| `CuidadosFinanceiros.Domain` | Espaço, tipo, associação, papéis, permissões e invariantes do domínio. Independente de ASP.NET Core e EF Core. |
| `CuidadosFinanceiros.Infrastructure` | Modelo Identity, `ApplicationDbContext` com Npgsql, migrations, ativação transacional, consultas e comandos que filtram espaços pela associação ativa. |
| `CuidadosFinanceiros.Web` | Composição da injeção de dependências, MVC e Razor em português brasileiro, Bootstrap servido localmente, autenticação, antifalsificação, limites de tentativas, entrega de e-mail e tratamento global de exceções. |
| `CuidadosFinanceiros.UnitTests` | Testes xUnit de invariantes e permissões do domínio. |
| `CuidadosFinanceiros.IntegrationTests` | Testes xUnit HTTP com `WebApplicationFactory` e PostgreSQL real. Cria uma base exclusiva por execução da classe de testes e remove essa base ao terminar. |

`Web` referencia `Infrastructure`, que referencia `Domain`. O `ApplicationDbContext`, os serviços de identidade e o acesso a espaços têm escopo de requisição. A conta usa ASP.NET Core Identity para hash de senha, tokens, limitação de tentativas e cookie de sessão. A interface oferece cadastro, confirmação e reenvio de confirmação, login, logout, recuperação de acesso e lista/detalhe dos espaços autorizados. O nome de um espaço pode ser atualizado por proprietário ou editor.

## Executar localmente

Pré-requisitos. SDK .NET 10, PostgreSQL 18 com uma base de desenvolvimento e uma credencial autorizada para aplicar a migration nessa base, além de certificado HTTPS local. Rode os comandos a partir da raiz em PowerShell.

```powershell
dotnet restore
dotnet tool restore
dotnet dev-certs https --trust
dotnet user-secrets set 'ConnectionStrings:PostgreSql' '<conexão de desenvolvimento>' --project src/CuidadosFinanceiros.Web
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet ef database update --project src/CuidadosFinanceiros.Infrastructure --startup-project src/CuidadosFinanceiros.Web
dotnet run --project src/CuidadosFinanceiros.Web --launch-profile https
```

Abra `https://localhost:7142`. O envio local grava mensagens `.eml` em `src/CuidadosFinanceiros.Web/.local/mail`, com os links de confirmação e recuperação. As chaves locais ficam em `src/CuidadosFinanceiros.Web/.local/keys`. Restrinja o acesso às duas pastas, que contêm links temporários e chaves. `User Secrets` serve apenas ao desenvolvimento. Use variáveis injetadas ou um gerenciador de segredos no ambiente publicado.

## Interface e demonstração

A rota `/demonstracao` está desabilitada por padrão. Para desenvolvimento privado em loopback use `EnableDemo=true` em Development. O ambiente Testing mantém o catálogo sintético para regressão. Em homologação e produção a rota retorna 404 mesmo com a opção ativada e a raiz anônima encaminha ao login. Consulte a [identidade visual](../DESIGN.md) para tokens e componentes.

## Configuração de implantação

| Configuração por variável de ambiente | Valor esperado |
| --- | --- |
| `ConnectionStrings__PostgreSql` | Conexão do usuário da aplicação com privilégio mínimo. Para banco remoto, use TLS com validação de certificado e nome do servidor (`SSL Mode=VerifyFull`). |
| `Email__PublicOrigin` | Origem pública HTTPS absoluta, sem caminho ou query; usada na geração de links independentemente do cabeçalho `Host` recebido. |
| `AllowedHosts` | Domínios da aplicação, conforme ambiente. |
| `Email__From`, `Email__SmtpHost`, `Email__SmtpPort` | Remetente e servidor SMTP com STARTTLS. A porta padrão é 587. |
| `Email__SmtpUsername`, `Email__SmtpPassword` | Par de credenciais quando o relay SMTP exige autenticação. |
| `DataProtection__KeyRingPath` | Diretório persistente para as chaves de tokens e cookies. Use um volume com acesso restrito e criptografia em repouso. Réplicas da mesma implantação compartilham esse diretório. Separe chaves entre ambientes. |
| `Recorrencias__HorizonDays`, `Recorrencias__PollMinutes` | Horizonte de geração e frequência de processamento. Padrões de 90 dias e 5 minutos. [Recorrências e projeção de saldo](recorrencias-e-projecao.md) |

A aplicação usa HTTPS e HSTS em produção. Se houver proxy de terminação TLS, preserve HTTPS na ligação até o processo web ou configure encaminhamento de cabeçalhos exclusivamente para proxies confiáveis antes da publicação. O limite inicial de 20 solicitações de identidade por minuto usa o IP visto pela aplicação e vale por processo. O Identity também bloqueia a autenticação da conta por 15 minutos após cinco tentativas inválidas elegíveis. O cookie de sessão tem validade de oito horas, com renovação deslizante desabilitada. A aplicação verifica o selo de segurança do Identity a cada cinco minutos para detectar senhas alteradas ou sessões invalidadas.

## Migrations e limites de acesso

A migration `InitialIdentityAndSpaces` inclui as tabelas do ASP.NET Core Identity, `espaco_financeiro`, `associacao` e `evento_auditoria_espaco`. O banco garante e-mail normalizado único, um espaço pessoal por titular, chaves estrangeiras de usuário/espaço, associação única por par e no máximo um proprietário ativo por espaço. A regra de espaço pessoal usa também o titular no filtro de acesso. A confirmação válida trava a linha do usuário e, na mesma transação, confirma o e-mail, cria o espaço, associa o proprietário e grava a auditoria. Repetir a confirmação válida conserva a mesma associação.

A lista e os detalhes filtram pela associação ativa do usuário autenticado. Uma tentativa de acessar um espaço alheio retorna `404`. Acesso sem o papel exigido retorna `403`. Mutações autorizadas bloqueiam a linha do espaço e reavaliam a associação dentro da transação. Permissões do espaço são consultadas no banco a cada requisição e ficam fora do cookie do usuário. Compartilhamento e administração seguem o fluxo descrito no guia. [Espaços compartilhados](espacos-compartilhados.md)

Aplique migrations em uma etapa de deploy com usuário próprio. A aplicação web não é responsável pela alteração do esquema em produção. Use os comandos abaixo para revisar o SQL e verificar alterações pendentes no modelo com o ambiente local já configurado.

```powershell
dotnet ef migrations script --idempotent --project src/CuidadosFinanceiros.Infrastructure --startup-project src/CuidadosFinanceiros.Web
dotnet ef migrations has-pending-model-changes --project src/CuidadosFinanceiros.Infrastructure --startup-project src/CuidadosFinanceiros.Web
```

## Controles operacionais

- Formulários de mutação usam token antifalsificação validado globalmente. A confirmação recebida por e-mail exibe um formulário no `GET` e efetiva a conta no `POST`. Sessão e antifalsificação usam cookies seguros. A verificação de e-mail e a redefinição de senha expiram em duas horas. A redefinição efetivada invalida o token usado.
- Erros inesperados retornam mensagem genérica com referência. Logs estruturados vão para a saída da aplicação, sem senha, token, endereço de e-mail ou dados financeiros. Erros esperados de entrega mantêm a resposta pública genérica e registram a indisponibilidade. Use o reenvio ou uma nova solicitação de recuperação para repetir a entrega.
- A entrega SMTP é síncrona ao fluxo HTTP. A homologação deve testar o relay, a origem pública e o tempo de resposta com e-mails válidos e inexistentes. A conduta de limitação dos fluxos de identidade deve ser revisada para o endereço observado pelo processo quando houver proxy.

## Compilação e testes

Use um servidor PostgreSQL dedicado a testes. `CUIDADOSFINANCEIROS_TEST_POSTGRES` recebe a conexão com uma base administrativa, por exemplo `postgres`, e usuário com permissão para criar bancos. Os testes geram um nome aleatório iniciado por `cuidados_test_`, aplicam as migrations nessa base e removem apenas a base que criaram. Os cenários HTTP usam um substituto em memória para capturar links e um cenário verifica a entrega em arquivo `.eml`.

```powershell
dotnet build CuidadosFinanceiros.slnx
$env:CUIDADOSFINANCEIROS_TEST_POSTGRES = '<conexão do PostgreSQL dedicado a testes>'
dotnet test CuidadosFinanceiros.slnx --no-build
```

Sem a variável de conexão, o executor reporta os testes PostgreSQL como ignorados e roda os unitários. A validação da fundação cobre ativação concorrente e migração, permissões, isolamento HTTP, antifalsificação, logout, recuperação com uso único e resposta a falha interna.

Na validação desta entrega, a compilação Release terminou com zero erros e avisos. Os seis testes unitários e os seis testes de integração passaram no PostgreSQL 18.7. A comparação entre o modelo EF Core e a migration ficou sem alterações pendentes. O SQL idempotente foi aplicado duas vezes em uma base vazia que registrou uma única migration.

## Pendências

- Implantação. Homologar HTTPS, origem pública, SMTP real, armazenamento e proteção das chaves, parâmetros do proxy e credenciais efetivas do ambiente. O teste de restauração e as metas operacionais do planejamento ficam para a publicação.
- Módulos financeiros. O [guia dos cadastros financeiros](cadastros-financeiros.md) registra o recorte de contas, categorias e ajustes de saldo da fase 2. Os demais fluxos seguem o roadmap.
