using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Schedule.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class SuperAdmin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_super_admin",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // 原本就有的帳號：最早建立的那組（第一組管理員）設成超級管理者
            migrationBuilder.Sql("UPDATE users SET is_super_admin = true WHERE username = (SELECT username FROM users ORDER BY created_at LIMIT 1);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "is_super_admin",
                table: "users");
        }
    }
}
