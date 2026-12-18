# Ensaio local de publicação

Escopo de validação de RNF-05, RNF-07 e CA-18. Ambiente Windows, SDK .NET 10.0.403, EF CLI 10.0.16 e instância PostgreSQL 18.7 exclusiva em loopback com SCRAM e TLS. Dados sintéticos apenas na base de ensaio. Nenhuma publicação externa ou alteração de base preexistente.

## Evidências

| Verificação | Resultado observado |
|---|---|
| `dotnet build -c Release --no-restore` e `dotnet publish` | Sucesso, compilação com zero erros e avisos. Inspeção do pacote sem .local, PFX, PEM, chaves, arquivos .env, mensagens, dumps ou appsettings.Development.json. |
| `dotnet test -c Release --no-build` | 38 testes no projeto unitário e 62 no projeto de integração, sem falhas ou ignorados. Inclui casos de configuração sem banco. O Schannel falhou no sandbox inicial. A execução final usou o contexto Windows normal com TLS validado. |
| `DeploymentTests` e `ReadinessTests` | Recusa de modos TLS insuficientes, detalhes de erro e parâmetros, erro sem eco da entrada. Em base vazia, live 200 e ready 503 sem aplicar migrations. Após migração, ready 200. |
| Modelo e SQL | Sem mudanças pendentes. O SQL idempotente de design sem credenciais teve o mesmo SHA-256 da geração com conexão configurada. |
| Pacote local em Production | Kestrel HTTPS, certificado local, banco restaurado, conexão VerifyFull, passfile e papel cf_web. Raiz 302 para /conta/entrar, login 200 sem link demonstrativo, live e ready 200, HTTP direto 400, duas rotas de demonstração 404 mesmo com a opção ligada. Respostas dinâmicas com no-store e X-Frame-Options DENY. Saída de inicialização em JSON. |
| Permissões | Grants.sql aplicado sobre a cópia atualizada. cf_web leu as sete migrations. has_table_privilege e has_schema_privilege retornaram falso para UPDATE de movimento_caixa, DELETE de operacao e CREATE em public. |
| Compose | Compose independente 5.8.1 com SHA-256 conferido, config --quiet retornou código 0 com variáveis temporárias. |

## Atualização e recuperação

1. Revisadas as sete migrations de avanço. O SQL troca restrições de operacao na evolução de caixa e cartões, permite data efetiva nula em pendências e preenche situação, competência e descrição de aberturas e ajustes anteriores. A última adiciona nome de exibição opcional, convites e índices. O roteiro de avanço não contém DROP TABLE, TRUNCATE ou DELETE FROM. Não foi aplicado Down.
2. Em base nova, aplicadas as duas primeiras migrations, criada uma identidade sintética com espaço, associação, conta, abertura e movimento. Aplicadas as quatro seguintes, cadastrados cartão, categoria, compra, fatura fechada e item. Capturada a saída de Verify.sql.
3. Backup.ps1 produziu dump custom de 100.867 bytes. Restore.ps1 verificou SHA-256 e restaurou em outra base. A criação, restauração e primeira comparação levaram aproximadamente 0,97 s. A saída de Verify.sql coincidiu com a origem.
4. Na cópia, aplicadas duas execuções do SQL idempotente até SharedFinancialSpaces. A única diferença na consulta foi a sétima migration. A abertura manteve situação realizada, competência igual à data efetiva e valor igual ao movimento. O saldo permaneceu R$ 123,45. Total fechado e item permaneceram R$ 12,34. As contagens verificadas foram mantidas, sem restrições pendentes. A origem ficou na sexta migration.

## O que ainda depende do ambiente de destino

- Ausência de Docker Engine neste host. Build da imagem, montagem de volumes, leitura do PFX pelo contêiner, execução do Compose e reinício com persistência ainda precisam ser feitos. O teste HTTPS utilizou o pacote nativo.
- A suíte financeira usou o usuário do servidor de teste. O papel restrito foi validado em consultas e sondas. Repetir cadastro, recuperação, escrita e processamento agendado com as permissões finais em homologação.
- Validar SMTP real, proxy, HSTS em DNS público, limites de acesso, coleta e retenção de logs, proteção dos segredos e das chaves, rotação, firewall e alertas. Nenhum agendamento, certificado público ou armazenamento externo foi provisionado.
- O ensaio pequeno confirma o caminho de recuperação. Não comprova perda máxima de 24 h nem retorno em 4 h em produção. Executar o [roteiro completo](operacao.md) com volume representativo, cópia externa, restauração de chaves, reconciliação, rollback e medição até reabertura. RNF-04 de carga também permanece pendente.
