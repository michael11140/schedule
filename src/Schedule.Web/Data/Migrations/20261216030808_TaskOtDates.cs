using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Schedule.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class TaskOtDates : Migration
    {
        /// <summary>
        /// 把「工作到班別時間軸上哪一天」的算法（TaskTimeline.Span）搬到 SQL：
        /// 區間（結束 ≤ 開始代表隔天）平移 -1440／0／+1440 分鐘，選離班別到班～離班最近的（重疊＝距離 0），
        /// 距離一樣就選開始時間離到班時間較近的，再一樣取較小的平移。沒有班別（休息日、沒派人）平移 0。
        /// 用法：前面接 WITH src(id, x, y, ss, se) AS (...)，x、y 是區間的開始、結束分鐘，ss、se 是班別的到班、離班分鐘（離班已加過隔天）。
        /// </summary>
        private const string Place = """
            SELECT DISTINCT ON (s.id) s.id, c.dm
            FROM src s
            CROSS JOIN (VALUES (-1440), (0), (1440)) AS c(dm)
            WHERE s.ss IS NOT NULL OR c.dm = 0
            ORDER BY s.id,
                     GREATEST(0, s.ss - (s.y + c.dm), (s.x + c.dm) - s.se),
                     ABS((s.x + c.dm) - s.ss),
                     c.dm
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_tasks_time",
                table: "tasks");

            migrationBuilder.DropCheckConstraint(
                name: "ck_ot_time",
                table: "overtimes");

            // 先加成可以空白的欄位，回填之後加班的再改成必填
            migrationBuilder.AddColumn<DateOnly>(
                name: "end_date",
                table: "tasks",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "start_date",
                table: "tasks",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "end_date",
                table: "overtimes",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "start_date",
                table: "overtimes",
                type: "date",
                nullable: true);

            // 加班：班別＝那天出勤（emp_no, work_date）的班別
            migrationBuilder.Sql($$"""
                WITH src AS (
                    SELECT m.id, m.x,
                           CASE WHEN m.e <= m.x THEN m.e + 1440 ELSE m.e END AS y,
                           m.ss,
                           CASE WHEN m.se <= m.ss THEN m.se + 1440 ELSE m.se END AS se
                    FROM (
                        SELECT o.id,
                               (extract(hour FROM o.start_time) * 60 + extract(minute FROM o.start_time))::int AS x,
                               (extract(hour FROM o.end_time) * 60 + extract(minute FROM o.end_time))::int AS e,
                               (extract(hour FROM st.attend_start) * 60 + extract(minute FROM st.attend_start))::int AS ss,
                               (extract(hour FROM st.attend_end) * 60 + extract(minute FROM st.attend_end))::int AS se
                        FROM overtimes o
                        LEFT JOIN attendances a ON a.emp_no = o.emp_no AND a.work_date = o.work_date
                        LEFT JOIN shift_types st ON st.code = a.shift_code
                    ) m
                ), placed AS (
                    {{Place}}
                )
                UPDATE overtimes o
                SET start_date = o.work_date + p.dm / 1440,
                    end_date = o.work_date + p.dm / 1440 + CASE WHEN o.end_time <= o.start_time THEN 1 ELSE 0 END
                FROM placed p
                WHERE p.id = o.id;
                """);

            // 工作：班別＝派的人裡（工號排序）第一個那天有班別的人的班別；整個班（沒有開始、結束時間）的工作這一步不處理，下一步補成班的到班～離班
            migrationBuilder.Sql($$"""
                WITH src AS (
                    SELECT m.id, m.x,
                           CASE WHEN m.e <= m.x THEN m.e + 1440 ELSE m.e END AS y,
                           m.ss,
                           CASE WHEN m.se <= m.ss THEN m.se + 1440 ELSE m.se END AS se
                    FROM (
                        SELECT t.id,
                               (extract(hour FROM t.start_time) * 60 + extract(minute FROM t.start_time))::int AS x,
                               (extract(hour FROM t.end_time) * 60 + extract(minute FROM t.end_time))::int AS e,
                               (extract(hour FROM sh.attend_start) * 60 + extract(minute FROM sh.attend_start))::int AS ss,
                               (extract(hour FROM sh.attend_end) * 60 + extract(minute FROM sh.attend_end))::int AS se
                        FROM tasks t
                        LEFT JOIN LATERAL (
                            SELECT st.attend_start, st.attend_end
                            FROM task_assignees ta
                            JOIN attendances a ON a.emp_no = ta.emp_no AND a.work_date = t.work_date AND a.shift_code IS NOT NULL
                            JOIN shift_types st ON st.code = a.shift_code
                            WHERE ta.task_id = t.id
                            ORDER BY ta.emp_no
                            LIMIT 1
                        ) sh ON true
                        WHERE t.start_time IS NOT NULL AND t.end_time IS NOT NULL
                    ) m
                ), placed AS (
                    {{Place}}
                )
                UPDATE tasks t
                SET start_date = t.work_date + p.dm / 1440,
                    end_date = t.work_date + p.dm / 1440 + CASE WHEN t.end_time <= t.start_time THEN 1 ELSE 0 END
                FROM placed p
                WHERE p.id = t.id;
                """);

            // 整個班（沒有開始、結束時間）的工作改成明確的時間：用派的人裡（工號排序）第一個那天有班別的人的到班～離班；
            // 開始日期＝所屬日，離班 ≤ 到班（夜班）時結束日期＝隔天
            migrationBuilder.Sql("""
                UPDATE tasks t
                SET start_time = sh.attend_start,
                    end_time = sh.attend_end,
                    start_date = t.work_date,
                    end_date = t.work_date + CASE WHEN sh.attend_end <= sh.attend_start THEN 1 ELSE 0 END
                FROM (
                    SELECT t2.id, x.attend_start, x.attend_end
                    FROM tasks t2
                    CROSS JOIN LATERAL (
                        SELECT st.attend_start, st.attend_end
                        FROM task_assignees ta
                        JOIN attendances a ON a.emp_no = ta.emp_no AND a.work_date = t2.work_date AND a.shift_code IS NOT NULL
                        JOIN shift_types st ON st.code = a.shift_code
                        WHERE ta.task_id = t2.id
                        ORDER BY ta.emp_no
                        LIMIT 1
                    ) x
                    WHERE t2.start_time IS NULL OR t2.end_time IS NULL
                ) sh
                WHERE sh.id = t.id;
                """);

            // 還有整個班的工作找不到班別：不刪資料，整個 migration 退回，請先處理那些工作
            migrationBuilder.Sql("""
                DO $$
                DECLARE
                    n int;
                    ids text;
                BEGIN
                    SELECT count(*), string_agg(id::text, ', ' ORDER BY id)
                      INTO n, ids
                      FROM tasks
                     WHERE start_time IS NULL OR end_time IS NULL OR start_date IS NULL OR end_date IS NULL;
                    IF n > 0 THEN
                        RAISE EXCEPTION '有 % 筆整個班的工作找不到班別（那天沒派人，或派的人沒有班別），無法補上開始、結束時間；請先替它們填上時間或刪除後再升級。工作編號：%', n, ids;
                    END IF;
                END
                $$;
                """);

            migrationBuilder.AlterColumn<DateOnly>(
                name: "end_date",
                table: "overtimes",
                type: "date",
                nullable: false,
                oldClrType: typeof(DateOnly),
                oldType: "date",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateOnly>(
                name: "start_date",
                table: "overtimes",
                type: "date",
                nullable: false,
                oldClrType: typeof(DateOnly),
                oldType: "date",
                oldNullable: true);

            // 工作的開始、結束日期時間改成必填（上面已確保沒有空白）
            foreach (var col in new[] { "start_time", "end_time" })
                migrationBuilder.AlterColumn<TimeOnly>(
                    name: col,
                    table: "tasks",
                    type: "time without time zone",
                    nullable: false,
                    oldClrType: typeof(TimeOnly),
                    oldType: "time without time zone",
                    oldNullable: true);

            foreach (var col in new[] { "start_date", "end_date" })
                migrationBuilder.AlterColumn<DateOnly>(
                    name: col,
                    table: "tasks",
                    type: "date",
                    nullable: false,
                    oldClrType: typeof(DateOnly),
                    oldType: "date",
                    oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_tasks_range",
                table: "tasks",
                sql: "start_date BETWEEN work_date - 1 AND work_date + 1");

            migrationBuilder.AddCheckConstraint(
                name: "ck_tasks_time",
                table: "tasks",
                sql: "end_date + end_time > start_date + start_time AND end_date + end_time <= start_date + start_time + interval '24 hours'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_ot_start_date",
                table: "overtimes",
                sql: "start_date BETWEEN work_date - 1 AND work_date + 1");

            migrationBuilder.AddCheckConstraint(
                name: "ck_ot_time",
                table: "overtimes",
                sql: "end_date + end_time > start_date + start_time AND end_date + end_time <= start_date + start_time + interval '24 hours'");

            // 同一人的加班不能重疊：改用實際的開始、結束日期時間（tsrange 預設 [)，首尾相接不算重疊）
            migrationBuilder.Sql("ALTER TABLE overtimes DROP CONSTRAINT ex_ot_no_overlap;");
            migrationBuilder.Sql(
                "ALTER TABLE overtimes ADD CONSTRAINT ex_ot_no_overlap EXCLUDE USING gist (" +
                "emp_no WITH =, tsrange(start_date + start_time, end_date + end_time) WITH &&);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE overtimes DROP CONSTRAINT ex_ot_no_overlap;");
            migrationBuilder.Sql(
                "ALTER TABLE overtimes ADD CONSTRAINT ex_ot_no_overlap EXCLUDE USING gist (" +
                "emp_no WITH =, " +
                "tsrange(work_date + start_time, " +
                "work_date + end_time + CASE WHEN end_time <= start_time THEN interval '1 day' ELSE interval '0' END) " +
                "WITH &&);");

            migrationBuilder.DropCheckConstraint(
                name: "ck_tasks_range",
                table: "tasks");

            migrationBuilder.DropCheckConstraint(
                name: "ck_tasks_time",
                table: "tasks");

            migrationBuilder.DropCheckConstraint(
                name: "ck_ot_start_date",
                table: "overtimes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_ot_time",
                table: "overtimes");

            // 整個班的工作已補成明確時間，退回時維持原樣，只是欄位又可以空白
            foreach (var col in new[] { "start_time", "end_time" })
                migrationBuilder.AlterColumn<TimeOnly>(
                    name: col,
                    table: "tasks",
                    type: "time without time zone",
                    nullable: true,
                    oldClrType: typeof(TimeOnly),
                    oldType: "time without time zone");

            migrationBuilder.DropColumn(
                name: "end_date",
                table: "tasks");

            migrationBuilder.DropColumn(
                name: "start_date",
                table: "tasks");

            migrationBuilder.DropColumn(
                name: "end_date",
                table: "overtimes");

            migrationBuilder.DropColumn(
                name: "start_date",
                table: "overtimes");

            migrationBuilder.AddCheckConstraint(
                name: "ck_tasks_time",
                table: "tasks",
                sql: "(start_time IS NULL) = (end_time IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_ot_time",
                table: "overtimes",
                sql: "start_time <> end_time");
        }
    }
}
