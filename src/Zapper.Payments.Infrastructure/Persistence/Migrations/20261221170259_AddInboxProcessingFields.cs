using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zapper.Payments.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261221170259_AddInboxProcessingFields : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameColumn(
            name: "attempts",
            table: "inbox_messages",
            newName: "not_found_attempts");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "available_at",
            table: "inbox_messages",
            type: "timestamp with time zone",
            nullable: false,
            defaultValueSql: "now()");

        migrationBuilder.AddColumn<string>(
            name: "body_encoding",
            table: "inbox_messages",
            type: "character varying(10)",
            maxLength: 10,
            nullable: false,
            defaultValue: "utf8");

        migrationBuilder.AddColumn<int>(
            name: "failure_count",
            table: "inbox_messages",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "locked_by",
            table: "inbox_messages",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "locked_until",
            table: "inbox_messages",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "parked_reason",
            table: "inbox_messages",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_inbox_messages_available_at",
            table: "inbox_messages",
            column: "available_at",
            filter: "status = 'Pending'");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_inbox_messages_available_at",
            table: "inbox_messages");

        migrationBuilder.DropColumn(
            name: "available_at",
            table: "inbox_messages");

        migrationBuilder.DropColumn(
            name: "body_encoding",
            table: "inbox_messages");

        migrationBuilder.DropColumn(
            name: "failure_count",
            table: "inbox_messages");

        migrationBuilder.DropColumn(
            name: "locked_by",
            table: "inbox_messages");

        migrationBuilder.DropColumn(
            name: "locked_until",
            table: "inbox_messages");

        migrationBuilder.DropColumn(
            name: "parked_reason",
            table: "inbox_messages");

        migrationBuilder.RenameColumn(
            name: "not_found_attempts",
            table: "inbox_messages",
            newName: "attempts");
    }
}
