using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Skaphe.Exporter.Api.Data.Migrations;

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
