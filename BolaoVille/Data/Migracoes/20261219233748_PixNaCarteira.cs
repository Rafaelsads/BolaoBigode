using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BolaoVille.Data.Migracoes
{
    /// <summary>
    /// Os PIX passam a ser da carteira: importados na tela Carteiras, sem
    /// concurso. O concurso recebe o valor de cada participante pela vinculação,
    /// que lança a aposta como saída da carteira.
    /// </summary>
    public partial class PixNaCarteira : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_lancamentos_carteira_concurso",
                table: "lancamentos_carteira");

            migrationBuilder.AlterColumn<int>(
                name: "concurso_id",
                table: "pix_recebidos",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lancamentos_carteira_concurso",
                table: "lancamentos_carteira",
                sql: "tipo IN ('PixRecebido', 'DepositoAvulso', 'Credito', 'Debito') OR concurso_id IS NOT NULL");

            // Nos concursos da carteira, os PIX e o depósito avulso já lançados
            // deixam de ser do concurso e ficam só na carteira (o avulso guarda na
            // descrição o concurso em que foi informado). A aposta (saída) continua
            // com o mesmo valor: os saldos das carteiras e o rateio não mudam.
            // Os concursos anteriores à carteira ficam como estão.
            migrationBuilder.Sql("""
                UPDATE lancamentos_carteira l
                   SET concurso_id = NULL,
                       descricao = left(l.descricao || ' · informado em ' || c.titulo, 200)
                  FROM concursos c
                 WHERE c.id = l.concurso_id AND c.lanca_na_carteira AND l.tipo = 'DepositoAvulso';

                UPDATE lancamentos_carteira l
                   SET concurso_id = NULL
                  FROM concursos c
                 WHERE c.id = l.concurso_id AND c.lanca_na_carteira AND l.tipo = 'PixRecebido';

                UPDATE pix_recebidos p
                   SET concurso_id = NULL
                  FROM concursos c
                 WHERE c.id = p.concurso_id AND c.lanca_na_carteira;

                UPDATE apostas a
                   SET valor_avulso = 0
                  FROM concursos c
                 WHERE c.id = a.concurso_id AND c.lanca_na_carteira AND a.valor_avulso <> 0;
                """);
        }

        /// <summary>
        /// Volta o esquema. Os PIX não voltam para os concursos (não se sabe mais a
        /// que concurso cada um iria): com PIX importados na carteira, a coluna não
        /// pode voltar a ser obrigatória e a migração falha sem mudar nada.
        /// </summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_lancamentos_carteira_concurso",
                table: "lancamentos_carteira");

            migrationBuilder.AlterColumn<int>(
                name: "concurso_id",
                table: "pix_recebidos",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_lancamentos_carteira_concurso",
                table: "lancamentos_carteira",
                sql: "tipo IN ('Credito', 'Debito') OR concurso_id IS NOT NULL");
        }
    }
}
