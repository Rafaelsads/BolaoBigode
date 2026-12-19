using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BolaoVille.Data.Migracoes
{
    /// <inheritdoc />
    public partial class RegistroAlteracoes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "alteracoes",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    registrado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    acao = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    concurso_slug = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    concurso_titulo = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    participante = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    valor = table.Column<decimal>(type: "numeric(16,2)", precision: 16, scale: 2, nullable: true),
                    detalhe = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_alteracoes", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_alteracoes_concurso_slug_registrado_em",
                table: "alteracoes",
                columns: new[] { "concurso_slug", "registrado_em" });

            migrationBuilder.CreateIndex(
                name: "ix_alteracoes_registrado_em",
                table: "alteracoes",
                column: "registrado_em");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "alteracoes");
        }
    }
}
