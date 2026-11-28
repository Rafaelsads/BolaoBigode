using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BolaoBigode.Data.Migracoes
{
    /// <inheritdoc />
    public partial class ConcursoAnterior : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_apostas_valor",
                table: "apostas");

            migrationBuilder.AddColumn<int>(
                name: "concurso_anterior_id",
                table: "concursos",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_concursos_concurso_anterior_id",
                table: "concursos",
                column: "concurso_anterior_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_apostas_valor",
                table: "apostas",
                sql: "valor >= 0 AND resultado_anterior >= 0 AND valor + resultado_anterior > 0");

            migrationBuilder.AddForeignKey(
                name: "fk_concursos_concursos_concurso_anterior_id",
                table: "concursos",
                column: "concurso_anterior_id",
                principalTable: "concursos",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_concursos_concursos_concurso_anterior_id",
                table: "concursos");

            migrationBuilder.DropIndex(
                name: "ix_concursos_concurso_anterior_id",
                table: "concursos");

            migrationBuilder.DropCheckConstraint(
                name: "ck_apostas_valor",
                table: "apostas");

            migrationBuilder.DropColumn(
                name: "concurso_anterior_id",
                table: "concursos");

            migrationBuilder.AddCheckConstraint(
                name: "ck_apostas_valor",
                table: "apostas",
                sql: "valor > 0");
        }
    }
}
