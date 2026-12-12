using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BolaoVille.Data.Migracoes
{
    /// <inheritdoc />
    public partial class CarteiraParticipantes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "lanca_na_carteira",
                table: "concursos",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "lancamentos_carteira",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    participante_id = table.Column<int>(type: "integer", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    data = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    descricao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    valor = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    concurso_id = table.Column<int>(type: "integer", nullable: true),
                    pix_id = table.Column<long>(type: "bigint", nullable: true),
                    criado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lancamentos_carteira", x => x.id);
                    table.CheckConstraint("ck_lancamentos_carteira_concurso", "tipo IN ('Credito', 'Debito') OR concurso_id IS NOT NULL");
                    table.CheckConstraint("ck_lancamentos_carteira_pix", "(tipo = 'PixRecebido') = (pix_id IS NOT NULL)");
                    table.CheckConstraint("ck_lancamentos_carteira_sinal", "(tipo IN ('PixRecebido', 'DepositoAvulso', 'Credito') AND valor > 0) OR (tipo IN ('ApostaConcurso', 'Debito') AND valor < 0)");
                    table.ForeignKey(
                        name: "fk_lancamentos_carteira_concursos_concurso_id",
                        column: x => x.concurso_id,
                        principalTable: "concursos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lancamentos_carteira_participantes_participante_id",
                        column: x => x.participante_id,
                        principalTable: "participantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_lancamentos_carteira_pix_recebidos_pix_id",
                        column: x => x.pix_id,
                        principalTable: "pix_recebidos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lancamentos_carteira_concurso_id_participante_id_tipo",
                table: "lancamentos_carteira",
                columns: new[] { "concurso_id", "participante_id", "tipo" },
                unique: true,
                filter: "tipo IN ('DepositoAvulso', 'ApostaConcurso')");

            migrationBuilder.CreateIndex(
                name: "ix_lancamentos_carteira_participante_id_data",
                table: "lancamentos_carteira",
                columns: new[] { "participante_id", "data" });

            migrationBuilder.CreateIndex(
                name: "ix_lancamentos_carteira_pix_id",
                table: "lancamentos_carteira",
                column: "pix_id",
                unique: true);

            // A carteira passa a valer a partir do último concurso (o mesmo
            // em destaque na página inicial): só ele é marcado e só os dados
            // dele são lançados. Os concursos anteriores ficam de fora.
            // Mesmas regras de CarteiraRepository.Sincronizar: cada PIX vira
            // entrada, o valor avulso vira entrada e o total apostado vira saída.
            migrationBuilder.Sql("""
                UPDATE concursos SET lanca_na_carteira = true
                WHERE id = (SELECT id FROM concursos
                            ORDER BY data_sorteio IS NOT NULL DESC, data_sorteio DESC, criado_em DESC
                            LIMIT 1);

                INSERT INTO lancamentos_carteira (participante_id, concurso_id, pix_id, tipo, data, descricao, valor, criado_em)
                SELECT p.participante_id, p.concurso_id, p.id, 'PixRecebido', p.data_hora,
                       left('PIX recebido · ' || p.historico || ' · doc. ' || p.documento, 200), p.valor, now()
                FROM pix_recebidos p JOIN concursos c ON c.id = p.concurso_id
                WHERE c.lanca_na_carteira;

                INSERT INTO lancamentos_carteira (participante_id, concurso_id, tipo, data, descricao, valor, criado_em)
                SELECT a.participante_id, a.concurso_id, 'DepositoAvulso', c.criado_em AT TIME ZONE 'America/Sao_Paulo',
                       'Depósito avulso (fora do PIX)', a.valor_avulso, now()
                FROM apostas a JOIN concursos c ON c.id = a.concurso_id
                WHERE c.lanca_na_carteira AND a.valor_avulso > 0;

                INSERT INTO lancamentos_carteira (participante_id, concurso_id, tipo, data, descricao, valor, criado_em)
                SELECT a.participante_id, a.concurso_id, 'ApostaConcurso',
                       COALESCE(GREATEST(
                           (SELECT max(p.data_hora) FROM pix_recebidos p
                             WHERE p.concurso_id = a.concurso_id AND p.participante_id = a.participante_id),
                           CASE WHEN a.valor_avulso > 0 THEN c.criado_em AT TIME ZONE 'America/Sao_Paulo' END),
                           c.criado_em AT TIME ZONE 'America/Sao_Paulo'),
                       'Aposta no concurso', -a.valor, now()
                FROM apostas a JOIN concursos c ON c.id = a.concurso_id
                WHERE c.lanca_na_carteira AND a.valor > 0;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "lancamentos_carteira");

            migrationBuilder.DropColumn(
                name: "lanca_na_carteira",
                table: "concursos");
        }
    }
}
