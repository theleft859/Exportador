using Microsoft.EntityFrameworkCore.Migrations;

namespace Skaphe.Exporter.Api.Data.Migrations;

[Migration("20261008210000_AddWebhookCallbacks")]
public partial class AddWebhookCallbacks : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("CallbackUrl", "Exports", nullable: true);
        migrationBuilder.AddColumn<string>("CallbackSecret", "Exports", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("CallbackUrl", "Exports");
        migrationBuilder.DropColumn("CallbackSecret", "Exports");
    }
}
