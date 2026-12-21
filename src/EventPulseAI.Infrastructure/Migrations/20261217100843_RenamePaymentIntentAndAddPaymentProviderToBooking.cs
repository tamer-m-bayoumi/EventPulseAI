using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EventPulseAI.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RenamePaymentIntentAndAddPaymentProviderToBooking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "StripePaymentIntentId",
                table: "Bookings",
                newName: "PaymentIntentId");

            migrationBuilder.RenameIndex(
                name: "IX_Bookings_StripePaymentIntentId",
                table: "Bookings",
                newName: "IX_Bookings_PaymentIntentId");

            migrationBuilder.AddColumn<string>(
                name: "PaymentProvider",
                table: "Bookings",
                type: "text",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PaymentProvider",
                table: "Bookings");

            migrationBuilder.RenameColumn(
                name: "PaymentIntentId",
                table: "Bookings",
                newName: "StripePaymentIntentId");

            migrationBuilder.RenameIndex(
                name: "IX_Bookings_PaymentIntentId",
                table: "Bookings",
                newName: "IX_Bookings_StripePaymentIntentId");
        }
    }
}
