using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Schedule.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class Wave0Schema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // users.role 取代 is_super_admin：手寫 SQL 保留原本的超級管理者（EF 自動產生的是先刪欄位再加欄位，會丟資料）
            migrationBuilder.Sql("ALTER TABLE users ADD COLUMN role smallint NULL;");
            migrationBuilder.Sql("UPDATE users SET role = CASE WHEN is_super_admin THEN 1 ELSE 2 END;");
            migrationBuilder.Sql("ALTER TABLE users ALTER COLUMN role SET NOT NULL;");
            migrationBuilder.Sql("ALTER TABLE users ADD CONSTRAINT ck_user_role CHECK (role IN (1,2,3));");
            migrationBuilder.Sql("ALTER TABLE users DROP COLUMN is_super_admin;");

            migrationBuilder.AddColumn<string>(
                name: "name_en",
                table: "task_items",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "name_en",
                table: "task_categories",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "name_en",
                table: "shift_types",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "name_en",
                table: "lines",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "name_en",
                table: "leave_types",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "name_en",
                table: "equipments",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "name_en",
                table: "attendance_types",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "audit_logs",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    username = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    table_name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    record_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    action = table.Column<string>(type: "char(1)", nullable: false),
                    display = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    before = table.Column<string>(type: "jsonb", nullable: true),
                    after = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_logs", x => x.id);
                    table.CheckConstraint("ck_audit_action", "action IN ('C','U','D')");
                });

            migrationBuilder.CreateTable(
                name: "daily_breaks",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    emp_no = table.Column<string>(type: "character varying(20)", nullable: false),
                    work_date = table.Column<DateOnly>(type: "date", nullable: false),
                    start_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    end_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_daily_breaks", x => x.id);
                    table.CheckConstraint("ck_db_len", "(CASE WHEN end_time <= start_time THEN interval '1 day' ELSE interval '0' END) + (end_time - start_time) <= interval '4 hours'");
                    table.CheckConstraint("ck_db_time", "start_time <> end_time");
                    table.ForeignKey(
                        name: "fk_daily_breaks_attendances_emp_no_work_date",
                        columns: x => new { x.emp_no, x.work_date },
                        principalTable: "attendances",
                        principalColumns: new[] { "emp_no", "work_date" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.UpdateData(
                table: "attendance_types",
                keyColumn: "code",
                keyValue: "HOLIDAY",
                column: "name_en",
                value: null);

            migrationBuilder.UpdateData(
                table: "attendance_types",
                keyColumn: "code",
                keyValue: "LEAVE",
                column: "name_en",
                value: null);

            migrationBuilder.UpdateData(
                table: "attendance_types",
                keyColumn: "code",
                keyValue: "OFF",
                column: "name_en",
                value: null);

            migrationBuilder.UpdateData(
                table: "attendance_types",
                keyColumn: "code",
                keyValue: "OT",
                column: "name_en",
                value: null);

            migrationBuilder.UpdateData(
                table: "attendance_types",
                keyColumn: "code",
                keyValue: "WORK",
                column: "name_en",
                value: null);

            migrationBuilder.UpdateData(
                table: "leave_types",
                keyColumn: "code",
                keyValue: "ANNUAL",
                column: "name_en",
                value: null);

            migrationBuilder.UpdateData(
                table: "leave_types",
                keyColumn: "code",
                keyValue: "LEAVE",
                column: "name_en",
                value: null);

            migrationBuilder.UpdateData(
                table: "leave_types",
                keyColumn: "code",
                keyValue: "OFFICIAL",
                column: "name_en",
                value: null);

            migrationBuilder.UpdateData(
                table: "leave_types",
                keyColumn: "code",
                keyValue: "PERSONAL",
                column: "name_en",
                value: null);

            migrationBuilder.UpdateData(
                table: "leave_types",
                keyColumn: "code",
                keyValue: "SICK",
                column: "name_en",
                value: null);

            migrationBuilder.AddCheckConstraint(
                name: "ck_user_role",
                table: "users",
                sql: "role IN (1,2,3)");

            migrationBuilder.CreateIndex(
                name: "ix_audit_at",
                table: "audit_logs",
                column: "at");

            migrationBuilder.CreateIndex(
                name: "ix_audit_table_key",
                table: "audit_logs",
                columns: new[] { "table_name", "record_key" });

            migrationBuilder.CreateIndex(
                name: "ix_db_emp_date",
                table: "daily_breaks",
                columns: new[] { "emp_no", "work_date" });

            // 同一人的加班、請假、每日休息時段不能重疊（結束早於或等於開始代表跨夜；tsrange 預設 [)，首尾相接不算重疊；需要 btree_gist，InitialCreate 已啟用）
            foreach (var table in new[] { "overtimes", "leaves", "daily_breaks" })
            {
                var name = table switch { "overtimes" => "ex_ot_no_overlap", "leaves" => "ex_leave_no_overlap", _ => "ex_db_no_overlap" };
                migrationBuilder.Sql(
                    $"ALTER TABLE {table} ADD CONSTRAINT {name} EXCLUDE USING gist (" +
                    "emp_no WITH =, " +
                    "tsrange(work_date + start_time, " +
                    "work_date + end_time + CASE WHEN end_time <= start_time THEN interval '1 day' ELSE interval '0' END) " +
                    "WITH &&);");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE leaves DROP CONSTRAINT ex_leave_no_overlap;");
            migrationBuilder.Sql("ALTER TABLE overtimes DROP CONSTRAINT ex_ot_no_overlap;");
            // daily_breaks 的排除條件跟著資料表一起刪除

            migrationBuilder.DropTable(
                name: "audit_logs");

            migrationBuilder.DropTable(
                name: "daily_breaks");

            migrationBuilder.DropColumn(
                name: "name_en",
                table: "task_items");

            migrationBuilder.DropColumn(
                name: "name_en",
                table: "task_categories");

            migrationBuilder.DropColumn(
                name: "name_en",
                table: "shift_types");

            migrationBuilder.DropColumn(
                name: "name_en",
                table: "lines");

            migrationBuilder.DropColumn(
                name: "name_en",
                table: "leave_types");

            migrationBuilder.DropColumn(
                name: "name_en",
                table: "equipments");

            migrationBuilder.DropColumn(
                name: "name_en",
                table: "attendance_types");

            // 還原 is_super_admin：role = 1 的帳號設回超級管理者
            migrationBuilder.Sql("ALTER TABLE users ADD COLUMN is_super_admin boolean NOT NULL DEFAULT false;");
            migrationBuilder.Sql("UPDATE users SET is_super_admin = (role = 1);");
            migrationBuilder.Sql("ALTER TABLE users DROP CONSTRAINT ck_user_role;");
            migrationBuilder.Sql("ALTER TABLE users DROP COLUMN role;");
        }
    }
}
