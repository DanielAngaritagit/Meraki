using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ECommerce.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class Fase3c_IndiceFacturaConsecutivo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_FacturasDocumento_Prefijo_NumeroConsecutivo",
                table: "FacturasDocumento",
                columns: new[] { "Prefijo", "NumeroConsecutivo" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FacturasDocumento_Prefijo_NumeroConsecutivo",
                table: "FacturasDocumento");
        }
    }
}
