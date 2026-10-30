using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Billable.Modules.Payments.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PaymentStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "status",
                schema: "payments",
                table: "payments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Recorded"); // payments recorded before this migration

            migrationBuilder.AddColumn<string>(
                name: "unapplied_reason",
                schema: "payments",
                table: "payments",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "status",
                schema: "payments",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "unapplied_reason",
                schema: "payments",
                table: "payments");
        }
    }
}
