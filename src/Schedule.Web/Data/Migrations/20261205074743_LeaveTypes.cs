using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Schedule.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class LeaveTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "short_name",
                table: "leave_types",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.UpdateData(
                table: "leave_types",
                keyColumn: "code",
                keyValue: "LEAVE",
                columns: new[] { "color", "name", "short_name" },
                values: new object[] { "#BCAAA4", "其他假", "假" });

            migrationBuilder.InsertData(
                table: "leave_types",
                columns: new[] { "code", "color", "is_active", "name", "short_name" },
                values: new object[,]
                {
                    { "ANNUAL", "#F4B084", true, "特休", null },
                    { "OFFICIAL", "#D7B899", true, "公假", null },
                    { "PERSONAL", "#EF9A9A", true, "事假", null },
                    { "SICK", "#F8BBD0", true, "病假", null }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "leave_types",
                keyColumn: "code",
                keyValue: "ANNUAL");

            migrationBuilder.DeleteData(
                table: "leave_types",
                keyColumn: "code",
                keyValue: "OFFICIAL");

            migrationBuilder.DeleteData(
                table: "leave_types",
                keyColumn: "code",
                keyValue: "PERSONAL");

            migrationBuilder.DeleteData(
                table: "leave_types",
                keyColumn: "code",
                keyValue: "SICK");

            migrationBuilder.DropColumn(
                name: "short_name",
                table: "leave_types");

            migrationBuilder.UpdateData(
                table: "leave_types",
                keyColumn: "code",
                keyValue: "LEAVE",
                columns: new[] { "color", "name" },
                values: new object[] { "#F4B084", "請假" });
        }
    }
}
