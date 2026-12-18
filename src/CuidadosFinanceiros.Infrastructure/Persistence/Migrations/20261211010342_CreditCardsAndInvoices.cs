using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CuidadosFinanceiros.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CreditCardsAndInvoices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_operacao_destino",
                table: "operacao");

            migrationBuilder.DropCheckConstraint(
                name: "ck_operacao_tipo",
                table: "operacao");

            migrationBuilder.CreateTable(
                name: "cartao_credito",
                columns: table => new
                {
                    espaco_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nome = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    chave_nome = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    bandeira = table.Column<int>(type: "integer", nullable: false),
                    limite = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    dia_fechamento = table.Column<int>(type: "integer", nullable: false),
                    dia_vencimento = table.Column<int>(type: "integer", nullable: false),
                    conta_padrao_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cor = table.Column<int>(type: "integer", nullable: false),
                    ultimos_digitos = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: true),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cartao_credito", x => new { x.espaco_id, x.id });
                    table.CheckConstraint("ck_cartao_configuracao", "limite > 0 AND bandeira BETWEEN 1 AND 6 AND cor BETWEEN 1 AND 6 AND dia_fechamento BETWEEN 1 AND 31 AND dia_vencimento BETWEEN 1 AND 31 AND (ultimos_digitos IS NULL OR ultimos_digitos ~ '^[0-9]{4}$')");
                    table.ForeignKey(
                        name: "FK_cartao_credito_conta_espaco_id_conta_padrao_id",
                        columns: x => new { x.espaco_id, x.conta_padrao_id },
                        principalTable: "conta",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_cartao_credito_espaco_financeiro_espaco_id",
                        column: x => x.espaco_id,
                        principalTable: "espaco_financeiro",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "comando_cartao",
                columns: table => new
                {
                    espaco_id = table.Column<Guid>(type: "uuid", nullable: false),
                    autor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    chave = table.Column<Guid>(type: "uuid", nullable: false),
                    hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    resultado_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_comando_cartao", x => new { x.espaco_id, x.autor_id, x.chave });
                    table.ForeignKey(
                        name: "FK_comando_cartao_AspNetUsers_autor_id",
                        column: x => x.autor_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_comando_cartao_espaco_financeiro_espaco_id",
                        column: x => x.espaco_id,
                        principalTable: "espaco_financeiro",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "compra_cartao",
                columns: table => new
                {
                    espaco_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cartao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    categoria_id = table.Column<Guid>(type: "uuid", nullable: false),
                    descricao = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    data_compra = table.Column<DateOnly>(type: "date", nullable: false),
                    total = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    parcelas = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_compra_cartao", x => new { x.espaco_id, x.id });
                    table.CheckConstraint("ck_compra_cartao", "total > 0 AND parcelas BETWEEN 1 AND 120 AND total * 100 >= parcelas");
                    table.ForeignKey(
                        name: "FK_compra_cartao_cartao_credito_espaco_id_cartao_id",
                        columns: x => new { x.espaco_id, x.cartao_id },
                        principalTable: "cartao_credito",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_compra_cartao_categoria_espaco_id_categoria_id",
                        columns: x => new { x.espaco_id, x.categoria_id },
                        principalTable: "categoria",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fatura_cartao",
                columns: table => new
                {
                    espaco_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cartao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    inicio = table.Column<DateOnly>(type: "date", nullable: false),
                    fechamento = table.Column<DateOnly>(type: "date", nullable: false),
                    vencimento = table.Column<DateOnly>(type: "date", nullable: false),
                    conta_sugerida_id = table.Column<Guid>(type: "uuid", nullable: true),
                    fechada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    total_fechado = table.Column<decimal>(type: "numeric(28,2)", precision: 28, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fatura_cartao", x => new { x.espaco_id, x.id });
                    table.CheckConstraint("ck_fatura_datas", "inicio <= fechamento AND vencimento > fechamento");
                    table.CheckConstraint("ck_fatura_fechada", "(fechada_em IS NULL) = (total_fechado IS NULL)");
                    table.ForeignKey(
                        name: "FK_fatura_cartao_cartao_credito_espaco_id_cartao_id",
                        columns: x => new { x.espaco_id, x.cartao_id },
                        principalTable: "cartao_credito",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fatura_cartao_conta_espaco_id_conta_sugerida_id",
                        columns: x => new { x.espaco_id, x.conta_sugerida_id },
                        principalTable: "conta",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "item_fatura_cartao",
                columns: table => new
                {
                    espaco_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    fatura_id = table.Column<Guid>(type: "uuid", nullable: false),
                    compra_id = table.Column<Guid>(type: "uuid", nullable: true),
                    categoria_id = table.Column<Guid>(type: "uuid", nullable: true),
                    item_origem_id = table.Column<Guid>(type: "uuid", nullable: true),
                    fatura_origem_id = table.Column<Guid>(type: "uuid", nullable: true),
                    parcela = table.Column<int>(type: "integer", nullable: true),
                    tipo = table.Column<int>(type: "integer", nullable: false),
                    valor = table.Column<decimal>(type: "numeric(28,2)", precision: 28, scale: 2, nullable: false),
                    data_evento = table.Column<DateOnly>(type: "date", nullable: false),
                    observacao = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    cancelado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    motivo_cancelamento = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_item_fatura_cartao", x => new { x.espaco_id, x.id });
                    table.CheckConstraint("ck_item_fatura_cancelamento", "(cancelado_em IS NULL AND motivo_cancelamento IS NULL) OR (tipo = 1 AND cancelado_em IS NOT NULL AND motivo_cancelamento IS NOT NULL)");
                    table.CheckConstraint("ck_item_fatura_tipo", "(tipo = 1 AND valor > 0 AND compra_id IS NOT NULL AND categoria_id IS NOT NULL AND parcela IS NOT NULL AND parcela BETWEEN 1 AND 120 AND item_origem_id IS NULL AND fatura_origem_id IS NULL) OR (tipo = 2 AND valor < 0 AND compra_id IS NOT NULL AND categoria_id IS NOT NULL AND item_origem_id IS NOT NULL AND parcela IS NULL AND fatura_origem_id IS NULL) OR (tipo = 3 AND valor < 0 AND fatura_origem_id IS NOT NULL AND parcela IS NULL AND compra_id IS NULL AND categoria_id IS NULL AND item_origem_id IS NULL)");
                    table.ForeignKey(
                        name: "FK_item_fatura_cartao_categoria_espaco_id_categoria_id",
                        columns: x => new { x.espaco_id, x.categoria_id },
                        principalTable: "categoria",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_item_fatura_cartao_compra_cartao_espaco_id_compra_id",
                        columns: x => new { x.espaco_id, x.compra_id },
                        principalTable: "compra_cartao",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_item_fatura_cartao_fatura_cartao_espaco_id_fatura_id",
                        columns: x => new { x.espaco_id, x.fatura_id },
                        principalTable: "fatura_cartao",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_item_fatura_cartao_fatura_cartao_espaco_id_fatura_origem_id",
                        columns: x => new { x.espaco_id, x.fatura_origem_id },
                        principalTable: "fatura_cartao",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_item_fatura_cartao_item_fatura_cartao_espaco_id_item_origem~",
                        columns: x => new { x.espaco_id, x.item_origem_id },
                        principalTable: "item_fatura_cartao",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pagamento_fatura_cartao",
                columns: table => new
                {
                    espaco_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    fatura_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operacao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    estorno_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pagamento_fatura_cartao", x => new { x.espaco_id, x.id });
                    table.ForeignKey(
                        name: "FK_pagamento_fatura_cartao_fatura_cartao_espaco_id_fatura_id",
                        columns: x => new { x.espaco_id, x.fatura_id },
                        principalTable: "fatura_cartao",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pagamento_fatura_cartao_operacao_espaco_id_estorno_id",
                        columns: x => new { x.espaco_id, x.estorno_id },
                        principalTable: "operacao",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pagamento_fatura_cartao_operacao_espaco_id_operacao_id",
                        columns: x => new { x.espaco_id, x.operacao_id },
                        principalTable: "operacao",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_operacao_destino",
                table: "operacao",
                sql: "tarifa >= 0 AND (destino_id IS NULL OR destino_id <> conta_id) AND (tipo = 6 OR (tipo = 5 AND destino_id IS NOT NULL AND ((tarifa = 0 AND categoria_id IS NULL) OR (tarifa > 0 AND categoria_id IS NOT NULL))) OR (tipo IN (1, 2, 3, 4, 7, 8) AND destino_id IS NULL AND tarifa = 0 AND ((tipo IN (1, 2, 7, 8) AND categoria_id IS NULL) OR (tipo IN (3, 4) AND categoria_id IS NOT NULL))))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_operacao_tipo",
                table: "operacao",
                sql: "tipo BETWEEN 1 AND 8 AND ((tipo = 1 AND situacao = 2) OR (tipo = 2 AND valor <> 0 AND situacao = 2) OR (tipo IN (3, 4, 5) AND valor > 0) OR (tipo IN (6, 7, 8) AND situacao = 2 AND valor > 0))");

            migrationBuilder.CreateIndex(
                name: "IX_cartao_credito_espaco_id_chave_nome",
                table: "cartao_credito",
                columns: new[] { "espaco_id", "chave_nome" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cartao_credito_espaco_id_conta_padrao_id",
                table: "cartao_credito",
                columns: new[] { "espaco_id", "conta_padrao_id" });

            migrationBuilder.CreateIndex(
                name: "IX_comando_cartao_autor_id",
                table: "comando_cartao",
                column: "autor_id");

            migrationBuilder.CreateIndex(
                name: "IX_compra_cartao_espaco_id_cartao_id",
                table: "compra_cartao",
                columns: new[] { "espaco_id", "cartao_id" });

            migrationBuilder.CreateIndex(
                name: "IX_compra_cartao_espaco_id_categoria_id",
                table: "compra_cartao",
                columns: new[] { "espaco_id", "categoria_id" });

            migrationBuilder.CreateIndex(
                name: "IX_fatura_cartao_espaco_id_cartao_id_fechamento",
                table: "fatura_cartao",
                columns: new[] { "espaco_id", "cartao_id", "fechamento" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fatura_cartao_espaco_id_conta_sugerida_id",
                table: "fatura_cartao",
                columns: new[] { "espaco_id", "conta_sugerida_id" });

            migrationBuilder.CreateIndex(
                name: "IX_fatura_cartao_fechamento",
                table: "fatura_cartao",
                column: "fechamento",
                filter: "fechada_em IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_item_fatura_cartao_espaco_id_categoria_id",
                table: "item_fatura_cartao",
                columns: new[] { "espaco_id", "categoria_id" });

            migrationBuilder.CreateIndex(
                name: "IX_item_fatura_cartao_espaco_id_compra_id_parcela",
                table: "item_fatura_cartao",
                columns: new[] { "espaco_id", "compra_id", "parcela" },
                unique: true,
                filter: "tipo = 1");

            migrationBuilder.CreateIndex(
                name: "IX_item_fatura_cartao_espaco_id_fatura_id",
                table: "item_fatura_cartao",
                columns: new[] { "espaco_id", "fatura_id" });

            migrationBuilder.CreateIndex(
                name: "IX_item_fatura_cartao_espaco_id_fatura_origem_id",
                table: "item_fatura_cartao",
                columns: new[] { "espaco_id", "fatura_origem_id" },
                unique: true,
                filter: "tipo = 3");

            migrationBuilder.CreateIndex(
                name: "IX_item_fatura_cartao_espaco_id_item_origem_id",
                table: "item_fatura_cartao",
                columns: new[] { "espaco_id", "item_origem_id" });

            migrationBuilder.CreateIndex(
                name: "IX_pagamento_fatura_cartao_espaco_id_estorno_id",
                table: "pagamento_fatura_cartao",
                columns: new[] { "espaco_id", "estorno_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_pagamento_fatura_cartao_espaco_id_fatura_id",
                table: "pagamento_fatura_cartao",
                columns: new[] { "espaco_id", "fatura_id" },
                unique: true,
                filter: "estorno_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_pagamento_fatura_cartao_espaco_id_operacao_id",
                table: "pagamento_fatura_cartao",
                columns: new[] { "espaco_id", "operacao_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $guard$
                BEGIN
                    IF EXISTS (SELECT 1 FROM cartao_credito) OR EXISTS (SELECT 1 FROM operacao WHERE tipo IN (7, 8)) THEN
                        RAISE EXCEPTION 'O downgrade removeria registros de cartões e faturas.';
                    END IF;
                END $guard$;
                """);

            migrationBuilder.DropTable(
                name: "comando_cartao");

            migrationBuilder.DropTable(
                name: "item_fatura_cartao");

            migrationBuilder.DropTable(
                name: "pagamento_fatura_cartao");

            migrationBuilder.DropTable(
                name: "compra_cartao");

            migrationBuilder.DropTable(
                name: "fatura_cartao");

            migrationBuilder.DropTable(
                name: "cartao_credito");

            migrationBuilder.DropCheckConstraint(
                name: "ck_operacao_destino",
                table: "operacao");

            migrationBuilder.DropCheckConstraint(
                name: "ck_operacao_tipo",
                table: "operacao");

            migrationBuilder.AddCheckConstraint(
                name: "ck_operacao_destino",
                table: "operacao",
                sql: "tarifa >= 0 AND (destino_id IS NULL OR destino_id <> conta_id) AND (tipo = 6 OR (tipo = 5 AND destino_id IS NOT NULL AND ((tarifa = 0 AND categoria_id IS NULL) OR (tarifa > 0 AND categoria_id IS NOT NULL))) OR (tipo IN (1, 2, 3, 4) AND destino_id IS NULL AND tarifa = 0 AND ((tipo IN (1, 2) AND categoria_id IS NULL) OR (tipo IN (3, 4) AND categoria_id IS NOT NULL))))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_operacao_tipo",
                table: "operacao",
                sql: "tipo BETWEEN 1 AND 6 AND ((tipo = 1 AND situacao = 2) OR (tipo = 2 AND valor <> 0 AND situacao = 2) OR (tipo IN (3, 4, 5) AND valor > 0) OR (tipo = 6 AND situacao = 2 AND valor > 0))");
        }
    }
}
