using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FitTrack.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkoutPhoto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PhotoFileName",
                table: "Workouts",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PhotoFileName",
                table: "Workouts");
        }
    }
}
