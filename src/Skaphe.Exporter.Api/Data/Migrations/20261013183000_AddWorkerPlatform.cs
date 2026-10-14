using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Skaphe.Exporter.Api.Data.Migrations;

public partial class AddWorkerPlatform : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "Platform", table: "Workers", type: "text", nullable: false, defaultValue: "Linux");
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropColumn(name: "Platform", table: "Workers");
}
