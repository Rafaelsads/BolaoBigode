using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BolaoVille.Data.Migracoes
{
    /// <summary>
    /// Tabela dos aceites das regras: nome, versão aceita, data e hora e a
    /// declaração de ter 18 anos ou mais. Só cria a tabela; nenhum dado muda.
    /// </summary>
    public partial class AceitesRegras : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "aceites_regras",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    nome_normalizado = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    versao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    aceito_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    declarou_maioridade = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_aceites_regras", x => x.id);
                    table.CheckConstraint("ck_aceites_regras_maioridade", "declarou_maioridade");
                });

            migrationBuilder.CreateIndex(
                name: "ix_aceites_regras_aceito_em",
                table: "aceites_regras",
                column: "aceito_em");

            migrationBuilder.CreateIndex(
                name: "ix_aceites_regras_nome_normalizado_aceito_em",
                table: "aceites_regras",
                columns: new[] { "nome_normalizado", "aceito_em" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "aceites_regras");
        }
    }
}
