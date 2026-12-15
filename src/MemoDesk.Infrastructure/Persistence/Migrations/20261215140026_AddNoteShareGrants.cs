using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MemoDesk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddNoteShareGrants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsShareRevoked",
                table: "ChatMessages",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "SharedNoteMode",
                table: "ChatMessages",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "NoteShareGrants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    NoteId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ConversationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RecipientPeerId = table.Column<Guid>(type: "TEXT", nullable: true),
                    AccessMode = table.Column<int>(type: "INTEGER", nullable: false),
                    IsRevoked = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    RevokedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NoteShareGrants", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_NoteShareGrants_NoteId_ConversationId",
                table: "NoteShareGrants",
                columns: new[] { "NoteId", "ConversationId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NoteShareGrants");

            migrationBuilder.DropColumn(
                name: "IsShareRevoked",
                table: "ChatMessages");

            migrationBuilder.DropColumn(
                name: "SharedNoteMode",
                table: "ChatMessages");
        }
    }
}
