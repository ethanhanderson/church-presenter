using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChurchPresenter.Storage.Migrations
{
    /// <inheritdoc />
    public partial class CanvasStage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A stage layout had places for fixed elements. Now it has objects as a slide has, with live words. StageUpgrade makes them.
            migrationBuilder.Sql($"UPDATE Documents SET Json = {StageUpgrade.Function}(Json) WHERE Kind = 5");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
