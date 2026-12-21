using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDemo.App.Planner.Storage.Migrations
{
    /// <inheritdoc />
    public partial class AdoV10 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ado_last_synced_at",
                table: "todo",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ado_next_retry_at",
                table: "todo",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ado_pending_status",
                table: "todo",
                type: "TEXT",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ado_sync_attempts",
                table: "todo",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ado_sync_error",
                table: "todo",
                type: "TEXT",
                maxLength: 1024,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ado_sync_state",
                table: "todo",
                type: "TEXT",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "external_assigned_to",
                table: "todo",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "external_changed_at",
                table: "todo",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "external_iteration_path",
                table: "todo",
                type: "TEXT",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "external_priority",
                table: "todo",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "external_snapshot",
                table: "todo",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "external_state",
                table: "todo",
                type: "TEXT",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ado_sync_log",
                columns: table => new
                {
                    id = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    todo_id = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    project_id = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    direction = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    ok = table.Column<bool>(type: "INTEGER", nullable: false),
                    message = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: false),
                    detail = table.Column<string>(type: "TEXT", nullable: true),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    notified = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ado_sync_log", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_todo_ado_sync_state_ado_next_retry_at",
                table: "todo",
                columns: new[] { "ado_sync_state", "ado_next_retry_at" });

            migrationBuilder.CreateIndex(
                name: "IX_ado_sync_log_created_at",
                table: "ado_sync_log",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "IX_ado_sync_log_notified",
                table: "ado_sync_log",
                column: "notified");

            migrationBuilder.CreateIndex(
                name: "IX_ado_sync_log_project_id",
                table: "ado_sync_log",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "IX_ado_sync_log_todo_id",
                table: "ado_sync_log",
                column: "todo_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ado_sync_log");

            migrationBuilder.DropIndex(
                name: "IX_todo_ado_sync_state_ado_next_retry_at",
                table: "todo");

            migrationBuilder.DropColumn(
                name: "ado_last_synced_at",
                table: "todo");

            migrationBuilder.DropColumn(
                name: "ado_next_retry_at",
                table: "todo");

            migrationBuilder.DropColumn(
                name: "ado_pending_status",
                table: "todo");

            migrationBuilder.DropColumn(
                name: "ado_sync_attempts",
                table: "todo");

            migrationBuilder.DropColumn(
                name: "ado_sync_error",
                table: "todo");

            migrationBuilder.DropColumn(
                name: "ado_sync_state",
                table: "todo");

            migrationBuilder.DropColumn(
                name: "external_assigned_to",
                table: "todo");

            migrationBuilder.DropColumn(
                name: "external_changed_at",
                table: "todo");

            migrationBuilder.DropColumn(
                name: "external_iteration_path",
                table: "todo");

            migrationBuilder.DropColumn(
                name: "external_priority",
                table: "todo");

            migrationBuilder.DropColumn(
                name: "external_snapshot",
                table: "todo");

            migrationBuilder.DropColumn(
                name: "external_state",
                table: "todo");
        }
    }
}
