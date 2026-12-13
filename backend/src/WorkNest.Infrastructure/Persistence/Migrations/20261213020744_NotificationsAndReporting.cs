using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkNest.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NotificationsAndReporting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "completed_at",
                table: "work_items",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "notifications",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    work_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notifications", x => x.id);
                    table.ForeignKey(
                        name: "fk_notifications_memberships_workspace_id_user_id",
                        columns: x => new { x.workspace_id, x.user_id },
                        principalTable: "memberships",
                        principalColumns: new[] { "workspace_id", "user_id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_notifications_work_items_work_item_id_workspace_id",
                        columns: x => new { x.work_item_id, x.workspace_id },
                        principalTable: "work_items",
                        principalColumns: new[] { "id", "workspace_id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_notifications_work_item_id_workspace_id",
                table: "notifications",
                columns: new[] { "work_item_id", "workspace_id" });

            migrationBuilder.CreateIndex(
                name: "ix_notifications_workspace_id_user_id_read_at_created_at",
                table: "notifications",
                columns: new[] { "workspace_id", "user_id", "read_at", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "notifications");

            migrationBuilder.DropColumn(
                name: "completed_at",
                table: "work_items");
        }
    }
}
