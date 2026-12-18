# Espaços financeiros compartilhados

Cada conta confirmada recebe um espaço pessoal privado. Em **Meus espaços**, o usuário pode abrir os espaços em que tem associação ativa ou criar um espaço familiar adicional. Um espaço novo recebe categorias predefinidas e começa com dados financeiros próprios. A seleção é feita pela rota e aparece no cabeçalho do espaço.

## Papéis

| Papel | Acesso |
| --- | --- |
| Proprietário | Consulta, exportação, gestão financeira, alteração do nome do espaço, administração de convites e participantes, transferência de propriedade e consulta ao histórico do espaço. |
| Editor | Consulta, exportação e gestão financeira, inclusive criação e edição de movimentações. |
| Visualizador | Consulta e exportação dos dados que pode visualizar, conforme o modelo de permissões do produto. |

Em **Configurações → Participantes e convites**, o proprietário pode mudar o papel de um participante ativo, removê-lo ou transferir a propriedade. A transferência mantém o proprietário anterior como editor e exige confirmação. A remoção revoga o acesso nas requisições seguintes, inclusive em sessões abertas e nas exportações. A associação removida permanece registrada. Um novo convite aceito reativa a mesma associação e acrescenta um evento ao histórico.

## Convites

1. O proprietário informa o e-mail, escolhe Editor ou Visualizador e pode indicar um nome de exibição para o espaço.
2. A aplicação exibe o link gerado para o proprietário encaminhar ao destinatário.
3. O convidado entra com a conta correspondente ao e-mail confirmado e confirma o aceite. Quem ainda não tem conta pode criá-la e reabrir o link após confirmá-la.
4. O convite expira em sete dias, pode ser revogado enquanto está válido e é consumido no primeiro aceite. Emitir outro convite para o mesmo e-mail revoga o anterior.

O link usa a origem HTTPS configurada em `Email__PublicOrigin` e transporta um segredo aleatório de 256 bits no fragmento da URL. O navegador envia o código apenas no formulário de aceite autenticado, protegido por antifalsificação. Quando o login é necessário, a aba guarda o código temporariamente e o remove ao montar o formulário. O banco guarda o hash SHA-256, o destinatário normalizado, as datas, o papel e os envolvidos. A tela de gestão mascara e-mails e a auditoria registra ações e referências. Emissão e aceite têm limitação de tentativas.

## Autoria, histórico e consistência

Os detalhes de movimentações e compras de cartão mostram o responsável. Revisões de movimentações incluem data, autor e versão anterior. As telas usam um nome de exibição opcional e um identificador curto específico ao espaço. O e-mail de login permanece privado. O proprietário pode consultar o histórico paginado de ações registradas, incluindo convites, alterações de acesso e operações financeiras. O histórico associa cada ação ao identificador do ator e resolve o nome de exibição atual, inclusive para participantes removidos.

As mutações financeiras humanas e de compartilhamento usam o bloqueio da linha do espaço em PostgreSQL. A permissão é conferida de novo após o bloqueio. Assim, quem aguarda para gravar reavalia o papel confirmado pela transação anterior. Aceite e consumo do convite, revogação e transferência de propriedade são transacionais com seus eventos de auditoria. Uma restrição parcial mantém no máximo um proprietário ativo e a transferência preserva exatamente um ao concluir.

A migration `SharedFinancialSpaces` acrescenta os convites, o nome de exibição e um índice da auditoria por recurso. Os espaços, lançamentos e associações existentes permanecem acessíveis. Os testes verificam CSRF, destinatário confirmado, expiração, revogação, reemissão, aceite concorrente, isolamento, transferência de propriedade e revogação durante uma gravação em espera.
