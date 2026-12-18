-- Execute em uma sessão psql exclusiva e restrita. Não envie os resultados a logs públicos.
BEGIN READ ONLY;
SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY 1;
SELECT (SELECT count(*) FROM espaco_financeiro) AS espacos,
       (SELECT count(*) FROM associacao) AS associacoes,
       (SELECT count(*) FROM operacao) AS operacoes,
       (SELECT count(*) FROM movimento_caixa) AS movimentos,
       (SELECT count(*) FROM fatura_cartao) AS faturas,
       (SELECT count(*) FROM item_fatura_cartao) AS itens;
SELECT c.espaco_id, c.id, COALESCE(sum(m.valor), 0) AS saldo
FROM conta c LEFT JOIN movimento_caixa m ON (c.espaco_id,c.id) = (m.espaco_id,m.conta_id)
GROUP BY c.espaco_id,c.id ORDER BY 1,2;
SELECT f.espaco_id, f.id, f.total_fechado,
       COALESCE(sum(i.valor) FILTER (WHERE i.cancelado_em IS NULL), 0) AS total_itens
FROM fatura_cartao f LEFT JOIN item_fatura_cartao i ON (f.espaco_id,f.id) = (i.espaco_id,i.fatura_id)
GROUP BY f.espaco_id,f.id ORDER BY 1,2;
SELECT count(*) AS restricoes_pendentes FROM pg_constraint
WHERE connamespace = 'public'::regnamespace AND NOT convalidated;
COMMIT;
