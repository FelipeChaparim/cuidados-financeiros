using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CuidadosFinanceiros.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FinancialCatalogsAndCashLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "recurso_id",
                table: "evento_auditoria_espaco",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "categoria",
                columns: table => new
                {
                    espaco_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nome = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    chave_nome = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    tipo = table.Column<int>(type: "integer", nullable: false),
                    pai_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cor = table.Column<int>(type: "integer", nullable: false),
                    icone = table.Column<int>(type: "integer", nullable: false),
                    essencial = table.Column<bool>(type: "boolean", nullable: true),
                    predefinida = table.Column<bool>(type: "boolean", nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    arquivado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_categoria", x => new { x.espaco_id, x.id });
                    table.CheckConstraint("ck_categoria_aparencia", "cor BETWEEN 1 AND 6 AND icone BETWEEN 1 AND 10");
                    table.CheckConstraint("ck_categoria_nome", "length(btrim(nome)) > 0 AND length(chave_nome) > 0");
                    table.CheckConstraint("ck_categoria_pai", "pai_id IS NULL OR pai_id <> id");
                    table.CheckConstraint("ck_categoria_tipo", "tipo IN (1, 2) AND (tipo = 2 OR essencial IS NULL)");
                    table.ForeignKey(
                        name: "FK_categoria_categoria_espaco_id_pai_id",
                        columns: x => new { x.espaco_id, x.pai_id },
                        principalTable: "categoria",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_categoria_espaco_financeiro_espaco_id",
                        column: x => x.espaco_id,
                        principalTable: "espaco_financeiro",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "conta",
                columns: table => new
                {
                    espaco_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nome = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    chave_nome = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    tipo = table.Column<int>(type: "integer", nullable: false),
                    instituicao = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    cor = table.Column<int>(type: "integer", nullable: false),
                    icone = table.Column<int>(type: "integer", nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    arquivado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_conta", x => new { x.espaco_id, x.id });
                    table.CheckConstraint("ck_conta_aparencia", "cor BETWEEN 1 AND 6 AND icone BETWEEN 1 AND 10");
                    table.CheckConstraint("ck_conta_nome", "length(btrim(nome)) > 0 AND length(chave_nome) > 0");
                    table.CheckConstraint("ck_conta_tipo", "tipo BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_conta_espaco_financeiro_espaco_id",
                        column: x => x.espaco_id,
                        principalTable: "espaco_financeiro",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "operacao",
                columns: table => new
                {
                    espaco_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    conta_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<int>(type: "integer", nullable: false),
                    valor = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    justificativa = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    data_efetiva = table.Column<DateOnly>(type: "date", nullable: false),
                    registrado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    autor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    chave_solicitacao = table.Column<Guid>(type: "uuid", nullable: false),
                    hash_solicitacao = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_operacao", x => new { x.espaco_id, x.id });
                    table.CheckConstraint("ck_operacao_caixa", "(tipo = 1 AND justificativa IS NULL) OR (tipo = 2 AND valor <> 0 AND justificativa IS NOT NULL AND length(btrim(justificativa)) > 0)");
                    table.ForeignKey(
                        name: "FK_operacao_AspNetUsers_autor_id",
                        column: x => x.autor_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_operacao_conta_espaco_id_conta_id",
                        columns: x => new { x.espaco_id, x.conta_id },
                        principalTable: "conta",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "movimento_caixa",
                columns: table => new
                {
                    espaco_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    operacao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    conta_id = table.Column<Guid>(type: "uuid", nullable: false),
                    componente = table.Column<short>(type: "smallint", nullable: false),
                    valor = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    data_efetiva = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_movimento_caixa", x => new { x.espaco_id, x.id });
                    table.CheckConstraint("ck_movimento_caixa", "valor <> 0 AND componente > 0");
                    table.ForeignKey(
                        name: "FK_movimento_caixa_conta_espaco_id_conta_id",
                        columns: x => new { x.espaco_id, x.conta_id },
                        principalTable: "conta",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_movimento_caixa_operacao_espaco_id_operacao_id",
                        columns: x => new { x.espaco_id, x.operacao_id },
                        principalTable: "operacao",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_categoria_filha_nome",
                table: "categoria",
                columns: new[] { "espaco_id", "pai_id", "tipo", "chave_nome" },
                unique: true,
                filter: "pai_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_categoria_raiz_nome",
                table: "categoria",
                columns: new[] { "espaco_id", "tipo", "chave_nome" },
                unique: true,
                filter: "pai_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_conta_nome",
                table: "conta",
                columns: new[] { "espaco_id", "chave_nome" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_movimento_caixa_espaco_id_conta_id_data_efetiva",
                table: "movimento_caixa",
                columns: new[] { "espaco_id", "conta_id", "data_efetiva" });

            migrationBuilder.CreateIndex(
                name: "IX_movimento_caixa_espaco_id_operacao_id_componente",
                table: "movimento_caixa",
                columns: new[] { "espaco_id", "operacao_id", "componente" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_operacao_autor_id",
                table: "operacao",
                column: "autor_id");

            migrationBuilder.CreateIndex(
                name: "ix_operacao_extrato",
                table: "operacao",
                columns: new[] { "espaco_id", "conta_id", "data_efetiva", "registrado_em" });

            migrationBuilder.CreateIndex(
                name: "ux_operacao_abertura",
                table: "operacao",
                columns: new[] { "espaco_id", "conta_id" },
                unique: true,
                filter: "tipo = 1");

            migrationBuilder.CreateIndex(
                name: "ux_operacao_solicitacao",
                table: "operacao",
                columns: new[] { "espaco_id", "autor_id", "tipo", "chave_solicitacao" },
                unique: true);
            migrationBuilder.Sql("""
                INSERT INTO categoria (espaco_id, id, nome, chave_nome, tipo, cor, icone, essencial, predefinida, criado_em)
                SELECT espaco.id, gen_random_uuid(), padrao.nome, padrao.chave_nome, padrao.tipo,
                       padrao.cor, padrao.icone, padrao.essencial, true, CURRENT_TIMESTAMP
                FROM espaco_financeiro AS espaco
                CROSS JOIN (VALUES
                    ('Salário', 'SALÁRIO', 1, 1, 9, NULL::boolean),
                    ('Outras receitas', 'OUTRAS RECEITAS', 1, 6, 4, NULL),
                    ('Alimentação', 'ALIMENTAÇÃO', 2, 1, 6, true),
                    ('Moradia', 'MORADIA', 2, 2, 5, true),
                    ('Saúde', 'SAÚDE', 2, 5, 8, true),
                    ('Transporte', 'TRANSPORTE', 2, 3, 7, NULL),
                    ('Lazer', 'LAZER', 2, 4, 10, false)
                ) AS padrao(nome, chave_nome, tipo, cor, icone, essencial);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "categoria");

            migrationBuilder.DropTable(
                name: "movimento_caixa");

            migrationBuilder.DropTable(
                name: "operacao");

            migrationBuilder.DropTable(
                name: "conta");

            migrationBuilder.DropColumn(
                name: "recurso_id",
                table: "evento_auditoria_espaco");
        }
    }
}
