using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BolaoVille.Data.Migracoes
{
    /// <summary>
    /// O Jogo dos Animais saiu do site: apaga o histórico de sorteios dele (e,
    /// por garantia, rateios e próximo concurso, que ele não costuma ter). Roda
    /// sozinha ao publicar (o Program.cs aplica as migrações ao iniciar).
    /// Concursos não são tocados: a modalidade nunca pôde ser escolhida para um
    /// concurso. Não há volta: o <see cref="Down"/> não recria os sorteios.
    /// </summary>
    public partial class RemoverJogoDosAnimais : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM sorteios WHERE loteria = 'JogoDosAnimais';
                DELETE FROM rateios WHERE loteria = 'JogoDosAnimais';
                DELETE FROM proximos_concursos WHERE loteria = 'JogoDosAnimais';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Os sorteios apagados não voltam (o arquivo de histórico também saiu do projeto).
        }
    }
}
