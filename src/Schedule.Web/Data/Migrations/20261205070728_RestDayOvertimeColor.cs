using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Schedule.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class RestDayOvertimeColor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "attendance_types",
                keyColumn: "code",
                keyValue: "OT",
                columns: new[] { "color", "name" },
                values: new object[] { "#C0DD97", "休息日加班" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "attendance_types",
                keyColumn: "code",
                keyValue: "OT",
                columns: new[] { "color", "name" },
                values: new object[] { "#FFFF00", "加班" });
        }
    }
}
