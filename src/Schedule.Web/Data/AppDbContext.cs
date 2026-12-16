using Microsoft.EntityFrameworkCore;
using Schedule.Web.Data.Entities;

namespace Schedule.Web.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<ShiftType> ShiftTypes => Set<ShiftType>();
    public DbSet<Crew> Crews => Set<Crew>();
    public DbSet<CrewSegment> CrewSegments => Set<CrewSegment>();
    public DbSet<Holiday> Holidays => Set<Holiday>();

    /// <summary>這段期間的國定假日日期（排班、加班合計、月班表共用）。</summary>
    public async Task<HashSet<DateOnly>> HolidayDatesAsync(DateOnly from, DateOnly to) =>
        (await Holidays.Where(h => h.HolidayDate >= from && h.HolidayDate <= to).Select(h => h.HolidayDate).ToListAsync()).ToHashSet();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<EmployeeCrew> EmployeeCrews => Set<EmployeeCrew>();
    public DbSet<AttendanceType> AttendanceTypes => Set<AttendanceType>();
    public DbSet<LeaveType> LeaveTypes => Set<LeaveType>();
    public DbSet<TaskCategory> TaskCategories => Set<TaskCategory>();
    public DbSet<TaskItem> TaskItems => Set<TaskItem>();
    public DbSet<TaskItemEquipType> TaskItemEquipTypes => Set<TaskItemEquipType>();
    public DbSet<Line> Lines => Set<Line>();
    public DbSet<Equipment> Equipments => Set<Equipment>();
    public DbSet<Attendance> Attendances => Set<Attendance>();
    public DbSet<Overtime> Overtimes => Set<Overtime>();
    public DbSet<Leave> Leaves => Set<Leave>();
    public DbSet<WorkTask> Tasks => Set<WorkTask>();
    public DbSet<TaskAssignee> TaskAssignees => Set<TaskAssignee>();
    public DbSet<DailyNote> DailyNotes => Set<DailyNote>();
    public DbSet<DailyBreak> DailyBreaks => Set<DailyBreak>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        // btree_gist：讓 employee_crews 可以用排除條件保證期間不重疊（見 migration）。
        b.HasPostgresExtension("btree_gist");

        b.Entity<User>(e =>
        {
            e.HasKey(x => x.Username);
            e.Property(x => x.Username).HasMaxLength(30);
            e.Property(x => x.PasswordHash).HasMaxLength(200);
            e.Property(x => x.DisplayName).HasMaxLength(50);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
            e.ToTable(t => t.HasCheckConstraint("ck_user_role", "role IN (1,2,3)"));
        });

        b.Entity<ShiftType>(e =>
        {
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(50);
            e.Property(x => x.NameEn).HasMaxLength(50);
            e.Property(x => x.ShortName).HasMaxLength(2);
            e.Property(x => x.MonthlyOtCap).HasPrecision(5, 1).HasDefaultValue(46m);
            e.Property(x => x.AbnormalOtCap).HasPrecision(5, 1).HasDefaultValue(60m);
            e.Property(x => x.FinalOtCap).HasPrecision(5, 1).HasDefaultValue(80m);
            e.Property(x => x.DailyHourCap).HasPrecision(4, 1).HasDefaultValue(12m);
            e.Property(x => x.WorksOnHolidays).HasDefaultValue(true);
            e.Property(x => x.Color).HasMaxLength(7);
            e.ToTable(t => t.HasCheckConstraint("ck_shift_color", "color ~ '^#[0-9A-Fa-f]{6}$'"));
        });

        b.Entity<Crew>(e =>
        {
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(50);
            e.Property(x => x.RuleType).HasMaxLength(10);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_rule_type",
                    "rule_type IN ('WEEKLY','CYCLE')");
                t.HasCheckConstraint("ck_crew_anchor", "rule_type <> 'CYCLE' OR anchor_date IS NOT NULL");
            });
        });

        b.Entity<CrewSegment>(e =>
        {
            e.HasKey(x => new { x.CrewCode, x.Seq });
            e.Property(x => x.Kind).HasMaxLength(10);
            e.HasOne(x => x.Crew).WithMany(c => c.Segments).HasForeignKey(x => x.CrewCode)
                .OnDelete(DeleteBehavior.Cascade);
            e.ToTable(t => t.HasCheckConstraint("ck_segment", "kind IN ('WORK','OFF') AND days > 0"));
        });

        b.Entity<Holiday>(e =>
        {
            e.HasKey(x => x.HolidayDate);
            e.Property(x => x.Name).HasMaxLength(50);
        });

        b.Entity<Employee>(e =>
        {
            e.HasKey(x => x.EmpNo);
            e.Property(x => x.EmpNo).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(50);
            e.Property(x => x.EmpType).HasMaxLength(10);
            e.Property(x => x.Note).HasMaxLength(200);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
            e.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
            e.ToTable(t => t.HasCheckConstraint("ck_emp_type", "emp_type IN ('DL','IDL','A-TEAM')"));
        });

        b.Entity<EmployeeCrew>(e =>
        {
            e.HasKey(x => new { x.EmpNo, x.StartDate });
            e.Property(x => x.Note).HasMaxLength(200);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
            e.HasOne(x => x.Employee).WithMany(p => p.CrewPeriods).HasForeignKey(x => x.EmpNo);
            e.HasOne(x => x.Crew).WithMany().HasForeignKey(x => x.CrewCode);
            e.HasOne(x => x.Shift).WithMany().HasForeignKey(x => x.ShiftCode);
            e.HasIndex(x => new { x.CrewCode, x.StartDate }).HasDatabaseName("ix_ec_crew");
            e.ToTable(t => t.HasCheckConstraint("ck_ec_dates", "end_date IS NULL OR end_date >= start_date"));
        });

        b.Entity<AttendanceType>(e =>
        {
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(50);
            e.Property(x => x.NameEn).HasMaxLength(50);
            e.Property(x => x.Color).HasMaxLength(7);
        });

        b.Entity<LeaveType>(e =>
        {
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(50);
            e.Property(x => x.NameEn).HasMaxLength(50);
            e.Property(x => x.ShortName).HasMaxLength(2);
            e.Property(x => x.Color).HasMaxLength(7);
        });

        b.Entity<TaskCategory>(e =>
        {
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(50);
            e.Property(x => x.NameEn).HasMaxLength(50);
            e.Property(x => x.Color).HasMaxLength(7);
        });

        b.Entity<TaskItem>(e =>
        {
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).HasMaxLength(30);
            e.Property(x => x.Name).HasMaxLength(50);
            e.Property(x => x.NameEn).HasMaxLength(50);
            e.HasOne(x => x.Category).WithMany(c => c.Items).HasForeignKey(x => x.CategoryCode);
        });

        b.Entity<TaskItemEquipType>(e =>
        {
            e.HasKey(x => new { x.ItemCode, x.EquipType });
            e.Property(x => x.EquipType).HasMaxLength(30);
            e.HasOne(x => x.Item).WithMany(i => i.EquipTypes).HasForeignKey(x => x.ItemCode)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.EquipType).HasDatabaseName("ix_tiet_type");
        });

        b.Entity<Line>(e =>
        {
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).HasMaxLength(30);
            e.Property(x => x.Name).HasMaxLength(50);
            e.Property(x => x.NameEn).HasMaxLength(50);
            e.Property(x => x.Area).HasMaxLength(20);
        });

        b.Entity<Equipment>(e =>
        {
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).HasMaxLength(30);
            e.Property(x => x.Name).HasMaxLength(50);
            e.Property(x => x.NameEn).HasMaxLength(50);
            e.Property(x => x.EquipType).HasMaxLength(30);
            e.HasOne(x => x.Line).WithMany(l => l.Equipments).HasForeignKey(x => x.LineCode);
            // 給 tasks 的複合外鍵參照：保證機台屬於所填的產線
            e.HasAlternateKey(x => new { x.LineCode, x.Code }).HasName("uq_equip_line");
        });

        b.Entity<Attendance>(e =>
        {
            e.HasKey(x => new { x.EmpNo, x.WorkDate });
            e.Property(x => x.Note).HasMaxLength(200);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
            e.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmpNo);
            e.HasOne(x => x.Crew).WithMany().HasForeignKey(x => x.CrewCode);
            e.HasOne(x => x.Shift).WithMany().HasForeignKey(x => x.ShiftCode);
            e.HasOne(x => x.Type).WithMany().HasForeignKey(x => x.AttendanceCode);
            e.HasIndex(x => x.WorkDate).HasDatabaseName("ix_att_date");
        });

        b.Entity<Overtime>(e =>
        {
            e.Property(x => x.Note).HasMaxLength(200);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
            e.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
            e.HasOne(x => x.Attendance).WithMany(a => a.Overtimes)
                .HasForeignKey(x => new { x.EmpNo, x.WorkDate });
            e.HasIndex(x => new { x.EmpNo, x.WorkDate }).HasDatabaseName("ix_ot_emp_date");
            e.Property(x => x.BreakMinutes).HasDefaultValue(0);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_ot_time", "end_date + end_time > start_date + start_time AND end_date + end_time <= start_date + start_time + interval '24 hours'");
                t.HasCheckConstraint("ck_ot_start_date", "start_date BETWEEN work_date - 1 AND work_date + 1");
                t.HasCheckConstraint("ck_ot_break", "break_minutes >= 0");
            });
        });

        b.Entity<Leave>(e =>
        {
            e.Property(x => x.Note).HasMaxLength(200);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
            e.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
            e.HasOne(x => x.Attendance).WithMany(a => a.Leaves)
                .HasForeignKey(x => new { x.EmpNo, x.WorkDate });
            e.HasOne(x => x.LeaveType).WithMany().HasForeignKey(x => x.LeaveCode);
            e.HasIndex(x => new { x.EmpNo, x.WorkDate }).HasDatabaseName("ix_leave_emp_date");
            e.ToTable(t => t.HasCheckConstraint("ck_leave_time", "start_time <> end_time"));
        });

        b.Entity<WorkTask>(e =>
        {
            e.ToTable("tasks", t =>
            {
                t.HasCheckConstraint("ck_tasks_time", "(start_time IS NULL) = (end_time IS NULL) AND (start_time IS NULL) = (start_date IS NULL) AND (start_time IS NULL) = (end_date IS NULL)");
                t.HasCheckConstraint("ck_tasks_range", "start_time IS NULL OR (end_date + end_time > start_date + start_time AND end_date + end_time <= start_date + start_time + interval '24 hours' AND start_date BETWEEN work_date - 1 AND work_date + 1)");
                t.HasCheckConstraint("ck_tasks_line", "equipment_code IS NULL OR line_code IS NOT NULL");
            });
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
            e.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
            e.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemCode);
            e.HasOne(x => x.Line).WithMany().HasForeignKey(x => x.LineCode);
            e.HasOne(x => x.Equipment).WithMany()
                .HasForeignKey(x => new { x.LineCode, x.EquipmentCode })
                .HasPrincipalKey(x => new { x.LineCode, x.Code });
            e.HasIndex(x => new { x.WorkDate, x.StartTime }).HasDatabaseName("ix_tasks_date");
        });

        b.Entity<TaskAssignee>(e =>
        {
            e.HasKey(x => new { x.TaskId, x.EmpNo });
            e.HasOne(x => x.Task).WithMany(t => t.Assignees).HasForeignKey(x => x.TaskId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmpNo);
            e.HasIndex(x => x.EmpNo).HasDatabaseName("ix_ta_emp");
        });

        b.Entity<DailyNote>(e =>
        {
            e.HasKey(x => x.WorkDate);
            e.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
        });

        b.Entity<DailyBreak>(e =>
        {
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
            e.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
            e.HasOne(x => x.Attendance).WithMany(a => a.Breaks)
                .HasForeignKey(x => new { x.EmpNo, x.WorkDate });
            e.HasIndex(x => new { x.EmpNo, x.WorkDate }).HasDatabaseName("ix_db_emp_date");
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_db_time", "start_time <> end_time");
                // 區間長度不超過 4 小時（結束早於或等於開始代表跨夜，加一天）
                t.HasCheckConstraint("ck_db_len",
                    "(CASE WHEN end_time <= start_time THEN interval '1 day' ELSE interval '0' END) + (end_time - start_time) <= interval '4 hours'");
            });
        });

        b.Entity<AuditLog>(e =>
        {
            e.Property(x => x.At).HasDefaultValueSql("now()");
            e.Property(x => x.Username).HasMaxLength(50);
            e.Property(x => x.TableName).HasMaxLength(50);
            e.Property(x => x.RecordKey).HasMaxLength(100);
            e.Property(x => x.Action).HasColumnType("char(1)");
            e.Property(x => x.Display).HasMaxLength(200);
            e.Property(x => x.Before).HasColumnType("jsonb");
            e.Property(x => x.After).HasColumnType("jsonb");
            e.HasIndex(x => x.At).HasDatabaseName("ix_audit_at");
            e.HasIndex(x => new { x.TableName, x.RecordKey }).HasDatabaseName("ix_audit_table_key");
            e.ToTable(t => t.HasCheckConstraint("ck_audit_action", "action IN ('C','U','D')"));
        });

        // 主檔被引用時一律禁止刪除（改用停用）；只有下面三種從屬資料跟著主資料一起刪除。
        var cascade = new[]
        {
            (typeof(CrewSegment), typeof(Crew)),
            (typeof(TaskItemEquipType), typeof(TaskItem)),
            (typeof(TaskAssignee), typeof(WorkTask))
        };
        foreach (var fk in b.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
        {
            var pair = (fk.DeclaringEntityType.ClrType, fk.PrincipalEntityType.ClrType);
            fk.DeleteBehavior = cascade.Contains(pair) ? DeleteBehavior.Cascade : DeleteBehavior.Restrict;
        }

        SeedData.Apply(b);
    }
}
