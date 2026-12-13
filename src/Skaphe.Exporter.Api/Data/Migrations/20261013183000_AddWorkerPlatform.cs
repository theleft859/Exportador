using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Skaphe.Exporter.Api.Data;

#nullable disable

namespace Skaphe.Exporter.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261013183000_AddWorkerPlatform")]
public partial class AddWorkerPlatform : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "Platform", table: "Workers", type: "text", nullable: false, defaultValue: "Linux");
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropColumn(name: "Platform", table: "Workers");
}
