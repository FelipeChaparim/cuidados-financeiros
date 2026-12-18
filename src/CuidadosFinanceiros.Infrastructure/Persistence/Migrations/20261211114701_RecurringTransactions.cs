using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CuidadosFinanceiros.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RecurringTransactions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "serie_recorrente",
                columns: table => new
                {
                    espaco_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    autor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<int>(type: "integer", nullable: false),
                    hash_solicitacao = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    situacao = table.Column<int>(type: "integer", nullable: false),
                    proxima_sequencia = table.Column<int>(type: "integer", nullable: false),
                    proxima_data = table.Column<DateOnly>(type: "date", nullable: true),
                    suspensa_desde = table.Column<DateOnly>(type: "date", nullable: true),
                    processada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    versao = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_serie_recorrente", x => new { x.espaco_id, x.id });
                    table.CheckConstraint("ck_serie_estado", "(situacao = 1 AND suspensa_desde IS NULL) OR (situacao IN (2, 3) AND suspensa_desde IS NOT NULL)");
                    table.CheckConstraint("ck_serie_sequencia", "proxima_sequencia >= 0 AND versao >= 0");
                    table.CheckConstraint("ck_serie_tipo", "tipo IN (1, 2, 3)");
                    table.ForeignKey(
                        name: "FK_serie_recorrente_AspNetUsers_autor_id",
                        column: x => x.autor_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_serie_recorrente_espaco_financeiro_espaco_id",
                        column: x => x.espaco_id,
                        principalTable: "espaco_financeiro",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "versao_serie",
                columns: table => new
                {
                    espaco_id = table.Column<Guid>(type: "uuid", nullable: false),
                    serie_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    autor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequencia_inicial = table.Column<int>(type: "integer", nullable: false),
                    substituida_na_versao = table.Column<int>(type: "integer", nullable: true),
                    assinatura = table.Column<bool>(type: "boolean", nullable: false),
                    descricao = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    valor = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    categoria_id = table.Column<Guid>(type: "uuid", nullable: false),
                    conta_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cartao_id = table.Column<Guid>(type: "uuid", nullable: true),
                    data_inicial = table.Column<DateOnly>(type: "date", nullable: false),
                    data_final = table.Column<DateOnly>(type: "date", nullable: true),
                    quantidade = table.Column<int>(type: "integer", nullable: true),
                    frequencia = table.Column<int>(type: "integer", nullable: false),
                    intervalo = table.Column<int>(type: "integer", nullable: true),
                    dia_ancora = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_versao_serie", x => new { x.espaco_id, x.serie_id, x.id });
                    table.CheckConstraint("ck_versao_serie_calendario", "sequencia_inicial >= 0 AND (data_final IS NULL OR data_final >= data_inicial) AND (quantidade IS NULL OR quantidade > 0) AND (dia_ancora IS NULL OR dia_ancora BETWEEN 1 AND 31) AND ((frequencia BETWEEN 1 AND 7 AND intervalo IS NULL) OR (frequencia IN (8, 9) AND intervalo IS NOT NULL AND intervalo > 0))");
                    table.CheckConstraint("ck_versao_serie_origem", "(conta_id IS NULL) <> (cartao_id IS NULL)");
                    table.CheckConstraint("ck_versao_serie_valor", "valor > 0");
                    table.ForeignKey(
                        name: "FK_versao_serie_AspNetUsers_autor_id",
                        column: x => x.autor_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_versao_serie_cartao_credito_espaco_id_cartao_id",
                        columns: x => new { x.espaco_id, x.cartao_id },
                        principalTable: "cartao_credito",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_versao_serie_categoria_espaco_id_categoria_id",
                        columns: x => new { x.espaco_id, x.categoria_id },
                        principalTable: "categoria",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_versao_serie_conta_espaco_id_conta_id",
                        columns: x => new { x.espaco_id, x.conta_id },
                        principalTable: "conta",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_versao_serie_serie_recorrente_espaco_id_serie_id",
                        columns: x => new { x.espaco_id, x.serie_id },
                        principalTable: "serie_recorrente",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ocorrencia_recorrente",
                columns: table => new
                {
                    espaco_id = table.Column<Guid>(type: "uuid", nullable: false),
                    serie_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequencia = table.Column<int>(type: "integer", nullable: false),
                    versao_serie_id = table.Column<Guid>(type: "uuid", nullable: false),
                    data_programada = table.Column<DateOnly>(type: "date", nullable: false),
                    data_prevista = table.Column<DateOnly>(type: "date", nullable: false),
                    valor = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    suspensa = table.Column<bool>(type: "boolean", nullable: false),
                    manual = table.Column<bool>(type: "boolean", nullable: false),
                    pulada = table.Column<bool>(type: "boolean", nullable: false),
                    operacao_id = table.Column<Guid>(type: "uuid", nullable: true),
                    versao_operacao = table.Column<int>(type: "integer", nullable: true),
                    compra_id = table.Column<Guid>(type: "uuid", nullable: true),
                    versao = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ocorrencia_recorrente", x => new { x.espaco_id, x.serie_id, x.sequencia });
                    table.CheckConstraint("ck_ocorrencia_excecao", "NOT pulada OR (manual AND compra_id IS NULL)");
                    table.CheckConstraint("ck_ocorrencia_sequencia", "sequencia >= 0 AND versao >= 0");
                    table.CheckConstraint("ck_ocorrencia_valor", "valor > 0");
                    table.CheckConstraint("ck_ocorrencia_vinculo", "(operacao_id IS NULL OR compra_id IS NULL) AND ((operacao_id IS NULL) = (versao_operacao IS NULL))");
                    table.ForeignKey(
                        name: "FK_ocorrencia_recorrente_compra_cartao_espaco_id_compra_id",
                        columns: x => new { x.espaco_id, x.compra_id },
                        principalTable: "compra_cartao",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ocorrencia_recorrente_operacao_espaco_id_operacao_id",
                        columns: x => new { x.espaco_id, x.operacao_id },
                        principalTable: "operacao",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ocorrencia_recorrente_versao_serie_espaco_id_serie_id_versa~",
                        columns: x => new { x.espaco_id, x.serie_id, x.versao_serie_id },
                        principalTable: "versao_serie",
                        principalColumns: new[] { "espaco_id", "serie_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ocorrencia_recorrente_espaco_id_compra_id",
                table: "ocorrencia_recorrente",
                columns: new[] { "espaco_id", "compra_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ocorrencia_recorrente_espaco_id_data_prevista",
                table: "ocorrencia_recorrente",
                columns: new[] { "espaco_id", "data_prevista" },
                filter: "operacao_id IS NULL AND compra_id IS NULL AND NOT pulada AND NOT suspensa");

            migrationBuilder.CreateIndex(
                name: "IX_ocorrencia_recorrente_espaco_id_operacao_id",
                table: "ocorrencia_recorrente",
                columns: new[] { "espaco_id", "operacao_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ocorrencia_recorrente_espaco_id_serie_id_versao_serie_id",
                table: "ocorrencia_recorrente",
                columns: new[] { "espaco_id", "serie_id", "versao_serie_id" });

            migrationBuilder.CreateIndex(
                name: "IX_serie_recorrente_autor_id",
                table: "serie_recorrente",
                column: "autor_id");

            migrationBuilder.CreateIndex(
                name: "IX_serie_recorrente_espaco_id_proxima_data",
                table: "serie_recorrente",
                columns: new[] { "espaco_id", "proxima_data" },
                filter: "proxima_data IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_versao_serie_autor_id",
                table: "versao_serie",
                column: "autor_id");

            migrationBuilder.CreateIndex(
                name: "IX_versao_serie_espaco_id_cartao_id",
                table: "versao_serie",
                columns: new[] { "espaco_id", "cartao_id" });

            migrationBuilder.CreateIndex(
                name: "IX_versao_serie_espaco_id_categoria_id",
                table: "versao_serie",
                columns: new[] { "espaco_id", "categoria_id" });

            migrationBuilder.CreateIndex(
                name: "IX_versao_serie_espaco_id_conta_id",
                table: "versao_serie",
                columns: new[] { "espaco_id", "conta_id" });

            migrationBuilder.CreateIndex(
                name: "IX_versao_serie_espaco_id_serie_id_sequencia_inicial",
                table: "versao_serie",
                columns: new[] { "espaco_id", "serie_id", "sequencia_inicial" },
                unique: true,
                filter: "substituida_na_versao IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ocorrencia_recorrente");

            migrationBuilder.DropTable(
                name: "versao_serie");

            migrationBuilder.DropTable(
                name: "serie_recorrente");
        }
    }
}
