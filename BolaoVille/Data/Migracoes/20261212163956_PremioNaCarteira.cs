using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BolaoVille.Data.Migracoes
{
    /// <inheritdoc />
    public partial class PremioNaCarteira : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_lancamentos_carteira_concurso_id_participante_id_tipo",
                table: "lancamentos_carteira");

            migrationBuilder.DropCheckConstraint(
                name: "ck_lancamentos_carteira_sinal",
                table: "lancamentos_carteira");

            migrationBuilder.CreateIndex(
                name: "ix_lancamentos_carteira_concurso_id_participante_id_tipo",
                table: "lancamentos_carteira",
                columns: new[] { "concurso_id", "participante_id", "tipo" },
                unique: true,
                filter: "tipo IN ('DepositoAvulso', 'ApostaConcurso', 'PremioConcurso')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lancamentos_carteira_sinal",
                table: "lancamentos_carteira",
                sql: "(tipo IN ('PixRecebido', 'DepositoAvulso', 'Credito', 'PremioConcurso') AND valor > 0) OR (tipo IN ('ApostaConcurso', 'Debito') AND valor < 0)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // O tipo deixa de existir: os pagamentos de prêmio saem das carteiras.
            migrationBuilder.Sql("DELETE FROM lancamentos_carteira WHERE tipo = 'PremioConcurso';");

            migrationBuilder.DropIndex(
                name: "ix_lancamentos_carteira_concurso_id_participante_id_tipo",
                table: "lancamentos_carteira");

            migrationBuilder.DropCheckConstraint(
                name: "ck_lancamentos_carteira_sinal",
                table: "lancamentos_carteira");

            migrationBuilder.CreateIndex(
                name: "ix_lancamentos_carteira_concurso_id_participante_id_tipo",
                table: "lancamentos_carteira",
                columns: new[] { "concurso_id", "participante_id", "tipo" },
                unique: true,
                filter: "tipo IN ('DepositoAvulso', 'ApostaConcurso')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lancamentos_carteira_sinal",
                table: "lancamentos_carteira",
                sql: "(tipo IN ('PixRecebido', 'DepositoAvulso', 'Credito') AND valor > 0) OR (tipo IN ('ApostaConcurso', 'Debito') AND valor < 0)");
        }
    }
}
