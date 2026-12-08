using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NodaTime;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Scheduler.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // btree_gist lets uuid equality and tstzrange overlap share one GiST EXCLUDE constraint.
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS btree_gist;");

            migrationBuilder.CreateTable(
                name: "dealership",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    timezone = table.Column<string>(type: "text", nullable: false),
                    opening_hours = table.Column<string>(type: "jsonb", nullable: false),
                    allocation_policy = table.Column<string>(type: "text", nullable: false, defaultValue: "BestFit")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dealership", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "outbox_message",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "text", nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<Instant>(type: "timestamp with time zone", nullable: false),
                    published_at = table.Column<Instant>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_message", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "service_type",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    standard_duration = table.Column<Duration>(type: "interval", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_type", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "skill",
                columns: table => new
                {
                    code = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_skill", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "customer",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    dealership_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer", x => x.id);
                    table.ForeignKey(
                        name: "fk_customer_dealerships_dealership_id",
                        column: x => x.dealership_id,
                        principalTable: "dealership",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "service_bay",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    dealership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_bay", x => x.id);
                    table.ForeignKey(
                        name: "fk_service_bay_dealership_dealership_id",
                        column: x => x.dealership_id,
                        principalTable: "dealership",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "technician",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    dealership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_technician", x => x.id);
                    table.ForeignKey(
                        name: "fk_technician_dealership_dealership_id",
                        column: x => x.dealership_id,
                        principalTable: "dealership",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "service_type_required_skill",
                columns: table => new
                {
                    service_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    skill_code = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_type_required_skill", x => new { x.service_type_id, x.skill_code });
                    table.ForeignKey(
                        name: "fk_service_type_required_skill_service_type_service_type_id",
                        column: x => x.service_type_id,
                        principalTable: "service_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_service_type_required_skill_skill_skill_code",
                        column: x => x.skill_code,
                        principalTable: "skill",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "vehicle",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    dealership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vin = table.Column<string>(type: "character varying(17)", maxLength: 17, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vehicle", x => x.id);
                    table.ForeignKey(
                        name: "fk_vehicle_customer_customer_id",
                        column: x => x.customer_id,
                        principalTable: "customer",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_vehicle_dealership_dealership_id",
                        column: x => x.dealership_id,
                        principalTable: "dealership",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "service_bay_supported_type",
                columns: table => new
                {
                    service_bay_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_type_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_bay_supported_type", x => new { x.service_bay_id, x.service_type_id });
                    table.ForeignKey(
                        name: "fk_service_bay_supported_type_service_bay_service_bay_id",
                        column: x => x.service_bay_id,
                        principalTable: "service_bay",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_service_bay_supported_type_service_types_service_type_id",
                        column: x => x.service_type_id,
                        principalTable: "service_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "shift",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    technician_id = table.Column<Guid>(type: "uuid", nullable: false),
                    starts_at = table.Column<Instant>(type: "timestamp with time zone", nullable: false),
                    ends_at = table.Column<Instant>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_shift", x => x.id);
                    table.CheckConstraint("ck_shift_ends_after_start", "ends_at > starts_at");
                    table.ForeignKey(
                        name: "fk_shift_technicians_technician_id",
                        column: x => x.technician_id,
                        principalTable: "technician",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "technician_skill",
                columns: table => new
                {
                    technician_id = table.Column<Guid>(type: "uuid", nullable: false),
                    skill_code = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_technician_skill", x => new { x.technician_id, x.skill_code });
                    table.ForeignKey(
                        name: "fk_technician_skill_skill_skill_code",
                        column: x => x.skill_code,
                        principalTable: "skill",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_technician_skill_technician_technician_id",
                        column: x => x.technician_id,
                        principalTable: "technician",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "appointment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    dealership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_bay_id = table.Column<Guid>(type: "uuid", nullable: false),
                    technician_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_start = table.Column<Instant>(type: "timestamp with time zone", nullable: false),
                    service_end = table.Column<Instant>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<Instant>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_appointment", x => x.id);
                    table.CheckConstraint("ck_appointment_end_after_start", "service_end > service_start");
                    table.ForeignKey(
                        name: "fk_appointment_customers_customer_id",
                        column: x => x.customer_id,
                        principalTable: "customer",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_appointment_dealerships_dealership_id",
                        column: x => x.dealership_id,
                        principalTable: "dealership",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_appointment_service_bays_service_bay_id",
                        column: x => x.service_bay_id,
                        principalTable: "service_bay",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_appointment_service_types_service_type_id",
                        column: x => x.service_type_id,
                        principalTable: "service_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_appointment_technicians_technician_id",
                        column: x => x.technician_id,
                        principalTable: "technician",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_appointment_vehicles_vehicle_id",
                        column: x => x.vehicle_id,
                        principalTable: "vehicle",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "idempotency_record",
                columns: table => new
                {
                    dealership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    request_hash = table.Column<string>(type: "text", nullable: false),
                    appointment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<Instant>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_idempotency_record", x => new { x.dealership_id, x.idempotency_key });
                    table.ForeignKey(
                        name: "fk_idempotency_record_appointment_appointment_id",
                        column: x => x.appointment_id,
                        principalTable: "appointment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_appointment_customer_id",
                table: "appointment",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "ix_appointment_dealership_id_service_start",
                table: "appointment",
                columns: new[] { "dealership_id", "service_start" });

            migrationBuilder.CreateIndex(
                name: "ix_appointment_service_bay_id_service_start",
                table: "appointment",
                columns: new[] { "service_bay_id", "service_start" });

            migrationBuilder.CreateIndex(
                name: "ix_appointment_service_type_id",
                table: "appointment",
                column: "service_type_id");

            migrationBuilder.CreateIndex(
                name: "ix_appointment_technician_id_service_start",
                table: "appointment",
                columns: new[] { "technician_id", "service_start" });

            migrationBuilder.CreateIndex(
                name: "ix_appointment_vehicle_id_service_start",
                table: "appointment",
                columns: new[] { "vehicle_id", "service_start" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_dealership_id",
                table: "customer",
                column: "dealership_id");

            migrationBuilder.CreateIndex(
                name: "ix_idempotency_record_appointment_id",
                table: "idempotency_record",
                column: "appointment_id");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_message_occurred_at",
                table: "outbox_message",
                column: "occurred_at",
                filter: "published_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_service_bay_dealership_id",
                table: "service_bay",
                column: "dealership_id");

            migrationBuilder.CreateIndex(
                name: "ix_service_bay_supported_type_service_type_id",
                table: "service_bay_supported_type",
                column: "service_type_id");

            migrationBuilder.CreateIndex(
                name: "ix_service_type_code",
                table: "service_type",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_service_type_required_skill_skill_code",
                table: "service_type_required_skill",
                column: "skill_code");

            migrationBuilder.CreateIndex(
                name: "ix_shift_technician_id_starts_at",
                table: "shift",
                columns: new[] { "technician_id", "starts_at" });

            migrationBuilder.CreateIndex(
                name: "ix_technician_dealership_id",
                table: "technician",
                column: "dealership_id");

            migrationBuilder.CreateIndex(
                name: "ix_technician_skill_skill_code",
                table: "technician_skill",
                column: "skill_code");

            migrationBuilder.CreateIndex(
                name: "ix_vehicle_customer_id",
                table: "vehicle",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "ix_vehicle_dealership_id",
                table: "vehicle",
                column: "dealership_id");

            // DB safety net behind the dealership lock (design 03): no two appointments may
            // overlap on the same bay, technician or vehicle. Half-open windows: [start, end).
            migrationBuilder.Sql("""
                ALTER TABLE appointment
                    ADD CONSTRAINT ex_appointment_service_bay_no_overlap
                        EXCLUDE USING gist (service_bay_id WITH =, tstzrange(service_start, service_end, '[)') WITH &&),
                    ADD CONSTRAINT ex_appointment_technician_no_overlap
                        EXCLUDE USING gist (technician_id WITH =, tstzrange(service_start, service_end, '[)') WITH &&),
                    ADD CONSTRAINT ex_appointment_vehicle_no_overlap
                        EXCLUDE USING gist (vehicle_id WITH =, tstzrange(service_start, service_end, '[)') WITH &&);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "idempotency_record");

            migrationBuilder.DropTable(
                name: "outbox_message");

            migrationBuilder.DropTable(
                name: "service_bay_supported_type");

            migrationBuilder.DropTable(
                name: "service_type_required_skill");

            migrationBuilder.DropTable(
                name: "shift");

            migrationBuilder.DropTable(
                name: "technician_skill");

            migrationBuilder.DropTable(
                name: "appointment");

            migrationBuilder.DropTable(
                name: "skill");

            migrationBuilder.DropTable(
                name: "service_bay");

            migrationBuilder.DropTable(
                name: "service_type");

            migrationBuilder.DropTable(
                name: "technician");

            migrationBuilder.DropTable(
                name: "vehicle");

            migrationBuilder.DropTable(
                name: "customer");

            migrationBuilder.DropTable(
                name: "dealership");
        }
    }
}
