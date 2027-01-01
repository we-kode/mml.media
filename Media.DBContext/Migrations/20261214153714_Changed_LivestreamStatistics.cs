using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Media.DBContext.Migrations
{
    /// <inheritdoc />
    public partial class Changed_LivestreamStatistics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "listened_seconds",
                schema: "public",
                table: "stats_livestream_yearly");

            migrationBuilder.DropColumn(
                name: "starts",
                schema: "public",
                table: "stats_livestream_yearly");

            migrationBuilder.DropColumn(
                name: "listened_seconds",
                schema: "public",
                table: "stats_livestream_daily");

            migrationBuilder.DropColumn(
                name: "starts",
                schema: "public",
                table: "stats_livestream_daily");

            migrationBuilder.AddColumn<int>(
                name: "livestream_days",
                schema: "public",
                table: "stats_month_yearly",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "sum_livestream_listeners",
                schema: "public",
                table: "stats_month_yearly",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "livestream_listeners",
                schema: "public",
                table: "stats_hourly",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "livestream_hours",
                schema: "public",
                table: "stats_heatmap_yearly",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "sum_livestream_listeners",
                schema: "public",
                table: "stats_heatmap_yearly",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "livestream_listeners",
                schema: "public",
                table: "stats_daily",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "livestream_days",
                schema: "public",
                table: "stats_month_yearly");

            migrationBuilder.DropColumn(
                name: "sum_livestream_listeners",
                schema: "public",
                table: "stats_month_yearly");

            migrationBuilder.DropColumn(
                name: "livestream_listeners",
                schema: "public",
                table: "stats_hourly");

            migrationBuilder.DropColumn(
                name: "livestream_hours",
                schema: "public",
                table: "stats_heatmap_yearly");

            migrationBuilder.DropColumn(
                name: "sum_livestream_listeners",
                schema: "public",
                table: "stats_heatmap_yearly");

            migrationBuilder.DropColumn(
                name: "livestream_listeners",
                schema: "public",
                table: "stats_daily");

            migrationBuilder.AddColumn<long>(
                name: "listened_seconds",
                schema: "public",
                table: "stats_livestream_yearly",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "starts",
                schema: "public",
                table: "stats_livestream_yearly",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "listened_seconds",
                schema: "public",
                table: "stats_livestream_daily",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "starts",
                schema: "public",
                table: "stats_livestream_daily",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }
    }
}
