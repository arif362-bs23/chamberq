using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChamberQ.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SubscriptionsAndDoctorProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "kind",
                table: "organizations",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Hospital");

            migrationBuilder.AddColumn<string>(
                name: "bio",
                table: "doctors",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "consultation_fee",
                table: "doctors",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "gender",
                table: "doctors",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "languages",
                table: "doctors",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "practice_since_year",
                table: "doctors",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "qualifications",
                table: "doctors",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "specialty_key",
                table: "doctors",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "medicine");

            migrationBuilder.CreateTable(
                name: "invoices",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    plan_key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    cycle = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    period_start = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    period_end = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    amount_bdt = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    paid_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    payment_reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invoices", x => x.id);
                    table.ForeignKey(
                        name: "fk_invoices_organizations_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "subscriptions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plan_key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    cycle = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    trial_ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    current_period_start = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    current_period_end = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    suspended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_subscriptions", x => x.id);
                    table.ForeignKey(
                        name: "fk_subscriptions_organizations_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_doctors_specialty_key",
                table: "doctors",
                column: "specialty_key");

            migrationBuilder.CreateIndex(
                name: "ix_invoices_number",
                table: "invoices",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_invoices_tenant_id_status",
                table: "invoices",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_subscriptions_status",
                table: "subscriptions",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_subscriptions_tenant_id",
                table: "subscriptions",
                column: "tenant_id",
                unique: true);

            // Existing doctors had free-text specialties: map them onto the catalogue.
            migrationBuilder.Sql("""
                UPDATE doctors SET specialty_key = CASE
                    WHEN specialty ILIKE 'cardio%' THEN 'cardiology'
                    WHEN specialty ILIKE 'paed%' OR specialty ILIKE 'pediat%' THEN 'paediatrics'
                    WHEN specialty ILIKE 'gyn%' OR specialty ILIKE 'obst%' THEN 'gynaecology'
                    WHEN specialty ILIKE 'derm%' OR specialty ILIKE 'skin%' THEN 'dermatology'
                    WHEN specialty ILIKE 'ortho%' THEN 'orthopaedics'
                    WHEN specialty ILIKE 'neuro%' THEN 'neurology'
                    WHEN specialty ILIKE 'psych%' THEN 'psychiatry'
                    WHEN specialty ILIKE 'ent%' THEN 'ent'
                    ELSE 'medicine' END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "invoices");

            migrationBuilder.DropTable(
                name: "subscriptions");

            migrationBuilder.DropIndex(
                name: "ix_doctors_specialty_key",
                table: "doctors");

            migrationBuilder.DropColumn(
                name: "kind",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "bio",
                table: "doctors");

            migrationBuilder.DropColumn(
                name: "consultation_fee",
                table: "doctors");

            migrationBuilder.DropColumn(
                name: "gender",
                table: "doctors");

            migrationBuilder.DropColumn(
                name: "languages",
                table: "doctors");

            migrationBuilder.DropColumn(
                name: "practice_since_year",
                table: "doctors");

            migrationBuilder.DropColumn(
                name: "qualifications",
                table: "doctors");

            migrationBuilder.DropColumn(
                name: "specialty_key",
                table: "doctors");
        }
    }
}
