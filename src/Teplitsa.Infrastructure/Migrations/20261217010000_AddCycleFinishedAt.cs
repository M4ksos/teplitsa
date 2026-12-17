using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Teplitsa.Infrastructure.Migrations;

public partial class AddCycleFinishedAt : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<DateTime>(name: "FinishedAt", table: "GrowthCycles", type: "TEXT", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "FinishedAt", table: "GrowthCycles");
}
