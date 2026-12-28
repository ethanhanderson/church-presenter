using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChurchPresenter.Storage.Migrations
{
    /// <inheritdoc />
    public partial class MediaSpeed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // An item from before plays as fast as its file.
            migrationBuilder.AddColumn<double>(
                name: "Speed",
                table: "Cues",
                type: "REAL",
                nullable: false,
                defaultValue: 1.0);

            migrationBuilder.AddColumn<int>(
                name: "Flip",
                table: "Cues",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Speed",
                table: "Cues");

            migrationBuilder.DropColumn(
                name: "Flip",
                table: "Cues");
        }
    }
}
