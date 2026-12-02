using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Media.DBContext.Migrations
{
    /// <inheritdoc />
    public partial class Added_Favorites : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "favorite_lists",
                schema: "public",
                columns: table => new
                {
                    client_id = table.Column<string>(type: "text", nullable: false),
                    list_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_favorite_lists", x => new { x.client_id, x.list_id });
                });

            migrationBuilder.CreateTable(
                name: "favorite_states",
                schema: "public",
                columns: table => new
                {
                    client_id = table.Column<string>(type: "text", nullable: false),
                    transfer_revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_favorite_states", x => x.client_id);
                });

            migrationBuilder.CreateTable(
                name: "favorite_entries",
                schema: "public",
                columns: table => new
                {
                    client_id = table.Column<string>(type: "text", nullable: false),
                    list_id = table.Column<Guid>(type: "uuid", nullable: false),
                    record_id = table.Column<Guid>(type: "uuid", nullable: false),
                    checksum = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_favorite_entries", x => new { x.client_id, x.list_id, x.record_id });
                    table.ForeignKey(
                        name: "fk_favorite_entries_favorite_lists_client_id_list_id",
                        columns: x => new { x.client_id, x.list_id },
                        principalSchema: "public",
                        principalTable: "favorite_lists",
                        principalColumns: ["client_id", "list_id"],
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "favorite_entries",
                schema: "public");

            migrationBuilder.DropTable(
                name: "favorite_states",
                schema: "public");

            migrationBuilder.DropTable(
                name: "favorite_lists",
                schema: "public");
        }
    }
}
