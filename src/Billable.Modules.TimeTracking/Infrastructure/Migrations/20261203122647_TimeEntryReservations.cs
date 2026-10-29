using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Billable.Modules.TimeTracking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TimeEntryReservations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "reserved_until",
                schema: "time_tracking",
                table: "time_entries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "time_tracking",
                table: "time_entries",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateIndex(
                name: "ix_time_entries_reserved_until",
                schema: "time_tracking",
                table: "time_entries",
                column: "reserved_until",
                filter: "reserved_until IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_time_entries_reserved_until",
                schema: "time_tracking",
                table: "time_entries");

            migrationBuilder.DropColumn(
                name: "reserved_until",
                schema: "time_tracking",
                table: "time_entries");

            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "time_tracking",
                table: "time_entries");
        }
    }
}
