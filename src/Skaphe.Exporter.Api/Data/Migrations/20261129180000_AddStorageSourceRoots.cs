using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Skaphe.Exporter.Api.Data.Migrations;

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
