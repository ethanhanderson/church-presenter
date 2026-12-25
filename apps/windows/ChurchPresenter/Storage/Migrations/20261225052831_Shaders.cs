using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChurchPresenter.Storage.Migrations
{
    /// <inheritdoc />
    public partial class Shaders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Transition",
                table: "Cues",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            // Shaders became content. The mark tells the app to put the ones that it always had into a library that it did not just create.
            migrationBuilder.Sql("INSERT OR REPLACE INTO Settings (Key, Json) SELECT 'shaders', '\"make\"' WHERE EXISTS (SELECT 1 FROM Settings WHERE Key = 'show')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Transition",
                table: "Cues");
        }
    }
}
