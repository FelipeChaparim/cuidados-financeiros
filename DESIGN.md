# Identidade visual

## Direção

Densidade de extrato com a calma de uma área de trabalho pessoal. Uma navegação lateral contínua delimita o espaço, e a evolução do saldo é a referência visual da visão geral. A pausa entre a faixa de indicadores, a análise e o extrato define o ritmo da tela.

A visão geral começa pelo contexto e pelo período, passa por saldo, receitas e despesas, aproxima a evolução do caixa do uso dos orçamentos e termina com as movimentações recentes. A interface usa transições curtas para abertura de menu e modal, e feedback visível ao aplicar uma ação de demonstração. O tema respeita a preferência do dispositivo até o usuário escolher um modo.

## Sistema

- Use Inter para interface e números tabulares para valores e colunas monetárias.
- Use superfícies frias discretas e verde petróleo para ação, seleção e série principal. Receitas, despesas e atenção usam cores semânticas acompanhadas de rótulo, sinal ou texto.
- Centralize tipografia, cores, raios e espaçamentos em `wwwroot/css/site.css`. Use o verde com parcimônia, bordas para separar painéis e sombras curtas para menus e modais.
- A navegação lateral fixa acompanha desktop e vira gaveta no tablet e no celular. Tabelas de movimentações mantêm descrição, valor e ações visíveis em largura reduzida. Tabelas genéricas com muitas colunas têm rolagem própria.
- Gráficos Chart.js têm uma tabela alternativa. Os filtros preservam a seleção no endereço, os controles têm nomes acessíveis e os modais nativos mantêm o foco durante a ação e o devolvem ao controle de origem quando fecham.
- Use os componentes Razor em `Views/Shared` para indicadores financeiros, progresso, paginação e estados vazios. Os formulários, modais, dropdowns, carregamento e validação compartilham os mesmos estilos.
- A área demonstrativa identifica os dados fictícios e usa exemplos embutidos na apresentação. Criação e exclusão demonstrativas alteram a lista aberta até recarregar a página. O espaço autenticado usa somente as informações próprias autorizadas.
