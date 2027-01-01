using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Media.DBContext.Migrations
{
    /// <inheritdoc />
    public partial class Added_Statistics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "stats_daily",
                schema: "public",
                columns: table => new
                {
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    active_listeners = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stats_daily", x => x.day);
                });

            migrationBuilder.CreateTable(
                name: "stats_heatmap_yearly",
                schema: "public",
                columns: table => new
                {
                    year = table.Column<int>(type: "integer", nullable: false),
                    weekday = table.Column<int>(type: "integer", nullable: false),
                    hour = table.Column<int>(type: "integer", nullable: false),
                    plays = table.Column<int>(type: "integer", nullable: false),
                    listened_seconds = table.Column<long>(type: "bigint", nullable: false),
                    sum_listeners = table.Column<long>(type: "bigint", nullable: false),
                    hours = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stats_heatmap_yearly", x => new { x.year, x.weekday, x.hour });
                });

            migrationBuilder.CreateTable(
                name: "stats_hourly",
                schema: "public",
                columns: table => new
                {
                    hour_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    plays = table.Column<int>(type: "integer", nullable: false),
                    listened_seconds = table.Column<long>(type: "bigint", nullable: false),
                    listeners = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stats_hourly", x => x.hour_utc);
                });

            migrationBuilder.CreateTable(
                name: "stats_livestream_daily",
                schema: "public",
                columns: table => new
                {
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    livestream_id = table.Column<Guid>(type: "uuid", nullable: false),
                    starts = table.Column<int>(type: "integer", nullable: false),
                    listened_seconds = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stats_livestream_daily", x => new { x.day, x.livestream_id });
                });

            migrationBuilder.CreateTable(
                name: "stats_livestream_yearly",
                schema: "public",
                columns: table => new
                {
                    year = table.Column<int>(type: "integer", nullable: false),
                    livestream_id = table.Column<Guid>(type: "uuid", nullable: false),
                    starts = table.Column<int>(type: "integer", nullable: false),
                    listened_seconds = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stats_livestream_yearly", x => new { x.year, x.livestream_id });
                });

            migrationBuilder.CreateTable(
                name: "stats_month_yearly",
                schema: "public",
                columns: table => new
                {
                    year = table.Column<int>(type: "integer", nullable: false),
                    month = table.Column<int>(type: "integer", nullable: false),
                    weekday = table.Column<int>(type: "integer", nullable: false),
                    plays = table.Column<int>(type: "integer", nullable: false),
                    listened_seconds = table.Column<long>(type: "bigint", nullable: false),
                    sum_active_listeners = table.Column<long>(type: "bigint", nullable: false),
                    listening_days = table.Column<int>(type: "integer", nullable: false),
                    days = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stats_month_yearly", x => new { x.year, x.month, x.weekday });
                });

            migrationBuilder.CreateTable(
                name: "stats_record_daily",
                schema: "public",
                columns: table => new
                {
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    record_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plays = table.Column<int>(type: "integer", nullable: false),
                    completed_plays = table.Column<int>(type: "integer", nullable: false),
                    skips = table.Column<int>(type: "integer", nullable: false),
                    listened_seconds = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stats_record_daily", x => new { x.day, x.record_id });
                });

            migrationBuilder.CreateTable(
                name: "stats_record_yearly",
                schema: "public",
                columns: table => new
                {
                    year = table.Column<int>(type: "integer", nullable: false),
                    record_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plays = table.Column<int>(type: "integer", nullable: false),
                    completed_plays = table.Column<int>(type: "integer", nullable: false),
                    skips = table.Column<int>(type: "integer", nullable: false),
                    listened_seconds = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stats_record_yearly", x => new { x.year, x.record_id });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "stats_daily",
                schema: "public");

            migrationBuilder.DropTable(
                name: "stats_heatmap_yearly",
                schema: "public");

            migrationBuilder.DropTable(
                name: "stats_hourly",
                schema: "public");

            migrationBuilder.DropTable(
                name: "stats_livestream_daily",
                schema: "public");

            migrationBuilder.DropTable(
                name: "stats_livestream_yearly",
                schema: "public");

            migrationBuilder.DropTable(
                name: "stats_month_yearly",
                schema: "public");

            migrationBuilder.DropTable(
                name: "stats_record_daily",
                schema: "public");

            migrationBuilder.DropTable(
                name: "stats_record_yearly",
                schema: "public");
        }
    }
}
