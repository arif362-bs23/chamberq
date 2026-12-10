using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChamberQ.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WeeklySchedules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_consultation_sessions_doctor_id",
                table: "consultation_sessions");

            migrationBuilder.CreateTable(
                name: "chamber_schedules",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    doctor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    chamber_id = table.Column<Guid>(type: "uuid", nullable: false),
                    day = table.Column<int>(type: "integer", nullable: false),
                    start_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    duration_minutes = table.Column<int>(type: "integer", nullable: false),
                    max_patients = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chamber_schedules", x => x.id);
                    table.ForeignKey(
                        name: "fk_chamber_schedules_chambers_chamber_id",
                        column: x => x.chamber_id,
                        principalTable: "chambers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_chamber_schedules_doctors_doctor_id",
                        column: x => x.doctor_id,
                        principalTable: "doctors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_consultation_sessions_doctor_id_chamber_id_scheduled_start",
                table: "consultation_sessions",
                columns: new[] { "doctor_id", "chamber_id", "scheduled_start" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_consultation_sessions_schedule_id",
                table: "consultation_sessions",
                column: "schedule_id");

            migrationBuilder.CreateIndex(
                name: "ix_chamber_schedules_chamber_id",
                table: "chamber_schedules",
                column: "chamber_id");

            migrationBuilder.CreateIndex(
                name: "ix_chamber_schedules_doctor_id",
                table: "chamber_schedules",
                column: "doctor_id");

            migrationBuilder.CreateIndex(
                name: "ix_chamber_schedules_tenant_id_is_active",
                table: "chamber_schedules",
                columns: new[] { "tenant_id", "is_active" });

            migrationBuilder.AddForeignKey(
                name: "fk_consultation_sessions_chamber_schedules_schedule_id",
                table: "consultation_sessions",
                column: "schedule_id",
                principalTable: "chamber_schedules",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_consultation_sessions_chamber_schedules_schedule_id",
                table: "consultation_sessions");

            migrationBuilder.DropTable(
                name: "chamber_schedules");

            migrationBuilder.DropIndex(
                name: "ix_consultation_sessions_doctor_id_chamber_id_scheduled_start",
                table: "consultation_sessions");

            migrationBuilder.DropIndex(
                name: "ix_consultation_sessions_schedule_id",
                table: "consultation_sessions");

            migrationBuilder.CreateIndex(
                name: "ix_consultation_sessions_doctor_id",
                table: "consultation_sessions",
                column: "doctor_id");
        }
    }
}
