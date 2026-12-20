using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BolaoVille.Data.Migracoes
{
    /// <summary>
    /// Cada participante tem um só valor em cada concurso, o valor apostado: o
    /// antigo saldo em conta passa a fazer parte dele, e o avulso (que já estava
    /// somado ao valor) deixa de ser guardado à parte. Nem a parte de cada um no
    /// rateio nem os saldos das carteiras mudam.
    /// </summary>
    public partial class ValorApostado : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_apostas_valor",
                table: "apostas");

            migrationBuilder.DropCheckConstraint(
                name: "ck_apostas_valor_avulso",
                table: "apostas");

            // A aposta na carteira já era o valor mais o saldo em conta: só a descrição muda.
            migrationBuilder.Sql("""
                UPDATE apostas
                   SET valor = valor + saldo_em_conta
                 WHERE saldo_em_conta <> 0;

                UPDATE lancamentos_carteira
                   SET descricao = 'Aposta no concurso'
                 WHERE tipo = 'ApostaConcurso' AND descricao LIKE 'Aposta no concurso (inclui %';
                """);

            migrationBuilder.RenameColumn(
                name: "valor",
                table: "apostas",
                newName: "valor_apostado");

            migrationBuilder.DropColumn(
                name: "saldo_em_conta",
                table: "apostas");

            migrationBuilder.DropColumn(
                name: "valor_avulso",
                table: "apostas");

            migrationBuilder.AddCheckConstraint(
                name: "ck_apostas_valor_apostado",
                table: "apostas",
                sql: "valor_apostado > 0");
        }

        /// <summary>
        /// Volta o esquema. O saldo em conta e o avulso não voltam separados: o
        /// valor apostado inteiro fica no valor, com os dois em zero.
        /// </summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_apostas_valor_apostado",
                table: "apostas");

            migrationBuilder.RenameColumn(
                name: "valor_apostado",
                table: "apostas",
                newName: "valor");

            migrationBuilder.AddColumn<decimal>(
                name: "saldo_em_conta",
                table: "apostas",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "valor_avulso",
                table: "apostas",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddCheckConstraint(
                name: "ck_apostas_valor",
                table: "apostas",
                sql: "valor >= 0 AND saldo_em_conta >= 0 AND valor + saldo_em_conta > 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_apostas_valor_avulso",
                table: "apostas",
                sql: "valor_avulso >= 0");
        }
    }
}
