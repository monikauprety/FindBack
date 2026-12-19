using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FindBack.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class OneAcceptedClaimAndDurableEmail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Payload",
                table: "BackgroundJobs",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(200)",
                oldMaxLength: 200);

            migrationBuilder.CreateIndex(
                name: "UX_Claims_OneAcceptedPerFoundItem",
                table: "Claims",
                column: "FoundItemId",
                unique: true,
                filter: "[Status] = 1 AND [FoundItemId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_Claims_OneAcceptedPerLostItem",
                table: "Claims",
                column: "LostItemId",
                unique: true,
                filter: "[Status] = 1 AND [LostItemId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Claims_OneAcceptedPerFoundItem",
                table: "Claims");

            migrationBuilder.DropIndex(
                name: "UX_Claims_OneAcceptedPerLostItem",
                table: "Claims");

            migrationBuilder.AlterColumn<string>(
                name: "Payload",
                table: "BackgroundJobs",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(1000)",
                oldMaxLength: 1000);
        }
    }
}
