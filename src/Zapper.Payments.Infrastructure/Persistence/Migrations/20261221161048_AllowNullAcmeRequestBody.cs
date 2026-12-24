using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zapper.Payments.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261221161048_AllowNullAcmeRequestBody : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "request_body",
            table: "acme_interactions",
            type: "jsonb",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "jsonb");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "request_body",
            table: "acme_interactions",
            type: "jsonb",
            nullable: false,
            defaultValue: "",
            oldClrType: typeof(string),
            oldType: "jsonb",
            oldNullable: true);
    }
}
