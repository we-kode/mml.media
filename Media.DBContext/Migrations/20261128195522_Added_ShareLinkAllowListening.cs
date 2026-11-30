using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Media.DBContext.Migrations
{
    /// <inheritdoc />
    public partial class Added_ShareLinkAllowListening : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "allow_listening",
                schema: "public",
                table: "share_links",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "listen_grant_hash",
                schema: "public",
                table: "share_links",
                type: "text",
                nullable: true);

            migrationBuilder.Sql(
                "INSERT INTO public.settings (setting_id, key, value) SELECT gen_random_uuid(), 'Share.UserAllowListening', 'False' " +
                "WHERE EXISTS (SELECT 1 FROM public.records) OR EXISTS (SELECT 1 FROM public.share_links) ON CONFLICT (key) DO NOTHING;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM public.settings WHERE key = 'Share.UserAllowListening';");

            migrationBuilder.DropColumn(
                name: "allow_listening",
                schema: "public",
                table: "share_links");

            migrationBuilder.DropColumn(
                name: "listen_grant_hash",
                schema: "public",
                table: "share_links");
        }
    }
}
