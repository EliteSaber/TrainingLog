using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingLog.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddInheritance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ParentPlanId",
                table: "TrainingPlans",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ParentExerciseId",
                table: "Exercises",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TrainingPlans_ParentPlanId",
                table: "TrainingPlans",
                column: "ParentPlanId");

            migrationBuilder.CreateIndex(
                name: "IX_Exercises_ParentExerciseId",
                table: "Exercises",
                column: "ParentExerciseId");

            migrationBuilder.AddForeignKey(
                name: "FK_Exercises_Exercises_ParentExerciseId",
                table: "Exercises",
                column: "ParentExerciseId",
                principalTable: "Exercises",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_TrainingPlans_TrainingPlans_ParentPlanId",
                table: "TrainingPlans",
                column: "ParentPlanId",
                principalTable: "TrainingPlans",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Exercises_Exercises_ParentExerciseId",
                table: "Exercises");

            migrationBuilder.DropForeignKey(
                name: "FK_TrainingPlans_TrainingPlans_ParentPlanId",
                table: "TrainingPlans");

            migrationBuilder.DropIndex(
                name: "IX_TrainingPlans_ParentPlanId",
                table: "TrainingPlans");

            migrationBuilder.DropIndex(
                name: "IX_Exercises_ParentExerciseId",
                table: "Exercises");

            migrationBuilder.DropColumn(
                name: "ParentPlanId",
                table: "TrainingPlans");

            migrationBuilder.DropColumn(
                name: "ParentExerciseId",
                table: "Exercises");
        }
    }
}
