using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Media.DBContext.Migrations
{
    /// <inheritdoc />
    public partial class Changed_StatisticsListeningHours : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "days",
                schema: "public",
                table: "stats_month_yearly");

            migrationBuilder.RenameColumn(
                name: "hours",
                schema: "public",
                table: "stats_heatmap_yearly",
                newName: "listening_hours");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "listening_hours",
                schema: "public",
                table: "stats_heatmap_yearly",
                newName: "hours");

            migrationBuilder.AddColumn<int>(
                name: "days",
                schema: "public",
                table: "stats_month_yearly",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }
    }
}
