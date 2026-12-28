using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChurchPresenter.Storage.Migrations
{
    /// <inheritdoc />
    public partial class CanvasProps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A prop was one box with words. Now it has objects as a slide has. PropUpgrade puts the box in as its first object.
            migrationBuilder.Sql($"UPDATE Documents SET Json = {PropUpgrade.Function}(Json) WHERE Kind = 4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
