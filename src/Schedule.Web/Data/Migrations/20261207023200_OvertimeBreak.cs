using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Schedule.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class OvertimeBreak : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "break_minutes",
                table: "overtimes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddCheckConstraint(
                name: "ck_ot_break",
                table: "overtimes",
                sql: "break_minutes >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_ot_break",
                table: "overtimes");

            migrationBuilder.DropColumn(
                name: "break_minutes",
                table: "overtimes");
        }
    }
}
