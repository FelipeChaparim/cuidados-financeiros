-- Executar como proprietário após a migração, em base exclusiva da aplicação.
BEGIN;
GRANT USAGE ON SCHEMA public TO cf_web;
GRANT SELECT ON TABLE "__EFMigrationsHistory" TO cf_web;
GRANT SELECT, INSERT, UPDATE ON TABLE
    "AspNetUsers", "AspNetRoles", "AspNetRoleClaims", "AspNetUserClaims",
    "AspNetUserLogins", "AspNetUserRoles", "AspNetUserTokens",
    associacao, espaco_financeiro, convite, categoria, conta, operacao,
    cartao_credito, compra_cartao, fatura_cartao, item_fatura_cartao, pagamento_fatura_cartao,
    serie_recorrente, versao_serie, ocorrencia_recorrente, meta, orcamento
TO cf_web;
GRANT SELECT, INSERT ON TABLE
    evento_auditoria_espaco, comando_caixa, comando_cartao, comando_planejamento,
    revisao_caixa, movimento_caixa, movimento_reserva
TO cf_web;
GRANT USAGE ON ALL SEQUENCES IN SCHEMA public TO cf_web;
COMMIT;
