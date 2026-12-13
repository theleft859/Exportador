using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Skaphe.Exporter.Api.Data;

#nullable disable

namespace Skaphe.Exporter.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261129180000_AddStorageSourceRoots")]
public partial class AddStorageSourceRoots : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("SourceWindowsRoot", "StorageProfiles", type: "text", nullable: false, defaultValue: "");
        migrationBuilder.AddColumn<string>("SourceLinuxRoot", "StorageProfiles", type: "text", nullable: false, defaultValue: "");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("SourceWindowsRoot", "StorageProfiles");
        migrationBuilder.DropColumn("SourceLinuxRoot", "StorageProfiles");
    }
}
