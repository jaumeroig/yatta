using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Yatta.Data.Migrations;

/// <inheritdoc />
public partial class _20261126183641_AddScheduleVisibleHours : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "ScheduleEndHour",
            table: "AppSettings",
            type: "INTEGER",
            nullable: false,
            defaultValue: 19);

        migrationBuilder.AddColumn<int>(
            name: "ScheduleStartHour",
            table: "AppSettings",
            type: "INTEGER",
            nullable: false,
            defaultValue: 7);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ScheduleEndHour",
            table: "AppSettings");

        migrationBuilder.DropColumn(
            name: "ScheduleStartHour",
            table: "AppSettings");
    }
}
