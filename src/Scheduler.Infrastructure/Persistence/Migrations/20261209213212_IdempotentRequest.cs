using Microsoft.EntityFrameworkCore.Migrations;
using NodaTime;

#nullable disable

namespace Scheduler.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// idempotency_record (booking only) becomes idempotent_request (Stripe style: operation, resource_id,
    /// expires_at). Renames instead of drop/create so keys already stored keep protecting their retries.
    /// </summary>
    public partial class IdempotentRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_idempotency_record_appointment_appointment_id",
                table: "idempotency_record");

            migrationBuilder.DropIndex(
                name: "ix_idempotency_record_appointment_id",
                table: "idempotency_record");

            migrationBuilder.RenameTable(
                name: "idempotency_record",
                newName: "idempotent_request");

            migrationBuilder.Sql("ALTER TABLE idempotent_request RENAME CONSTRAINT pk_idempotency_record TO pk_idempotent_request;");

            migrationBuilder.RenameColumn(
                name: "appointment_id",
                table: "idempotent_request",
                newName: "resource_id");

            migrationBuilder.AddColumn<string>(
                name: "operation",
                table: "idempotent_request",
                type: "text",
                nullable: false,
                defaultValue: "BookAppointment");

            migrationBuilder.AddColumn<Instant>(
                name: "expires_at",
                table: "idempotent_request",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql("UPDATE idempotent_request SET expires_at = created_at + interval '24 hours';");

            migrationBuilder.AlterColumn<Instant>(
                name: "expires_at",
                table: "idempotent_request",
                type: "timestamp with time zone",
                nullable: false,
                oldClrType: typeof(Instant),
                oldType: "timestamp with time zone",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "operation",
                table: "idempotent_request",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text",
                oldDefaultValue: "BookAppointment");

            migrationBuilder.CreateIndex(
                name: "ix_idempotent_request_expires_at",
                table: "idempotent_request",
                column: "expires_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_idempotent_request_expires_at",
                table: "idempotent_request");

            migrationBuilder.Sql("DELETE FROM idempotent_request WHERE operation <> 'BookAppointment';");

            migrationBuilder.DropColumn(
                name: "expires_at",
                table: "idempotent_request");

            migrationBuilder.DropColumn(
                name: "operation",
                table: "idempotent_request");

            migrationBuilder.RenameColumn(
                name: "resource_id",
                table: "idempotent_request",
                newName: "appointment_id");

            migrationBuilder.Sql("ALTER TABLE idempotent_request RENAME CONSTRAINT pk_idempotent_request TO pk_idempotency_record;");

            migrationBuilder.RenameTable(
                name: "idempotent_request",
                newName: "idempotency_record");

            migrationBuilder.CreateIndex(
                name: "ix_idempotency_record_appointment_id",
                table: "idempotency_record",
                column: "appointment_id");

            migrationBuilder.AddForeignKey(
                name: "fk_idempotency_record_appointment_appointment_id",
                table: "idempotency_record",
                column: "appointment_id",
                principalTable: "appointment",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
