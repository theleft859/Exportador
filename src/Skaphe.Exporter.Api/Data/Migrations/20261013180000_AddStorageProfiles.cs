using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Skaphe.Exporter.Api.Data;

#nullable disable

namespace Skaphe.Exporter.Api.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261013180000_AddStorageProfiles")]
public partial class AddStorageProfiles : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "StorageProfiles",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Code = table.Column<string>(type: "text", nullable: false),
                Name = table.Column<string>(type: "text", nullable: false),
                StorageType = table.Column<string>(type: "text", nullable: false),
                WindowsRoot = table.Column<string>(type: "text", nullable: false),
                LinuxRoot = table.Column<string>(type: "text", nullable: false),
                StagingRelativePath = table.Column<string>(type: "text", nullable: false),
                CredentialRef = table.Column<string>(type: "text", nullable: true),
                Enabled = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            }, constraints: table => table.PrimaryKey("PK_StorageProfiles", x => x.Id));
        migrationBuilder.CreateIndex(name: "IX_StorageProfiles_Code", table: "StorageProfiles", column: "Code", unique: true);
        migrationBuilder.AddColumn<Guid>(name: "StorageProfileId", table: "Projects", type: "uuid", nullable: true);
        migrationBuilder.AddColumn<string>(name: "OutputRelativePath", table: "Projects", type: "text", nullable: true);
        migrationBuilder.CreateIndex(name: "IX_Projects_StorageProfileId", table: "Projects", column: "StorageProfileId");
        migrationBuilder.AddForeignKey(name: "FK_Projects_StorageProfiles_StorageProfileId", table: "Projects", column: "StorageProfileId", principalTable: "StorageProfiles", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(name: "FK_Projects_StorageProfiles_StorageProfileId", table: "Projects");
        migrationBuilder.DropIndex(name: "IX_Projects_StorageProfileId", table: "Projects");
        migrationBuilder.DropColumn(name: "StorageProfileId", table: "Projects");
        migrationBuilder.DropColumn(name: "OutputRelativePath", table: "Projects");
        migrationBuilder.DropTable(name: "StorageProfiles");
    }
}
