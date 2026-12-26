using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChurchPresenter.Storage.Migrations
{
    /// <inheritdoc />
    public partial class LayerSetPlates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The words of a slide on one plate were a rule for the set with this name. Now each set says it.
            migrationBuilder.Sql("UPDATE Documents SET Json = json_set(Json, '$.Content.LowerThird', json('true')) WHERE Kind = 6 AND Name = 'Lower third'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
