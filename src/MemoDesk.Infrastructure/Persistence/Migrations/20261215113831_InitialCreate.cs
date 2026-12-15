using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MemoDesk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Categories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    ColorHex = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Categories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MemoItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Type = table.Column<int>(type: "INTEGER", nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    PlainTextContent = table.Column<string>(type: "TEXT", nullable: false),
                    RichContent = table.Column<string>(type: "TEXT", nullable: false),
                    CategoryId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Tags = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    ColorPreset = table.Column<int>(type: "INTEGER", nullable: false),
                    BackgroundHex = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    HeaderHex = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    TextHex = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    FontFamily = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    FontSize = table.Column<double>(type: "REAL", nullable: false),
                    WidgetLeft = table.Column<double>(type: "REAL", nullable: true),
                    WidgetTop = table.Column<double>(type: "REAL", nullable: true),
                    WidgetWidth = table.Column<double>(type: "REAL", nullable: false),
                    WidgetHeight = table.Column<double>(type: "REAL", nullable: false),
                    WidgetOpacity = table.Column<double>(type: "REAL", nullable: false),
                    IsAlwaysOnTop = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsWidgetOpen = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsCollapsed = table.Column<bool>(type: "INTEGER", nullable: false),
                    CollapseOnFocusLoss = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsPinned = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsFavorite = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsArchived = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsDeleted = table.Column<bool>(type: "INTEGER", nullable: false),
                    DeletedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    DueDateUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ReminderAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Priority = table.Column<int>(type: "INTEGER", nullable: false),
                    TaskStatus = table.Column<int>(type: "INTEGER", nullable: false),
                    IsShared = table.Column<bool>(type: "INTEGER", nullable: false),
                    ShareMode = table.Column<int>(type: "INTEGER", nullable: false),
                    ShareToken = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                    Version = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MemoItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MemoItems_Categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "Categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ChecklistItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    MemoItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Text = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    IsCompleted = table.Column<bool>(type: "INTEGER", nullable: false),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChecklistItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChecklistItems_MemoItems_MemoItemId",
                        column: x => x.MemoItemId,
                        principalTable: "MemoItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MemoAttachments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    MemoItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                    FileName = table.Column<string>(type: "TEXT", maxLength: 260, nullable: false),
                    StoredRelativePath = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    ContentType = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    SizeBytes = table.Column<long>(type: "INTEGER", nullable: false),
                    IsInlineImage = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MemoAttachments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MemoAttachments_MemoItems_MemoItemId",
                        column: x => x.MemoItemId,
                        principalTable: "MemoItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Categories_Name",
                table: "Categories",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChecklistItems_MemoItemId",
                table: "ChecklistItems",
                column: "MemoItemId");

            migrationBuilder.CreateIndex(
                name: "IX_MemoAttachments_MemoItemId",
                table: "MemoAttachments",
                column: "MemoItemId");

            migrationBuilder.CreateIndex(
                name: "IX_MemoItems_CategoryId",
                table: "MemoItems",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_MemoItems_IsArchived",
                table: "MemoItems",
                column: "IsArchived");

            migrationBuilder.CreateIndex(
                name: "IX_MemoItems_IsDeleted",
                table: "MemoItems",
                column: "IsDeleted");

            migrationBuilder.CreateIndex(
                name: "IX_MemoItems_IsShared",
                table: "MemoItems",
                column: "IsShared");

            migrationBuilder.CreateIndex(
                name: "IX_MemoItems_IsWidgetOpen",
                table: "MemoItems",
                column: "IsWidgetOpen");

            migrationBuilder.CreateIndex(
                name: "IX_MemoItems_UpdatedAtUtc",
                table: "MemoItems",
                column: "UpdatedAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ChecklistItems");

            migrationBuilder.DropTable(
                name: "MemoAttachments");

            migrationBuilder.DropTable(
                name: "MemoItems");

            migrationBuilder.DropTable(
                name: "Categories");
        }
    }
}
