using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BolaoVille.Data.Migracoes
{
    /// <summary>
    /// Tabela dos jogos favoritos (de qualquer modalidade), já com os oito da
    /// Mega-Sena que o bolão mais repete. Entram uma única vez: os que forem
    /// excluídos na tela não voltam.
    /// </summary>
    public partial class JogosFavoritos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "jogos_favoritos",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    loteria = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    dezenas = table.Column<int[]>(type: "integer[]", nullable: false),
                    criado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_jogos_favoritos", x => x.id);
                    table.CheckConstraint("ck_jogos_favoritos_dezenas", "cardinality(dezenas) > 0");
                });

            migrationBuilder.CreateIndex(
                name: "ix_jogos_favoritos_loteria_dezenas",
                table: "jogos_favoritos",
                columns: new[] { "loteria", "dezenas" },
                unique: true);

            migrationBuilder.Sql("""
                INSERT INTO jogos_favoritos (loteria, dezenas, criado_em) VALUES
                    ('MegaSena', ARRAY[1,4,22,34,47,51], now()),
                    ('MegaSena', ARRAY[3,5,12,18,25,38], now()),
                    ('MegaSena', ARRAY[4,12,17,27,33,40], now()),
                    ('MegaSena', ARRAY[10,11,24,38,39,41], now()),
                    ('MegaSena', ARRAY[1,3,8,25,53,55], now()),
                    ('MegaSena', ARRAY[3,15,25,36,41,47], now()),
                    ('MegaSena', ARRAY[1,5,10,18,23,55], now()),
                    ('MegaSena', ARRAY[7,14,25,33,49,56], now());
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "jogos_favoritos");
        }
    }
}
