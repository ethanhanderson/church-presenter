using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChurchPresenter.Storage.Migrations
{
    /// <inheritdoc />
    public partial class EndActions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Loop was 0 or 1, and Hold and Loop have the same numbers, so each item keeps what it did. The tool wrote this as
            // a rename of Loop to Foreground, which loses every loop.
            migrationBuilder.RenameColumn(
                name: "Loop",
                table: "Cues",
                newName: "AtEnd");

            migrationBuilder.AddColumn<bool>(
                name: "Foreground",
                table: "Cues",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Foreground",
                table: "Cues");

            migrationBuilder.RenameColumn(
                name: "AtEnd",
                table: "Cues",
                newName: "Loop");
        }
    }
}
