using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BolaoBigode.Data.Migracoes
{
    /// <inheritdoc />
    public partial class JogosDosComprovantes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "comprovante_id",
                table: "jogos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "numero_compra",
                table: "comprovantes",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_jogos_comprovante_id",
                table: "jogos",
                column: "comprovante_id");

            migrationBuilder.AddForeignKey(
                name: "fk_jogos_comprovantes_comprovante_id",
                table: "jogos",
                column: "comprovante_id",
                principalTable: "comprovantes",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_jogos_comprovantes_comprovante_id",
                table: "jogos");

            migrationBuilder.DropIndex(
                name: "ix_jogos_comprovante_id",
                table: "jogos");

            migrationBuilder.DropColumn(
                name: "comprovante_id",
                table: "jogos");

            migrationBuilder.DropColumn(
                name: "numero_compra",
                table: "comprovantes");
        }
    }
}
