using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Schedule.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:btree_gist", ",,");

            migrationBuilder.CreateTable(
                name: "attendance_types",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    is_working = table.Column<bool>(type: "boolean", nullable: false),
                    color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_attendance_types", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "crews",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    rule_type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    follows_holidays = table.Column<bool>(type: "boolean", nullable: false),
                    anchor_date = table.Column<DateOnly>(type: "date", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_crews", x => x.code);
                    table.CheckConstraint("ck_crew_anchor", "rule_type <> 'CYCLE' OR anchor_date IS NOT NULL");
                    table.CheckConstraint("ck_rule_type", "rule_type IN ('WEEKLY','CYCLE') AND (rule_type = 'WEEKLY' OR follows_holidays = false)");
                });

            migrationBuilder.CreateTable(
                name: "daily_notes",
                columns: table => new
                {
                    work_date = table.Column<DateOnly>(type: "date", nullable: false),
                    content = table.Column<string>(type: "text", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_daily_notes", x => x.work_date);
                });

            migrationBuilder.CreateTable(
                name: "employees",
                columns: table => new
                {
                    emp_no = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    emp_type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_employees", x => x.emp_no);
                    table.CheckConstraint("ck_emp_type", "emp_type IN ('DL','IDL','A-TEAM')");
                });

            migrationBuilder.CreateTable(
                name: "holidays",
                columns: table => new
                {
                    holiday_date = table.Column<DateOnly>(type: "date", nullable: false),
                    name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_holidays", x => x.holiday_date);
                    table.CheckConstraint("ck_holiday_kind", "kind IN ('HOLIDAY','MAKEUP')");
                });

            migrationBuilder.CreateTable(
                name: "leave_types",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_leave_types", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "lines",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    area = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lines", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "shift_types",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    attend_start = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    attend_end = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    regular_start = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    regular_end = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    fixed_ot_start = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    fixed_ot_end = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    break1start = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    break1end = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    break2start = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    break2end = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    monthly_ot_cap = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false, defaultValue: 46m),
                    color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_shift_types", x => x.code);
                    table.CheckConstraint("ck_shift_color", "color ~ '^#[0-9A-Fa-f]{6}$'");
                });

            migrationBuilder.CreateTable(
                name: "task_categories",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_task_categories", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    username = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    password_hash = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    display_name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    last_login_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_users", x => x.username);
                });

            migrationBuilder.CreateTable(
                name: "crew_segments",
                columns: table => new
                {
                    crew_code = table.Column<string>(type: "character varying(20)", nullable: false),
                    seq = table.Column<short>(type: "smallint", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    days = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_crew_segments", x => new { x.crew_code, x.seq });
                    table.CheckConstraint("ck_segment", "kind IN ('WORK','OFF') AND days > 0");
                    table.ForeignKey(
                        name: "fk_crew_segments_crews_crew_code",
                        column: x => x.crew_code,
                        principalTable: "crews",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "equipments",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    line_code = table.Column<string>(type: "character varying(30)", nullable: false),
                    equip_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_equipments", x => x.code);
                    table.UniqueConstraint("uq_equip_line", x => new { x.line_code, x.code });
                    table.ForeignKey(
                        name: "fk_equipments_lines_line_code",
                        column: x => x.line_code,
                        principalTable: "lines",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "attendances",
                columns: table => new
                {
                    emp_no = table.Column<string>(type: "character varying(20)", nullable: false),
                    work_date = table.Column<DateOnly>(type: "date", nullable: false),
                    crew_code = table.Column<string>(type: "character varying(20)", nullable: false),
                    shift_code = table.Column<string>(type: "character varying(20)", nullable: true),
                    attendance_code = table.Column<string>(type: "character varying(20)", nullable: false),
                    is_manual = table.Column<bool>(type: "boolean", nullable: false),
                    note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_attendances", x => new { x.emp_no, x.work_date });
                    table.ForeignKey(
                        name: "fk_attendances_attendance_types_attendance_code",
                        column: x => x.attendance_code,
                        principalTable: "attendance_types",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_attendances_crews_crew_code",
                        column: x => x.crew_code,
                        principalTable: "crews",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_attendances_employees_emp_no",
                        column: x => x.emp_no,
                        principalTable: "employees",
                        principalColumn: "emp_no",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_attendances_shift_types_shift_code",
                        column: x => x.shift_code,
                        principalTable: "shift_types",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "employee_crews",
                columns: table => new
                {
                    emp_no = table.Column<string>(type: "character varying(20)", nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    end_date = table.Column<DateOnly>(type: "date", nullable: true),
                    crew_code = table.Column<string>(type: "character varying(20)", nullable: false),
                    shift_code = table.Column<string>(type: "character varying(20)", nullable: false),
                    note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_employee_crews", x => new { x.emp_no, x.start_date });
                    table.CheckConstraint("ck_ec_dates", "end_date IS NULL OR end_date >= start_date");
                    table.ForeignKey(
                        name: "fk_employee_crews_crews_crew_code",
                        column: x => x.crew_code,
                        principalTable: "crews",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_employee_crews_employees_emp_no",
                        column: x => x.emp_no,
                        principalTable: "employees",
                        principalColumn: "emp_no",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_employee_crews_shift_types_shift_code",
                        column: x => x.shift_code,
                        principalTable: "shift_types",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "task_items",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    category_code = table.Column<string>(type: "character varying(20)", nullable: false),
                    name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_task_items", x => x.code);
                    table.ForeignKey(
                        name: "fk_task_items_task_categories_category_code",
                        column: x => x.category_code,
                        principalTable: "task_categories",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "leaves",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    emp_no = table.Column<string>(type: "character varying(20)", nullable: false),
                    work_date = table.Column<DateOnly>(type: "date", nullable: false),
                    leave_code = table.Column<string>(type: "character varying(20)", nullable: false),
                    start_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    end_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_leaves", x => x.id);
                    table.CheckConstraint("ck_leave_time", "start_time <> end_time");
                    table.ForeignKey(
                        name: "fk_leaves_attendances_emp_no_work_date",
                        columns: x => new { x.emp_no, x.work_date },
                        principalTable: "attendances",
                        principalColumns: new[] { "emp_no", "work_date" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_leaves_leave_types_leave_code",
                        column: x => x.leave_code,
                        principalTable: "leave_types",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "overtimes",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    emp_no = table.Column<string>(type: "character varying(20)", nullable: false),
                    work_date = table.Column<DateOnly>(type: "date", nullable: false),
                    start_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    end_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_overtimes", x => x.id);
                    table.CheckConstraint("ck_ot_time", "start_time <> end_time");
                    table.ForeignKey(
                        name: "fk_overtimes_attendances_emp_no_work_date",
                        columns: x => new { x.emp_no, x.work_date },
                        principalTable: "attendances",
                        principalColumns: new[] { "emp_no", "work_date" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "task_item_equip_types",
                columns: table => new
                {
                    item_code = table.Column<string>(type: "character varying(30)", nullable: false),
                    equip_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_task_item_equip_types", x => new { x.item_code, x.equip_type });
                    table.ForeignKey(
                        name: "fk_task_item_equip_types_task_items_item_code",
                        column: x => x.item_code,
                        principalTable: "task_items",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "tasks",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    work_date = table.Column<DateOnly>(type: "date", nullable: false),
                    start_time = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    end_time = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    item_code = table.Column<string>(type: "character varying(30)", nullable: false),
                    line_code = table.Column<string>(type: "character varying(30)", nullable: true),
                    equipment_code = table.Column<string>(type: "character varying(30)", nullable: true),
                    description = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tasks", x => x.id);
                    table.CheckConstraint("ck_tasks_line", "equipment_code IS NULL OR line_code IS NOT NULL");
                    table.CheckConstraint("ck_tasks_time", "(start_time IS NULL) = (end_time IS NULL)");
                    table.ForeignKey(
                        name: "fk_tasks_equipments_line_code_equipment_code",
                        columns: x => new { x.line_code, x.equipment_code },
                        principalTable: "equipments",
                        principalColumns: new[] { "line_code", "code" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_tasks_lines_line_code",
                        column: x => x.line_code,
                        principalTable: "lines",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_tasks_task_items_item_code",
                        column: x => x.item_code,
                        principalTable: "task_items",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "task_assignees",
                columns: table => new
                {
                    task_id = table.Column<int>(type: "integer", nullable: false),
                    emp_no = table.Column<string>(type: "character varying(20)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_task_assignees", x => new { x.task_id, x.emp_no });
                    table.ForeignKey(
                        name: "fk_task_assignees_employees_emp_no",
                        column: x => x.emp_no,
                        principalTable: "employees",
                        principalColumn: "emp_no",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_task_assignees_tasks_task_id",
                        column: x => x.task_id,
                        principalTable: "tasks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "attendance_types",
                columns: new[] { "code", "color", "is_working", "name" },
                values: new object[,]
                {
                    { "HOLIDAY", "#BFBFBF", false, "國定假日" },
                    { "LEAVE", "#F4B084", false, "請假" },
                    { "OFF", "#BFBFBF", false, "輪休" },
                    { "OT", "#FFFF00", true, "加班" },
                    { "WORK", "#FFFFFF", true, "上班" }
                });

            migrationBuilder.InsertData(
                table: "leave_types",
                columns: new[] { "code", "color", "is_active", "name" },
                values: new object[] { "LEAVE", "#F4B084", true, "請假" });

            migrationBuilder.CreateIndex(
                name: "ix_att_date",
                table: "attendances",
                column: "work_date");

            migrationBuilder.CreateIndex(
                name: "ix_attendances_attendance_code",
                table: "attendances",
                column: "attendance_code");

            migrationBuilder.CreateIndex(
                name: "ix_attendances_crew_code",
                table: "attendances",
                column: "crew_code");

            migrationBuilder.CreateIndex(
                name: "ix_attendances_shift_code",
                table: "attendances",
                column: "shift_code");

            migrationBuilder.CreateIndex(
                name: "ix_ec_crew",
                table: "employee_crews",
                columns: new[] { "crew_code", "start_date" });

            migrationBuilder.CreateIndex(
                name: "ix_employee_crews_shift_code",
                table: "employee_crews",
                column: "shift_code");

            migrationBuilder.CreateIndex(
                name: "ix_leave_emp_date",
                table: "leaves",
                columns: new[] { "emp_no", "work_date" });

            migrationBuilder.CreateIndex(
                name: "ix_leaves_leave_code",
                table: "leaves",
                column: "leave_code");

            migrationBuilder.CreateIndex(
                name: "ix_ot_emp_date",
                table: "overtimes",
                columns: new[] { "emp_no", "work_date" });

            migrationBuilder.CreateIndex(
                name: "ix_ta_emp",
                table: "task_assignees",
                column: "emp_no");

            migrationBuilder.CreateIndex(
                name: "ix_tiet_type",
                table: "task_item_equip_types",
                column: "equip_type");

            migrationBuilder.CreateIndex(
                name: "ix_task_items_category_code",
                table: "task_items",
                column: "category_code");

            migrationBuilder.CreateIndex(
                name: "ix_tasks_date",
                table: "tasks",
                columns: new[] { "work_date", "start_time" });

            migrationBuilder.CreateIndex(
                name: "ix_tasks_item_code",
                table: "tasks",
                column: "item_code");

            migrationBuilder.CreateIndex(
                name: "ix_tasks_line_code_equipment_code",
                table: "tasks",
                columns: new[] { "line_code", "equipment_code" });

            // 同一人的班組期間不能重疊（EF Core 無法描述排除條件，用 SQL 建立；需要 btree_gist）
            migrationBuilder.Sql(
                "ALTER TABLE employee_crews ADD CONSTRAINT ex_ec_overlap " +
                "EXCLUDE USING gist (emp_no WITH =, daterange(start_date, end_date, '[]') WITH &&);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "crew_segments");

            migrationBuilder.DropTable(
                name: "daily_notes");

            migrationBuilder.DropTable(
                name: "employee_crews");

            migrationBuilder.DropTable(
                name: "holidays");

            migrationBuilder.DropTable(
                name: "leaves");

            migrationBuilder.DropTable(
                name: "overtimes");

            migrationBuilder.DropTable(
                name: "task_assignees");

            migrationBuilder.DropTable(
                name: "task_item_equip_types");

            migrationBuilder.DropTable(
                name: "users");

            migrationBuilder.DropTable(
                name: "leave_types");

            migrationBuilder.DropTable(
                name: "attendances");

            migrationBuilder.DropTable(
                name: "tasks");

            migrationBuilder.DropTable(
                name: "attendance_types");

            migrationBuilder.DropTable(
                name: "crews");

            migrationBuilder.DropTable(
                name: "employees");

            migrationBuilder.DropTable(
                name: "shift_types");

            migrationBuilder.DropTable(
                name: "equipments");

            migrationBuilder.DropTable(
                name: "task_items");

            migrationBuilder.DropTable(
                name: "lines");

            migrationBuilder.DropTable(
                name: "task_categories");
        }
    }
}
