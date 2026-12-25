using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FindBack.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReviewFixes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Locations_NormalizedName_NormalizedArea",
                table: "Locations");

            migrationBuilder.AddColumn<bool>(
                name: "HiddenPendingReview",
                table: "LostItems",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "HiddenPendingReview",
                table: "FoundItems",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "SharedClaimantEmail",
                table: "Claims",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SharedClaimantName",
                table: "Claims",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SharedClaimantPhone",
                table: "Claims",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SharedOwnerEmail",
                table: "Claims",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SharedOwnerName",
                table: "Claims",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SharedOwnerPhone",
                table: "Claims",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Locations_NormalizedName_NormalizedArea",
                table: "Locations",
                columns: new[] { "NormalizedName", "NormalizedArea" },
                unique: true,
                filter: "[IsCurated] = 1");

            // Claims that stayed accepted after their report was deleted (4 = Cancelled, 1 = Accepted).
            migrationBuilder.Sql(
                "UPDATE c SET c.Status = 4 FROM Claims c " +
                "LEFT JOIN LostItems l ON l.Id = c.LostItemId LEFT JOIN FoundItems f ON f.Id = c.FoundItemId " +
                "WHERE c.Status = 1 AND (l.IsDeleted = 1 OR f.IsDeleted = 1);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Locations_NormalizedName_NormalizedArea",
                table: "Locations");

            migrationBuilder.DropColumn(
                name: "HiddenPendingReview",
                table: "LostItems");

            migrationBuilder.DropColumn(
                name: "HiddenPendingReview",
                table: "FoundItems");

            migrationBuilder.DropColumn(
                name: "SharedClaimantEmail",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "SharedClaimantName",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "SharedClaimantPhone",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "SharedOwnerEmail",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "SharedOwnerName",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "SharedOwnerPhone",
                table: "Claims");

            migrationBuilder.CreateIndex(
                name: "IX_Locations_NormalizedName_NormalizedArea",
                table: "Locations",
                columns: new[] { "NormalizedName", "NormalizedArea" },
                unique: true);
        }
    }
}
