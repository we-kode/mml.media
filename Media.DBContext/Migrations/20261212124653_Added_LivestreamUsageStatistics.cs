using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Media.DBContext.Migrations
{
    /// <inheritdoc />
    public partial class Added_LivestreamUsageStatistics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "client_days",
                schema: "public",
                table: "stats_livestream_yearly",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "enabled_days",
                schema: "public",
                table: "stats_livestream_yearly",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "enabled_minutes",
                schema: "public",
                table: "stats_livestream_yearly",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "fallback_minutes",
                schema: "public",
                table: "stats_livestream_yearly",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "listener_minutes",
                schema: "public",
                table: "stats_livestream_yearly",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "online_minutes",
                schema: "public",
                table: "stats_livestream_yearly",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "peak_listeners",
                schema: "public",
                table: "stats_livestream_yearly",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "clients",
                schema: "public",
                table: "stats_livestream_daily",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "stats_livestream_hourly",
                schema: "public",
                columns: table => new
                {
                    hour_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    livestream_id = table.Column<Guid>(type: "uuid", nullable: false),
                    enabled_minutes = table.Column<int>(type: "integer", nullable: false),
                    online_minutes = table.Column<int>(type: "integer", nullable: false),
                    listener_minutes = table.Column<long>(type: "bigint", nullable: false),
                    fallback_minutes = table.Column<long>(type: "bigint", nullable: false),
                    peak_listeners = table.Column<int>(type: "integer", nullable: false),
                    clients = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stats_livestream_hourly", x => new { x.hour_utc, x.livestream_id });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "stats_livestream_hourly",
                schema: "public");

            migrationBuilder.DropColumn(
                name: "client_days",
                schema: "public",
                table: "stats_livestream_yearly");

            migrationBuilder.DropColumn(
                name: "enabled_days",
                schema: "public",
                table: "stats_livestream_yearly");

            migrationBuilder.DropColumn(
                name: "enabled_minutes",
                schema: "public",
                table: "stats_livestream_yearly");

            migrationBuilder.DropColumn(
                name: "fallback_minutes",
                schema: "public",
                table: "stats_livestream_yearly");

            migrationBuilder.DropColumn(
                name: "listener_minutes",
                schema: "public",
                table: "stats_livestream_yearly");

            migrationBuilder.DropColumn(
                name: "online_minutes",
                schema: "public",
                table: "stats_livestream_yearly");

            migrationBuilder.DropColumn(
                name: "peak_listeners",
                schema: "public",
                table: "stats_livestream_yearly");

            migrationBuilder.DropColumn(
                name: "clients",
                schema: "public",
                table: "stats_livestream_daily");
        }
    }
}
