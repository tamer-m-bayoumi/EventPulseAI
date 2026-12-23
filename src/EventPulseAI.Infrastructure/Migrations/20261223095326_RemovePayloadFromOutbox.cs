using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EventPulseAI.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RemovePayloadFromOutbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Payload",
                table: "OutboxMessages");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Payload",
                table: "OutboxMessages",
                type: "text",
                nullable: false,
                defaultValue: "");
        }
    }
}
