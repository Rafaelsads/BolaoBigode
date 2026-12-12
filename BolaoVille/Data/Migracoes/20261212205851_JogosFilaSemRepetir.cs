using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BolaoVille.Data.Migracoes
{
    /// <inheritdoc />
    public partial class JogosFilaSemRepetir : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Dezenas em ordem crescente e, se algum jogo estiver repetido no mesmo
            // concurso, fica o pago (ou o primeiro enviado).
            migrationBuilder.Sql("""
                UPDATE jogos_fila SET dezenas = ARRAY(SELECT d FROM unnest(dezenas) AS d ORDER BY d);

                DELETE FROM jogos_fila
                WHERE id IN (
                    SELECT id FROM (
                        SELECT id, row_number() OVER (
                            PARTITION BY concurso_id, dezenas
                            ORDER BY jogo_id IS NULL, ordem) AS posicao
                        FROM jogos_fila) AS repetidos
                    WHERE posicao > 1);
                """);

            migrationBuilder.CreateIndex(
                name: "ix_jogos_fila_concurso_id_dezenas",
                table: "jogos_fila",
                columns: new[] { "concurso_id", "dezenas" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_jogos_fila_concurso_id_dezenas",
                table: "jogos_fila");
        }
    }
}
