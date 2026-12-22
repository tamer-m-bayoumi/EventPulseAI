using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EventPulseAI.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ReliabilityAndPerformanceEnhancements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OutboxMessages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BookingId = table.Column<Guid>(type: "uuid", nullable: true),
                    TicketId = table.Column<Guid>(type: "uuid", nullable: true),
                    MessageType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Payload = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    AttemptCount = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ProcessedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Error = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutboxMessages", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Seats_EventId_Status",
                table: "Seats",
                columns: new[] { "EventId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Events_Status_Category_StartTimeUtc",
                table: "Events",
                columns: new[] { "Status", "Category", "StartTimeUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Events_Status_StartTimeUtc",
                table: "Events",
                columns: new[] { "Status", "StartTimeUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_AttendeeAuth0Id_Status_CreatedAtUtc",
                table: "Bookings",
                columns: new[] { "AttendeeAuth0Id", "Status", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_Status_NextAttemptUtc",
                table: "OutboxMessages",
                columns: new[] { "Status", "NextAttemptUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OutboxMessages");

            migrationBuilder.DropIndex(
                name: "IX_Seats_EventId_Status",
                table: "Seats");

            migrationBuilder.DropIndex(
                name: "IX_Events_Status_Category_StartTimeUtc",
                table: "Events");

            migrationBuilder.DropIndex(
                name: "IX_Events_Status_StartTimeUtc",
                table: "Events");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_AttendeeAuth0Id_Status_CreatedAtUtc",
                table: "Bookings");
        }
    }
}
