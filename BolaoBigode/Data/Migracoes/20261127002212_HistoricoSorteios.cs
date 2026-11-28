using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BolaoBigode.Data.Migracoes
{
    /// <inheritdoc />
    public partial class HistoricoSorteios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "sorteios",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    loteria = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    sequencia = table.Column<int>(type: "integer", nullable: false),
                    extracao = table.Column<short>(type: "smallint", nullable: false),
                    dezenas = table.Column<int[]>(type: "integer[]", nullable: false),
                    numero_concurso = table.Column<int>(type: "integer", nullable: true),
                    data = table.Column<DateOnly>(type: "date", nullable: true),
                    criado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sorteios", x => x.id);
                    table.CheckConstraint("ck_sorteios_dezenas", "cardinality(dezenas) > 0");
                    table.CheckConstraint("ck_sorteios_extracao", "extracao IN (1, 2)");
                    table.CheckConstraint("ck_sorteios_sequencia", "sequencia > 0");
                });

            migrationBuilder.CreateIndex(
                name: "ix_sorteios_loteria_sequencia_extracao",
                table: "sorteios",
                columns: new[] { "loteria", "sequencia", "extracao" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sorteios");
        }
    }
}
