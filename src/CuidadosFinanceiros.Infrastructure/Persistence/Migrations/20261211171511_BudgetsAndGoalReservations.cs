using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CuidadosFinanceiros.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BudgetsAndGoalReservations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "comando_planejamento",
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
                    table.PrimaryKey("PK_comando_planejamento", x => new { x.espaco_id, x.autor_id, x.chave });
                    table.ForeignKey(
                        name: "FK_comando_planejamento_AspNetUsers_autor_id",
                        column: x => x.autor_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_comando_planejamento_espaco_financeiro_espaco_id",
                        column: x => x.espaco_id,
                        principalTable: "espaco_financeiro",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "meta",
                columns: table => new
                {
                    espaco_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nome = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    descricao = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    objetivo = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    prazo = table.Column<DateOnly>(type: "date", nullable: true),
                    prioridade = table.Column<int>(type: "integer", nullable: false),
                    criada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    arquivada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    versao = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_meta", x => new { x.espaco_id, x.id });
                    table.CheckConstraint("ck_meta_objetivo", "objetivo > 0 AND prioridade IN (1, 2, 3) AND versao >= 0");
                    table.ForeignKey(
                        name: "FK_meta_espaco_financeiro_espaco_id",
                        column: x => x.espaco_id,
                        principalTable: "espaco_financeiro",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "orcamento",
                columns: table => new
                {
                    espaco_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mes = table.Column<DateOnly>(type: "date", nullable: false),
                    categoria_id = table.Column<Guid>(type: "uuid", nullable: true),
                    versao = table.Column<int>(type: "integer", nullable: false),
                    limite = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    autor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    registrado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_orcamento", x => new { x.espaco_id, x.id });
                    table.CheckConstraint("ck_orcamento_mes_limite", "EXTRACT(DAY FROM mes) = 1 AND limite > 0 AND versao > 0");
                    table.ForeignKey(
                        name: "FK_orcamento_AspNetUsers_autor_id",
                        column: x => x.autor_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_orcamento_categoria_espaco_id_categoria_id",
                        columns: x => new { x.espaco_id, x.categoria_id },
                        principalTable: "categoria",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_orcamento_espaco_financeiro_espaco_id",
                        column: x => x.espaco_id,
                        principalTable: "espaco_financeiro",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "movimento_reserva",
                columns: table => new
                {
                    espaco_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    meta_id = table.Column<Guid>(type: "uuid", nullable: false),
                    conta_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<int>(type: "integer", nullable: false),
                    valor = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    registrado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    autor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operacao_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_movimento_reserva", x => new { x.espaco_id, x.id });
                    table.CheckConstraint("ck_reserva_tipo_valor", "(tipo = 1 AND valor > 0 AND operacao_id IS NULL) OR (tipo = 2 AND valor < 0 AND operacao_id IS NULL) OR (tipo = 3 AND valor < 0 AND operacao_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_movimento_reserva_AspNetUsers_autor_id",
                        column: x => x.autor_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_movimento_reserva_conta_espaco_id_conta_id",
                        columns: x => new { x.espaco_id, x.conta_id },
                        principalTable: "conta",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_movimento_reserva_meta_espaco_id_meta_id",
                        columns: x => new { x.espaco_id, x.meta_id },
                        principalTable: "meta",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_movimento_reserva_operacao_espaco_id_operacao_id",
                        columns: x => new { x.espaco_id, x.operacao_id },
                        principalTable: "operacao",
                        principalColumns: new[] { "espaco_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_comando_planejamento_autor_id",
                table: "comando_planejamento",
                column: "autor_id");

            migrationBuilder.CreateIndex(
                name: "IX_movimento_reserva_autor_id",
                table: "movimento_reserva",
                column: "autor_id");

            migrationBuilder.CreateIndex(
                name: "IX_movimento_reserva_espaco_id_conta_id_meta_id",
                table: "movimento_reserva",
                columns: new[] { "espaco_id", "conta_id", "meta_id" });

            migrationBuilder.CreateIndex(
                name: "IX_movimento_reserva_espaco_id_meta_id_registrado_em",
                table: "movimento_reserva",
                columns: new[] { "espaco_id", "meta_id", "registrado_em" });

            migrationBuilder.CreateIndex(
                name: "IX_movimento_reserva_espaco_id_operacao_id_meta_id_conta_id",
                table: "movimento_reserva",
                columns: new[] { "espaco_id", "operacao_id", "meta_id", "conta_id" },
                unique: true,
                filter: "operacao_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_orcamento_autor_id",
                table: "orcamento",
                column: "autor_id");

            migrationBuilder.CreateIndex(
                name: "IX_orcamento_espaco_id_categoria_id",
                table: "orcamento",
                columns: new[] { "espaco_id", "categoria_id" });

            migrationBuilder.CreateIndex(
                name: "IX_orcamento_espaco_id_mes_categoria_id",
                table: "orcamento",
                columns: new[] { "espaco_id", "mes", "categoria_id" });

            migrationBuilder.CreateIndex(
                name: "IX_orcamento_espaco_id_mes_categoria_id_versao",
                table: "orcamento",
                columns: new[] { "espaco_id", "mes", "categoria_id", "versao" },
                unique: true,
                filter: "categoria_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_orcamento_espaco_id_mes_versao",
                table: "orcamento",
                columns: new[] { "espaco_id", "mes", "versao" },
                unique: true,
                filter: "categoria_id IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "comando_planejamento");

            migrationBuilder.DropTable(
                name: "movimento_reserva");

            migrationBuilder.DropTable(
                name: "orcamento");

            migrationBuilder.DropTable(
                name: "meta");
        }
    }
}
