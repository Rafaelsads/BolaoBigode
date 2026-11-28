using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BolaoBigode.Data.Migracoes
{
    /// <inheritdoc />
    public partial class CriacaoInicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "concursos",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    slug = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    titulo = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    loteria = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    numero_concurso = table.Column<int>(type: "integer", nullable: true),
                    data_sorteio = table.Column<DateOnly>(type: "date", nullable: true),
                    situacao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    premio = table.Column<decimal>(type: "numeric(16,2)", precision: 16, scale: 2, nullable: false),
                    valor_por_jogo = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    apostas_efetivadas = table.Column<int>(type: "integer", nullable: false),
                    percentual_administrador = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    percentual_reserva = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    resultado = table.Column<int[]>(type: "integer[]", nullable: true),
                    criado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    atualizado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_concursos", x => x.id);
                    table.CheckConstraint("ck_concursos_percentuais", "percentual_administrador >= 0 AND percentual_reserva >= 0 AND percentual_administrador + percentual_reserva <= 100");
                    table.CheckConstraint("ck_concursos_valores", "premio >= 0 AND valor_por_jogo >= 0 AND apostas_efetivadas >= 0");
                });

            migrationBuilder.CreateTable(
                name: "participantes",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    nome_normalizado = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    criado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_participantes", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "comprovantes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    concurso_id = table.Column<int>(type: "integer", nullable: false),
                    nome_original = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    tamanho = table.Column<long>(type: "bigint", nullable: false),
                    enviado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_comprovantes", x => x.id);
                    table.ForeignKey(
                        name: "fk_comprovantes_concursos_concurso_id",
                        column: x => x.concurso_id,
                        principalTable: "concursos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "jogos",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    concurso_id = table.Column<int>(type: "integer", nullable: false),
                    ordem = table.Column<int>(type: "integer", nullable: false),
                    dezenas = table.Column<int[]>(type: "integer[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_jogos", x => x.id);
                    table.ForeignKey(
                        name: "fk_jogos_concursos_concurso_id",
                        column: x => x.concurso_id,
                        principalTable: "concursos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "apostas",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    concurso_id = table.Column<int>(type: "integer", nullable: false),
                    participante_id = table.Column<int>(type: "integer", nullable: false),
                    valor = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    resultado_anterior = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_apostas", x => x.id);
                    table.CheckConstraint("ck_apostas_valor", "valor > 0");
                    table.ForeignKey(
                        name: "fk_apostas_concursos_concurso_id",
                        column: x => x.concurso_id,
                        principalTable: "concursos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_apostas_participantes_participante_id",
                        column: x => x.participante_id,
                        principalTable: "participantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "comprovantes_conteudo",
                columns: table => new
                {
                    comprovante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dados = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_comprovantes_conteudo", x => x.comprovante_id);
                    table.ForeignKey(
                        name: "fk_comprovantes_conteudo_comprovantes_comprovante_id",
                        column: x => x.comprovante_id,
                        principalTable: "comprovantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_apostas_concurso_id_participante_id",
                table: "apostas",
                columns: new[] { "concurso_id", "participante_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_apostas_participante_id",
                table: "apostas",
                column: "participante_id");

            migrationBuilder.CreateIndex(
                name: "ix_comprovantes_concurso_id",
                table: "comprovantes",
                column: "concurso_id");

            migrationBuilder.CreateIndex(
                name: "ix_concursos_data_sorteio_criado_em",
                table: "concursos",
                columns: new[] { "data_sorteio", "criado_em" });

            migrationBuilder.CreateIndex(
                name: "ix_concursos_slug",
                table: "concursos",
                column: "slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_jogos_concurso_id_ordem",
                table: "jogos",
                columns: new[] { "concurso_id", "ordem" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_participantes_nome_normalizado",
                table: "participantes",
                column: "nome_normalizado",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "apostas");

            migrationBuilder.DropTable(
                name: "comprovantes_conteudo");

            migrationBuilder.DropTable(
                name: "jogos");

            migrationBuilder.DropTable(
                name: "participantes");

            migrationBuilder.DropTable(
                name: "comprovantes");

            migrationBuilder.DropTable(
                name: "concursos");
        }
    }
}
