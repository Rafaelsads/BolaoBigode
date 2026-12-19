using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BolaoVille.Data.Migracoes
{
    /// <inheritdoc />
    public partial class AdministradorIsentoDoLimite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "administrador",
                table: "participantes",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "administrador",
                table: "participantes");
        }
    }
}
