using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BolaoBigode.Data.Migracoes
{
    /// <inheritdoc />
    public partial class PremiosFaixa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "premios_faixa",
                columns: table => new
                {
                    concurso_id = table.Column<int>(type: "integer", nullable: false),
                    acertos = table.Column<int>(type: "integer", nullable: false),
                    valor = table.Column<decimal>(type: "numeric(16,2)", precision: 16, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_premios_faixa", x => new { x.concurso_id, x.acertos });
                    table.CheckConstraint("ck_premios_faixa_acertos", "acertos > 0");
                    table.CheckConstraint("ck_premios_faixa_valor", "valor >= 0");
                    table.ForeignKey(
                        name: "fk_premios_faixa_concursos_concurso_id",
                        column: x => x.concurso_id,
                        principalTable: "concursos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "premios_faixa");
        }
    }
}
