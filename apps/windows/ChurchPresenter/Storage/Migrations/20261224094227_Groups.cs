using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChurchPresenter.Storage.Migrations
{
    /// <inheritdoc />
    public partial class Groups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Groups and labels became content. The mark tells the app to make them from the presentations of a library that it did
            // not just create. An app from before this change must not open the library, because it would delete the new content.
            migrationBuilder.Sql("INSERT OR REPLACE INTO Settings (Key, Json) SELECT 'groups', '\"make\"' WHERE EXISTS (SELECT 1 FROM Settings WHERE Key = 'show')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
