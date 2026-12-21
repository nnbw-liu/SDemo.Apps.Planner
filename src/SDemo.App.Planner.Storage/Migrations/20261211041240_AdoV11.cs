using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDemo.App.Planner.Storage.Migrations
{
    /// <inheritdoc />
    public partial class AdoV11 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ado_project",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    ado_project = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    display_name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    assigned_to = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    iteration_paths_json = table.Column<string>(type: "TEXT", nullable: true),
                    skip_closed = table.Column<bool>(type: "INTEGER", nullable: false),
                    auto_fetch = table.Column<bool>(type: "INTEGER", nullable: false),
                    last_sync_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    last_sync_ok = table.Column<bool>(type: "INTEGER", nullable: false),
                    last_sync_message = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    deleted_at = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ado_project", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ado_state",
                columns: table => new
                {
                    ado_project_id = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    work_item_type = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    category = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    color = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    sort = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ado_state", x => new { x.ado_project_id, x.work_item_type, x.name });
                });

            migrationBuilder.CreateTable(
                name: "ado_sync_event",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    ado_project_id = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    ado_work_item_id = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    direction = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    ok = table.Column<bool>(type: "INTEGER", nullable: false),
                    message = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: false),
                    notified = table.Column<bool>(type: "INTEGER", nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ado_sync_event", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ado_work_item",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    ado_project_id = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    external_id = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    rev = table.Column<int>(type: "INTEGER", nullable: false),
                    type = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    title = table.Column<string>(type: "TEXT", maxLength: 400, nullable: false),
                    notes = table.Column<string>(type: "TEXT", nullable: true),
                    state = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    reason = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                    assigned_to = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    iteration_path = table.Column<string>(type: "TEXT", maxLength: 512, nullable: true),
                    priority = table.Column<int>(type: "INTEGER", nullable: true),
                    tags = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: true),
                    parent_external_id = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    changed_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    url = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: true),
                    sync_state = table.Column<string>(type: "TEXT", maxLength: 16, nullable: true),
                    pending_state = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    sync_attempts = table.Column<int>(type: "INTEGER", nullable: false),
                    next_retry_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    sync_error = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: true),
                    last_fetched_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    deleted_at = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ado_work_item", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ado_project_ado_project",
                table: "ado_project",
                column: "ado_project",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ado_project_deleted_at",
                table: "ado_project",
                column: "deleted_at");

            migrationBuilder.CreateIndex(
                name: "IX_ado_sync_event_ado_work_item_id",
                table: "ado_sync_event",
                column: "ado_work_item_id");

            migrationBuilder.CreateIndex(
                name: "IX_ado_sync_event_created_at",
                table: "ado_sync_event",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "IX_ado_sync_event_ok_notified",
                table: "ado_sync_event",
                columns: new[] { "ok", "notified" });

            migrationBuilder.CreateIndex(
                name: "IX_ado_work_item_ado_project_id_external_id",
                table: "ado_work_item",
                columns: new[] { "ado_project_id", "external_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ado_work_item_deleted_at",
                table: "ado_work_item",
                column: "deleted_at");

            migrationBuilder.CreateIndex(
                name: "IX_ado_work_item_state",
                table: "ado_work_item",
                column: "state");

            migrationBuilder.CreateIndex(
                name: "IX_ado_work_item_sync_state_next_retry_at",
                table: "ado_work_item",
                columns: new[] { "sync_state", "next_retry_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ado_project");

            migrationBuilder.DropTable(
                name: "ado_state");

            migrationBuilder.DropTable(
                name: "ado_sync_event");

            migrationBuilder.DropTable(
                name: "ado_work_item");
        }
    }
}
