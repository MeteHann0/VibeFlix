using Microsoft.EntityFrameworkCore.Migrations;
using Pgvector;

#nullable disable

namespace VibeFlix.Api.Migrations
{
    /// <inheritdoc />
    public partial class UpdateVectorDimension : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Vector>(
                name: "PlotEmbedding",
                table: "Movies",
                type: "vector(768)",
                nullable: true,
                oldClrType: typeof(Vector),
                oldType: "vector(384)",
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Vector>(
                name: "PlotEmbedding",
                table: "Movies",
                type: "vector(384)",
                nullable: true,
                oldClrType: typeof(Vector),
                oldType: "vector(768)",
                oldNullable: true);
        }
    }
}
