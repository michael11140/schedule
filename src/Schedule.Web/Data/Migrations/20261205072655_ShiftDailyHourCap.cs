using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Schedule.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class ShiftDailyHourCap : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "daily_hour_cap",
                table: "shift_types",
                type: "numeric(4,1)",
                precision: 4,
                scale: 1,
                nullable: false,
                defaultValue: 12m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "daily_hour_cap",
                table: "shift_types");
        }
    }
}
