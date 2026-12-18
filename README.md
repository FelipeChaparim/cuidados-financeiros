# Cuidados Financeiros

Para usar o PostgreSQL do Neon, defina `ConnectionStrings__DefaultConnection` com a URL do painel ou com a string Npgsql. Veja [Neon e Render](docs/neon-render.md) para inicialização, TLS, papéis, acesso privado e configuração do serviço.

**Produção privada** exige o UUID de um proprietário. O cadastro e a recuperação pela web ficam fechados. Consulte o [procedimento privado](docs/publicacao-privada.md) para provisionar a conta, configurar HTTPS, automatizar backups e atualizar a instalação. O fluxo de cadastro abaixo é exclusivo para desenvolvimento.

Aplicação web de finanças pessoais e familiares em ASP.NET Core MVC, .NET 10 e PostgreSQL 18. A aplicação registra operações manuais. A instalação começa vazia.

- [Instalação local, publicação e operação](docs/operacao.md)
- [Ensaio de recuperação e limites da validação](docs/validacao-publicacao.md)
- [Arquitetura](docs/decisoes-arquiteturais.md) · [Regras financeiras](docs/modelo-financeiro.md) · [Planejamento](docs/planejamento.md)

Em Windows com PowerShell 7.2+, SDK .NET 10 e Docker Desktop em modo Linux, abra a raiz e execute `./ops/Local.ps1`. Acesse [o login local](https://localhost:7142/conta/entrar). O [guia](docs/operacao.md) explica como confirmar o cadastro, usar PostgreSQL sem Docker, gerar o pacote e recuperar uma instalação. O Compose serve exclusivamente ao desenvolvimento.
