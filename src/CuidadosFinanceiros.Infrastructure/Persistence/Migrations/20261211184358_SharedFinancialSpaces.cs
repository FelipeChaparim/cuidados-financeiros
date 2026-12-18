using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CuidadosFinanceiros.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SharedFinancialSpaces : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "nome_exibicao",
                table: "associacao",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "convite",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    espaco_id = table.Column<Guid>(type: "uuid", nullable: false),
                    destinatario = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    resumo_token = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    nome_exibicao = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    papel = table.Column<int>(type: "integer", nullable: false),
                    emitido_por = table.Column<Guid>(type: "uuid", nullable: false),
                    emitido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expira_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revogado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    aceito_por = table.Column<Guid>(type: "uuid", nullable: true),
                    aceito_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_convite", x => x.id);
                    table.CheckConstraint("ck_convite_aceite", "(aceito_por IS NULL AND aceito_em IS NULL) OR (aceito_por IS NOT NULL AND aceito_em IS NOT NULL AND revogado_em IS NULL)");
                    table.CheckConstraint("ck_convite_papel", "papel IN (2, 3)");
                    table.CheckConstraint("ck_convite_validade", "expira_em > emitido_em");
                    table.ForeignKey(
                        name: "FK_convite_AspNetUsers_aceito_por",
                        column: x => x.aceito_por,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_convite_AspNetUsers_emitido_por",
                        column: x => x.emitido_por,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_convite_espaco_financeiro_espaco_id",
                        column: x => x.espaco_id,
                        principalTable: "espaco_financeiro",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_evento_auditoria_espaco_espaco_id_recurso_id_ocorrido_em",
                table: "evento_auditoria_espaco",
                columns: new[] { "espaco_id", "recurso_id", "ocorrido_em" });

            migrationBuilder.CreateIndex(
                name: "IX_convite_aceito_por",
                table: "convite",
                column: "aceito_por");

            migrationBuilder.CreateIndex(
                name: "IX_convite_emitido_por",
                table: "convite",
                column: "emitido_por");

            migrationBuilder.CreateIndex(
                name: "IX_convite_espaco_id_destinatario",
                table: "convite",
                columns: new[] { "espaco_id", "destinatario" },
                unique: true,
                filter: "aceito_em IS NULL AND revogado_em IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_convite_espaco_id_emitido_em",
                table: "convite",
                columns: new[] { "espaco_id", "emitido_em" });

            migrationBuilder.CreateIndex(
                name: "IX_convite_resumo_token",
                table: "convite",
                column: "resumo_token",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "convite");

            migrationBuilder.DropIndex(
                name: "IX_evento_auditoria_espaco_espaco_id_recurso_id_ocorrido_em",
                table: "evento_auditoria_espaco");

            migrationBuilder.DropColumn(
                name: "nome_exibicao",
                table: "associacao");
        }
    }
}
