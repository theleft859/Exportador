using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Skaphe.Exporter.Api.Data;

#nullable disable

namespace Skaphe.Exporter.Api.Data.Migrations;

[Migration("20261205200000_AddDeliveryProfile")]
[DbContext(typeof(AppDbContext))]
public partial class AddDeliveryProfile : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>(
            name: "DeliveryProfileJson",
            table: "Projects",
            type: "text",
            nullable: false,
            defaultValue: "{}");

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "DeliveryProfileJson", table: "Projects");
}
