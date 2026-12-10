using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChamberQ.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DeferredOneCalledConstraint : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_queue_entries_one_called",
                table: "queue_entries");

            // Same rule as the old partial unique index (one 'Called' entry per session), but checked at
            // commit so "complete current + call next" in one save cannot trip over row order.
            migrationBuilder.Sql("""
                ALTER TABLE queue_entries
                    ADD CONSTRAINT ux_queue_entries_one_called
                    EXCLUDE USING btree (session_id WITH =) WHERE (status = 'Called')
                    DEFERRABLE INITIALLY DEFERRED;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE queue_entries DROP CONSTRAINT ux_queue_entries_one_called;");

            migrationBuilder.CreateIndex(
                name: "ux_queue_entries_one_called",
                table: "queue_entries",
                column: "session_id",
                unique: true,
                filter: "status = 'Called'");
        }
    }
}
