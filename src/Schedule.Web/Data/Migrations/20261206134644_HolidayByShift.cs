using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Schedule.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class HolidayByShift : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 國定假日改由班別決定上不上班：先加新欄位，把舊設定搬過去，再拿掉班組的「跟國定假日」和補班
            migrationBuilder.AddColumn<bool>(
                name: "works_on_holidays",
                table: "shift_types",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            // 原本用在「跟國定假日」班組的班別 → 國定假日放假
            migrationBuilder.Sql("""
                UPDATE shift_types SET works_on_holidays = false
                WHERE code IN (SELECT DISTINCT ec.shift_code FROM employee_crews ec
                               JOIN crews c ON c.code = ec.crew_code WHERE c.follows_holidays);
                DELETE FROM holidays WHERE kind = 'MAKEUP';
                """);

            migrationBuilder.DropCheckConstraint(
                name: "ck_holiday_kind",
                table: "holidays");

            migrationBuilder.DropCheckConstraint(
                name: "ck_rule_type",
                table: "crews");

            migrationBuilder.DropColumn(
                name: "kind",
                table: "holidays");

            migrationBuilder.DropColumn(
                name: "follows_holidays",
                table: "crews");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rule_type",
                table: "crews",
                sql: "rule_type IN ('WEEKLY','CYCLE')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_rule_type",
                table: "crews");

            migrationBuilder.DropColumn(
                name: "works_on_holidays",
                table: "shift_types");

            migrationBuilder.AddColumn<string>(
                name: "kind",
                table: "holidays",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "HOLIDAY");

            migrationBuilder.AddColumn<bool>(
                name: "follows_holidays",
                table: "crews",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddCheckConstraint(
                name: "ck_holiday_kind",
                table: "holidays",
                sql: "kind IN ('HOLIDAY','MAKEUP')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rule_type",
                table: "crews",
                sql: "rule_type IN ('WEEKLY','CYCLE') AND (rule_type = 'WEEKLY' OR follows_holidays = false)");
        }
    }
}
