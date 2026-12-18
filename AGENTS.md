# Instruções permanentes do projeto

## Second Brain global

- Para conhecimento reutilizável pertinente à tarefa, consulte somente `brain/INDEX.md` no `CODEX_HOME` do cliente. Se a variável estiver ausente, use `~/.codex`. Se o índice faltar, estiver inacessível ou não tiver entrada pertinente, prossiga com as fontes da tarefa e as instruções locais.
- Abra apenas os registros e as fontes pertinentes e acessíveis. Evite carregar a coleção inteira. Aplique as instruções locais e confira versão, ambiente, condições e evidência antes de reutilizar uma orientação. Revalide após mudanças relevantes ou diante de divergências.
- Mantenha arquitetura, regras de negócio, estado, detalhes de implementação e histórico na memória do projeto. Consulte `brain/MAINTENANCE.md` em manutenção global. Obtenha autorização específica antes de promover qualquer conhecimento. Exclua credenciais, dados privados e código proprietário dos registros globais.

## Produto e arquitetura

- Use [o planejamento](docs/planejamento.md), [o modelo financeiro](docs/modelo-financeiro.md) e [as decisões arquiteturais](docs/decisoes-arquiteturais.md) como referências. Ao mudar uma regra, atualize a documentação e os critérios afetados na mesma alteração. Registre decisões duradouras em ADRs do projeto.
- Mantenha um monólito modular em ASP.NET Core MVC com C#, Razor, Identity, EF Core e PostgreSQL. Use Bootstrap, Chart.js e xUnit. Mantenha o .NET em uma versão LTS suportada, com patches atuais e provedor PostgreSQL compatível.
- Use português brasileiro na interface, BRL como moeda operacional e `decimal` para valores e cálculos monetários. Preserve os centavos e as datas de competência, previsão e caixa. Converta valores para gráficos somente depois da agregação financeira no servidor.
- Preserve a separação entre caixa realizado, compromissos previstos e consumo por competência. Derive saldos de movimentos efetivados, trate transferências internas e pagamentos de fatura conforme o modelo e preserve o histórico de correções e estornos.
- Autorize cada operação no servidor por espaço financeiro e associação ativa. Escopo de espaço se aplica a consultas, comandos, relatórios, exportações e tarefas em segundo plano. Use chaves estrangeiras com o identificador do espaço em referências financeiras.
- Execute operações financeiras compostas de forma atômica. Faça valer idempotência e chaves de negócio no PostgreSQL. Cubra concorrência, falhas parciais e reprocessamento quando alterar fluxos que movem dinheiro, geram previsões ou fecham faturas.
- Use xUnit para regras de domínio e PostgreSQL real de teste para validar migrations, restrições, isolamento entre espaços e concorrência. Use dados fictícios e mantenha segredos e dados financeiros fora de logs e arquivos versionados.
- Mantenha registros financeiros manuais. Integrações bancárias, inteligência artificial, Open Finance e pagamentos externos ficam fora do produto.
