# Contas, carteiras e categorias

Os cadastros ficam no menu do espaço autenticado. A demonstração pública continua usando exemplos isolados. O proprietário e os editores administram os cadastros. Leitores consultam as contas, o histórico e as categorias. Cada consulta filtra pelo espaço solicitado, e a autorização de escrita é conferida de novo dentro da transação.

## Contas e carteiras

- A conta guarda nome, tipo, instituição opcional, cor e ícone. Os tipos iniciais são conta corrente, poupança, carteira digital, dinheiro físico e outros. O saldo de abertura é informado com a data efetiva e registrado como uma operação financeira, inclusive quando for zero.
- O saldo atual é a soma dos movimentos de caixa confirmados da conta até a data local corrente. O saldo consolidado soma as contas ativas do espaço. O extrato paginado mostra data efetiva, tipo, valor e justificativa. Edições de identificação preservam a posição de abertura e o histórico.
- O ajuste manual recebe a diferença com sinal e uma justificativa. Por exemplo, para uma conta com saldo de R$ 100,00 e saldo conferido de R$ 75,50, registre uma diferença de −R$ 24,50. A data efetiva deve ficar entre a abertura e o dia corrente do espaço. A diferença exige duas casas decimais no máximo e pode deixar o saldo negativo.
- O arquivamento exige saldo zerado. A conta arquivada e seu extrato continuam disponíveis. Os comandos de edição e ajuste ficam restritos a contas ativas.

## Categorias

- Categorias e subcategorias possuem nome, classificação de receita ou despesa, cor e ícone. Essencialidade pode ser essencial, não essencial ou sem classificação e se aplica às despesas.
- Uma subcategoria pertence a uma categoria principal ativa do mesmo espaço e tipo. A hierarquia tem dois níveis. Uma categoria principal com filhos conserva seu tipo e nível. Para arquivar uma categoria principal, arquive primeiro suas subcategorias ativas.
- A ativação de um espaço pessoal cria sete categorias padrão. A migration também as cria nos espaços já cadastrados. Os nomes padrão são Salário, Outras receitas, Alimentação, Moradia, Saúde, Transporte e Lazer. Essas categorias podem ser editadas ou arquivadas segundo as mesmas regras. O fluxo futuro de criação de espaços familiares pode reaproveitar `DefaultCategories.ForSpace`.
- Nomes equivalentes por caixa, espaços em sequência ou representação Unicode ocupam a mesma chave. Em contas a chave é única no espaço. Em categorias ela é única no espaço, tipo e categoria principal. Registros arquivados continuam ocupando sua chave para preservar a identificação histórica.

## Persistência e operação

`FinancialCatalogsAndCashLedger` adiciona `conta`, `categoria`, `operacao` e `movimento_caixa`, e inclui a referência do recurso na auditoria. Chaves estrangeiras compostas pelo espaço restringem relações de conta, categoria principal e movimentos. Operação, movimento e auditoria são gravados juntos. Uma abertura gera no máximo um movimento e cada ajuste desta etapa gera um movimento assinado. O registro de abertura zerada permanece disponível no extrato.

A criação da conta e o ajuste de saldo recebem uma chave de envio. Repetir a mesma chave com o mesmo conteúdo retorna a conta da operação inicial, e reutilizá-la com dados diferentes retorna conflito. A chave é vinculada ao ator, espaço e tipo de operação. As escritas bloqueiam primeiro a associação do usuário e depois a linha do espaço, serializando as validações do catálogo e do caixa neste recorte. O PostgreSQL também garante unicidade e integridade referencial.

Use o [guia da fundação](fundacao.md) para configurar o PostgreSQL, atualizar o esquema e executar os testes. O teste da migration parte do esquema de identidade e espaços, insere um espaço existente e verifica que a atualização adiciona os padrões com a associação original preservada. Outros testes exercitam os contratos HTTP, concorrência, validação de valores e datas, tentativas de acesso cruzado, proteção CSRF e permissões de leitor.

## Continuidade

O [motor de movimentações](movimentacoes.md) acrescenta receitas, despesas, transferências e estornos ao extrato. O arquivamento de uma conta também exige que ela esteja livre de movimentações pendentes. [Cartões e faturas](cartoes-e-faturas.md) exigem a troca ou remoção da conta padrão do cartão e das contas sugeridas para faturas a pagar antes do arquivamento. Reservas e recorrências seguem o [modelo financeiro](modelo-financeiro.md).
