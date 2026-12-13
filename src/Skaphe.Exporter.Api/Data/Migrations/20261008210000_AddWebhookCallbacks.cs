using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Skaphe.Exporter.Api.Data;

namespace Skaphe.Exporter.Api.Data.Migrations;

[Migration("20261008210000_AddWebhookCallbacks")]
[DbContext(typeof(AppDbContext))]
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
