using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BolaoBigode.Data.Migracoes
{
    /// <inheritdoc />
    public partial class ResultadosApi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "proximos_concursos",
                columns: table => new
                {
                    loteria = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    numero = table.Column<int>(type: "integer", nullable: false),
                    data = table.Column<DateOnly>(type: "date", nullable: true),
                    valor_estimado = table.Column<decimal>(type: "numeric(16,2)", precision: 16, scale: 2, nullable: false),
                    acumulado = table.Column<bool>(type: "boolean", nullable: false),
                    ultimo_concurso = table.Column<int>(type: "integer", nullable: false),
                    atualizado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_proximos_concursos", x => x.loteria);
                    table.CheckConstraint("ck_proximos_concursos_numero", "numero > 0");
                });

            migrationBuilder.CreateTable(
                name: "rateios",
                columns: table => new
                {
                    loteria = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    numero_concurso = table.Column<int>(type: "integer", nullable: false),
                    faixa = table.Column<int>(type: "integer", nullable: false),
                    descricao = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    acertos = table.Column<int>(type: "integer", nullable: true),
                    sorteio = table.Column<short>(type: "smallint", nullable: false),
                    ganhadores = table.Column<int>(type: "integer", nullable: false),
                    valor_premio = table.Column<decimal>(type: "numeric(16,2)", precision: 16, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rateios", x => new { x.loteria, x.numero_concurso, x.faixa });
                    table.CheckConstraint("ck_rateios_faixa", "faixa > 0");
                    table.CheckConstraint("ck_rateios_ganhadores", "ganhadores >= 0");
                    table.CheckConstraint("ck_rateios_sorteio", "sorteio IN (1, 2)");
                    table.CheckConstraint("ck_rateios_valor", "valor_premio >= 0");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "proximos_concursos");

            migrationBuilder.DropTable(
                name: "rateios");
        }
    }
}
