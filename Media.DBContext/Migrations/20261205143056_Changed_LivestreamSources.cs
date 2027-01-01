using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Media.DBContext.Migrations
{
    /// <inheritdoc />
    public partial class Changed_LivestreamSources : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "provider_type",
                schema: "public",
                table: "livestreams",
                newName: "source_type");

            migrationBuilder.AddColumn<bool>(
                name: "enabled",
                schema: "public",
                table: "livestreams",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "kind",
                schema: "public",
                table: "livestreams",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "migrated",
                schema: "public",
                table: "livestreams",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "protected_secret",
                schema: "public",
                table: "livestreams",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "push_secret_hash",
                schema: "public",
                table: "livestreams",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "source",
                schema: "public",
                table: "livestreams",
                type: "jsonb",
                nullable: false,
                defaultValue: "{}");

            // Existing urls become internet radio sources without user info, query and fragment, so no credential is kept.
            migrationBuilder.Sql("""
                UPDATE public.livestreams SET source_type = 0;
                UPDATE public.livestreams
                SET enabled = true,
                    migrated = true,
                    source = jsonb_build_object(
                        'url', regexp_replace(split_part(split_part(url, '#', 1), '?', 1), '^([A-Za-z][A-Za-z0-9+.-]*://)[^/@]*@', '\1'),
                        'onDemand', true)
                WHERE url IS NOT NULL AND url <> '';
                """);

            migrationBuilder.DropColumn(
                name: "url",
                schema: "public",
                table: "livestreams");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "url",
                schema: "public",
                table: "livestreams",
                type: "text",
                nullable: true);

            migrationBuilder.Sql("UPDATE public.livestreams SET url = source ->> 'url';");

            foreach (var column in new[] { "enabled", "kind", "migrated", "protected_secret", "push_secret_hash", "source" })
            {
                migrationBuilder.DropColumn(
                    name: column,
                    schema: "public",
                    table: "livestreams");
            }

            migrationBuilder.RenameColumn(
                name: "source_type",
                schema: "public",
                table: "livestreams",
                newName: "provider_type");
        }
    }
}
