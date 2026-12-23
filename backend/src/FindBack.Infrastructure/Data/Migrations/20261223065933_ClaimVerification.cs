using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FindBack.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ClaimVerification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReportReason",
                table: "Claims",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Subject",
                table: "OneTimeCodes",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Questions",
                table: "FoundItems",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "Answers",
                table: "Claims",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ContactMethod",
                table: "Claims",
                type: "int",
                nullable: false,
                defaultValue: 2); // earlier claimants agreed to share email and phone

            migrationBuilder.AddColumn<DateTime>(
                name: "HandedOverAt",
                table: "Claims",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "IdentifierCheck",
                table: "Claims",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "IsFraudulent",
                table: "Claims",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "ModeratedAt",
                table: "Claims",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ModerationNote",
                table: "Claims",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReportedAt",
                table: "Claims",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReportedByUserId",
                table: "Claims",
                type: "uniqueidentifier",
                nullable: true);

            // Carry the single question and answer over into the new lists. EXEC, because one batch cannot use a column it adds.
            migrationBuilder.Sql("""
                EXEC(N'UPDATE FoundItems SET Questions = N''["'' + STRING_ESCAPE(VerificationQuestion, ''json'') + N''"]'' WHERE VerificationQuestion IS NOT NULL');
                EXEC(N'UPDATE c SET c.Answers = CASE WHEN c.VerificationAnswer IS NULL THEN N''[]'' ELSE
                    N''[{"Question":"'' + STRING_ESCAPE(ISNULL(f.VerificationQuestion, N''Something that is not in the listing''), ''json'') +
                    N''","Answer":"'' + STRING_ESCAPE(c.VerificationAnswer, ''json'') + N''","Matches":null}]'' END
                    FROM Claims c LEFT JOIN FoundItems f ON f.Id = c.FoundItemId');
                """);

            migrationBuilder.DropColumn(
                name: "VerificationQuestion",
                table: "FoundItems");

            migrationBuilder.DropColumn(
                name: "VerificationAnswer",
                table: "Claims");

            migrationBuilder.CreateTable(
                name: "ClaimMessages",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ClaimId = table.Column<int>(type: "int", nullable: false),
                    SenderUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Body = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClaimMessages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ClaimMessages_AspNetUsers_SenderUserId",
                        column: x => x.SenderUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClaimMessages_Claims_ClaimId",
                        column: x => x.ClaimId,
                        principalTable: "Claims",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ClaimMessages_ClaimId_CreatedAt",
                table: "ClaimMessages",
                columns: new[] { "ClaimId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ClaimMessages_SenderUserId",
                table: "ClaimMessages",
                column: "SenderUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ClaimMessages");

            migrationBuilder.DropColumn(
                name: "Subject",
                table: "OneTimeCodes");

            migrationBuilder.DropColumn(
                name: "Questions",
                table: "FoundItems");

            migrationBuilder.DropColumn(
                name: "Answers",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "ContactMethod",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "HandedOverAt",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "IdentifierCheck",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "IsFraudulent",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "ModeratedAt",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "ModerationNote",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "ReportedAt",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "ReportedByUserId",
                table: "Claims");

            migrationBuilder.DropColumn(
                name: "ReportReason",
                table: "Claims");

            migrationBuilder.AddColumn<string>(
                name: "VerificationAnswer",
                table: "Claims",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VerificationQuestion",
                table: "FoundItems",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);
        }
    }
}
