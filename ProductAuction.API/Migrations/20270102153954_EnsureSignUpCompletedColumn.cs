using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProductAuction.API.Migrations
{
    /// <inheritdoc />
    public partial class EnsureSignUpCompletedColumn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF COL_LENGTH('dbo.UserProfiles', 'SignUpCompleted') IS NULL
BEGIN
    ALTER TABLE dbo.UserProfiles
    ADD SignUpCompleted BIT NOT NULL CONSTRAINT DF_UserProfiles_SignUpCompleted DEFAULT (0);
    EXEC('UPDATE dbo.UserProfiles SET SignUpCompleted = 1');
END
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Intentionally left empty so rolling back does not drop SignUpCompleted
            // on databases (e.g., Office DB) where the column existed prior to this migration.
        }
    }
}
