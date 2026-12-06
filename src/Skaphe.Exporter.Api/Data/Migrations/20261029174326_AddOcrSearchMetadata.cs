using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Skaphe.Exporter.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOcrSearchMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The schema changes represented by the current model are already
            // present in the preceding migrations. This migration only aligns
            // the EF snapshot with the database used by the development setup.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Intentionally empty; preceding migrations own these schema changes.
        }
    }
}
