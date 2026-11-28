using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BolaoBigode.Data.Migracoes
{
    /// <inheritdoc />
    public partial class PixRecebidos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "valor_avulso",
                table: "apostas",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            // Apostas anteriores (sem PIX) passam a contar como valor avulso,
            // para o total continuar igual quando for recalculado.
            migrationBuilder.Sql("UPDATE apostas SET valor_avulso = valor;");

            migrationBuilder.CreateTable(
                name: "pix_recebidos",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    concurso_id = table.Column<int>(type: "integer", nullable: false),
                    participante_id = table.Column<int>(type: "integer", nullable: false),
                    data_hora = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    documento = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    historico = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    nome_extrato = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    valor = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    importado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pix_recebidos", x => x.id);
                    table.CheckConstraint("ck_pix_recebidos_valor", "valor > 0");
                    table.ForeignKey(
                        name: "fk_pix_recebidos_concursos_concurso_id",
                        column: x => x.concurso_id,
                        principalTable: "concursos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_pix_recebidos_participantes_participante_id",
                        column: x => x.participante_id,
                        principalTable: "participantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_apostas_valor_avulso",
                table: "apostas",
                sql: "valor_avulso >= 0");

            migrationBuilder.CreateIndex(
                name: "ix_pix_recebidos_concurso_id",
                table: "pix_recebidos",
                column: "concurso_id");

            migrationBuilder.CreateIndex(
                name: "ix_pix_recebidos_data_hora_documento_valor",
                table: "pix_recebidos",
                columns: new[] { "data_hora", "documento", "valor" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_pix_recebidos_participante_id",
                table: "pix_recebidos",
                column: "participante_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "pix_recebidos");

            migrationBuilder.DropCheckConstraint(
                name: "ck_apostas_valor_avulso",
                table: "apostas");

            migrationBuilder.DropColumn(
                name: "valor_avulso",
                table: "apostas");
        }
    }
}
