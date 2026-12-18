using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CuidadosFinanceiros.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FinancialMovementEngine : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_operacao_caixa",
                table: "operacao");

            migrationBuilder.AlterColumn<DateOnly>(
                name: "data_efetiva",
                table: "operacao",
                type: "date",
                nullable: true,
                oldClrType: typeof(DateOnly),
                oldType: "date");

            migrationBuilder.AddColumn<Guid>(
                name: "categoria_id",
                table: "operacao",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "competencia",
                table: "operacao",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<DateOnly>(
                name: "competencia_original",
                table: "operacao",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "descricao",
                table: "operacao",
                type: "character varying(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "destino_id",
                table: "operacao",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observacoes",
                table: "operacao",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "origem_id",
                table: "operacao",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "situacao",
                table: "operacao",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "tarifa",
                table: "operacao",
                type: "numeric(19,2)",
                precision: 19,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "valor_previsto_original",
                table: "operacao",
                type: "numeric(19,2)",
                precision: 19,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "vencimento",
                table: "operacao",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "vencimento_original",
                table: "operacao",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "versao",
                table: "operacao",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "vinculo",
                table: "operacao",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "comando_caixa",
                columns: table => new
                {
                    espaco_id = table.Column<Guid>(type: "uuid", nullable: false),
                    autor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    chave = table.Column<Guid>(type: "uuid", nullable: false),
                    hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    operacao_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_comando_caixa", x => new { x.espaco_id, x.autor_id, x.chave });
                    table.ForeignKey(
                        name: "FK_comando_caixa_AspNetUsers_autor_id",
                        column: x => x.autor_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_comando_caixa_operacao_espaco_id_operacao_id",
                        columns: x => new { x.espaco_id, x.operacao_id },
                        principalTable: "operacao",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "revisao_caixa",
                columns: table => new
                {
                    espaco_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operacao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    versao = table.Column<int>(type: "integer", nullable: false),
                    autor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    registrado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    anterior = table.Column<string>(type: "jsonb", nullable: false),
                    acao = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_revisao_caixa", x => new { x.espaco_id, x.operacao_id, x.versao });
                    table.ForeignKey(
                        name: "FK_revisao_caixa_AspNetUsers_autor_id",
                        column: x => x.autor_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_revisao_caixa_operacao_espaco_id_operacao_id",
                        columns: x => new { x.espaco_id, x.operacao_id },
                        principalTable: "operacao",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_operacao_espaco_id_categoria_id",
                table: "operacao",
                columns: new[] { "espaco_id", "categoria_id" });

            migrationBuilder.CreateIndex(
                name: "IX_operacao_espaco_id_destino_id",
                table: "operacao",
                columns: new[] { "espaco_id", "destino_id" });

            migrationBuilder.CreateIndex(
                name: "IX_operacao_espaco_id_situacao_competencia",
                table: "operacao",
                columns: new[] { "espaco_id", "situacao", "competencia" });

            migrationBuilder.CreateIndex(
                name: "ux_operacao_vinculo_unico",
                table: "operacao",
                columns: new[] { "espaco_id", "origem_id", "vinculo" },
                unique: true,
                filter: "vinculo IN (2, 3, 4)");

            migrationBuilder.Sql("""
                UPDATE operacao
                SET situacao = 2, competencia = data_efetiva,
                    descricao = CASE tipo WHEN 1 THEN 'Abertura de conta' ELSE 'Ajuste manual' END,
                    observacoes = justificativa
                WHERE tipo IN (1, 2);
                """);

            migrationBuilder.AddCheckConstraint(
                name: "ck_operacao_destino",
                table: "operacao",
                sql: "tarifa >= 0 AND (destino_id IS NULL OR destino_id <> conta_id) AND (tipo = 6 OR (tipo = 5 AND destino_id IS NOT NULL AND ((tarifa = 0 AND categoria_id IS NULL) OR (tarifa > 0 AND categoria_id IS NOT NULL))) OR (tipo IN (1, 2, 3, 4) AND destino_id IS NULL AND tarifa = 0 AND ((tipo IN (1, 2) AND categoria_id IS NULL) OR (tipo IN (3, 4) AND categoria_id IS NOT NULL))))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_operacao_situacao",
                table: "operacao",
                sql: "(situacao = 2 AND data_efetiva IS NOT NULL) OR (situacao IN (1, 3) AND data_efetiva IS NULL AND vencimento IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_operacao_tipo",
                table: "operacao",
                sql: "tipo BETWEEN 1 AND 6 AND ((tipo = 1 AND situacao = 2) OR (tipo = 2 AND valor <> 0 AND situacao = 2) OR (tipo IN (3, 4, 5) AND valor > 0) OR (tipo = 6 AND situacao = 2 AND valor > 0))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_operacao_vinculo",
                table: "operacao",
                sql: "(vinculo IS NULL AND origem_id IS NULL AND tipo <> 6) OR (origem_id IS NOT NULL AND vinculo IS NOT NULL AND origem_id <> id AND ((vinculo IN (1, 2, 4) AND tipo = 6) OR (vinculo = 3 AND tipo IN (2, 3, 4, 5))))");

            migrationBuilder.CreateIndex(
                name: "IX_comando_caixa_autor_id",
                table: "comando_caixa",
                column: "autor_id");

            migrationBuilder.CreateIndex(
                name: "IX_comando_caixa_espaco_id_operacao_id",
                table: "comando_caixa",
                columns: new[] { "espaco_id", "operacao_id" });

            migrationBuilder.CreateIndex(
                name: "IX_revisao_caixa_autor_id",
                table: "revisao_caixa",
                column: "autor_id");

            migrationBuilder.AddForeignKey(
                name: "FK_operacao_categoria_espaco_id_categoria_id",
                table: "operacao",
                columns: new[] { "espaco_id", "categoria_id" },
                principalTable: "categoria",
                principalColumns: new[] { "espaco_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_operacao_conta_espaco_id_destino_id",
                table: "operacao",
                columns: new[] { "espaco_id", "destino_id" },
                principalTable: "conta",
                principalColumns: new[] { "espaco_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_operacao_operacao_espaco_id_origem_id",
                table: "operacao",
                columns: new[] { "espaco_id", "origem_id" },
                principalTable: "operacao",
                principalColumns: new[] { "espaco_id", "id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $guard$
                BEGIN
                    IF EXISTS (SELECT 1 FROM operacao WHERE tipo > 2)
                       OR EXISTS (SELECT 1 FROM comando_caixa) THEN
                        RAISE EXCEPTION 'O downgrade removeria registros do motor de movimentações.';
                    END IF;
                END $guard$;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_operacao_categoria_espaco_id_categoria_id",
                table: "operacao");

            migrationBuilder.DropForeignKey(
                name: "FK_operacao_conta_espaco_id_destino_id",
                table: "operacao");

            migrationBuilder.DropForeignKey(
                name: "FK_operacao_operacao_espaco_id_origem_id",
                table: "operacao");

            migrationBuilder.DropTable(
                name: "comando_caixa");

            migrationBuilder.DropTable(
                name: "revisao_caixa");

            migrationBuilder.DropIndex(
                name: "IX_operacao_espaco_id_categoria_id",
                table: "operacao");

            migrationBuilder.DropIndex(
                name: "IX_operacao_espaco_id_destino_id",
                table: "operacao");

            migrationBuilder.DropIndex(
                name: "IX_operacao_espaco_id_situacao_competencia",
                table: "operacao");

            migrationBuilder.DropIndex(
                name: "ux_operacao_vinculo_unico",
                table: "operacao");

            migrationBuilder.DropCheckConstraint(
                name: "ck_operacao_destino",
                table: "operacao");

            migrationBuilder.DropCheckConstraint(
                name: "ck_operacao_situacao",
                table: "operacao");

            migrationBuilder.DropCheckConstraint(
                name: "ck_operacao_tipo",
                table: "operacao");

            migrationBuilder.DropCheckConstraint(
                name: "ck_operacao_vinculo",
                table: "operacao");

            migrationBuilder.DropColumn(
                name: "categoria_id",
                table: "operacao");

            migrationBuilder.DropColumn(
                name: "competencia",
                table: "operacao");

            migrationBuilder.DropColumn(
                name: "competencia_original",
                table: "operacao");

            migrationBuilder.DropColumn(
                name: "descricao",
                table: "operacao");

            migrationBuilder.DropColumn(
                name: "destino_id",
                table: "operacao");

            migrationBuilder.DropColumn(
                name: "observacoes",
                table: "operacao");

            migrationBuilder.DropColumn(
                name: "origem_id",
                table: "operacao");

            migrationBuilder.DropColumn(
                name: "situacao",
                table: "operacao");

            migrationBuilder.DropColumn(
                name: "tarifa",
                table: "operacao");

            migrationBuilder.DropColumn(
                name: "valor_previsto_original",
                table: "operacao");

            migrationBuilder.DropColumn(
                name: "vencimento",
                table: "operacao");

            migrationBuilder.DropColumn(
                name: "vencimento_original",
                table: "operacao");

            migrationBuilder.DropColumn(
                name: "versao",
                table: "operacao");

            migrationBuilder.DropColumn(
                name: "vinculo",
                table: "operacao");

            migrationBuilder.AlterColumn<DateOnly>(
                name: "data_efetiva",
                table: "operacao",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1),
                oldClrType: typeof(DateOnly),
                oldType: "date",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_operacao_caixa",
                table: "operacao",
                sql: "(tipo = 1 AND justificativa IS NULL) OR (tipo = 2 AND valor <> 0 AND justificativa IS NOT NULL AND length(btrim(justificativa)) > 0)");
        }
    }
}
