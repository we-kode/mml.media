using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Media.DBContext.Migrations
{
    /// <inheritdoc />
    public partial class Added_CoverLibrary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "covers",
                schema: "public",
                columns: table => new
                {
                    cover_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_name = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_covers", x => x.cover_id);
                });

            migrationBuilder.CreateTable(
                name: "covers_albums",
                schema: "public",
                columns: table => new
                {
                    albums_album_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cover_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_covers_albums", x => new { x.albums_album_id, x.cover_id });
                    table.ForeignKey(
                        name: "fk_covers_albums_albums_albums_album_id",
                        column: x => x.albums_album_id,
                        principalSchema: "public",
                        principalTable: "albums",
                        principalColumn: "album_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_covers_albums_covers_cover_id",
                        column: x => x.cover_id,
                        principalSchema: "public",
                        principalTable: "covers",
                        principalColumn: "cover_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "covers_artists",
                schema: "public",
                columns: table => new
                {
                    artists_artist_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cover_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_covers_artists", x => new { x.artists_artist_id, x.cover_id });
                    table.ForeignKey(
                        name: "fk_covers_artists_artists_artists_artist_id",
                        column: x => x.artists_artist_id,
                        principalSchema: "public",
                        principalTable: "artists",
                        principalColumn: "artist_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_covers_artists_covers_cover_id",
                        column: x => x.cover_id,
                        principalSchema: "public",
                        principalTable: "covers",
                        principalColumn: "cover_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "covers_genres",
                schema: "public",
                columns: table => new
                {
                    cover_id = table.Column<Guid>(type: "uuid", nullable: false),
                    genres_genre_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_covers_genres", x => new { x.cover_id, x.genres_genre_id });
                    table.ForeignKey(
                        name: "fk_covers_genres_covers_cover_id",
                        column: x => x.cover_id,
                        principalSchema: "public",
                        principalTable: "covers",
                        principalColumn: "cover_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_covers_genres_genres_genres_genre_id",
                        column: x => x.genres_genre_id,
                        principalSchema: "public",
                        principalTable: "genres",
                        principalColumn: "genre_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_records_cover",
                schema: "public",
                table: "records",
                column: "cover")
                .Annotation("Npgsql:IndexMethod", "hash");

            migrationBuilder.CreateIndex(
                name: "ix_covers_file_name",
                schema: "public",
                table: "covers",
                column: "file_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_covers_albums_cover_id",
                schema: "public",
                table: "covers_albums",
                column: "cover_id");

            migrationBuilder.CreateIndex(
                name: "ix_covers_artists_cover_id",
                schema: "public",
                table: "covers_artists",
                column: "cover_id");

            migrationBuilder.CreateIndex(
                name: "ix_covers_genres_genres_genre_id",
                schema: "public",
                table: "covers_genres",
                column: "genres_genre_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "covers_albums",
                schema: "public");

            migrationBuilder.DropTable(
                name: "covers_artists",
                schema: "public");

            migrationBuilder.DropTable(
                name: "covers_genres",
                schema: "public");

            migrationBuilder.DropTable(
                name: "covers",
                schema: "public");

            migrationBuilder.DropIndex(
                name: "ix_records_cover",
                schema: "public",
                table: "records");
        }
    }
}
