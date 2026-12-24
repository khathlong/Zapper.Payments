using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zapper.Payments.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261221162956_AddDispatchAndReconcileFields : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameColumn(
            name: "submitted_at",
            table: "payments",
            newName: "last_sent_at");

        migrationBuilder.AddColumn<int>(
            name: "reconcile_attempts",
            table: "payments",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "claim_count",
            table: "outbox_messages",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "first_sent_at",
            table: "outbox_messages",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_payments_last_sent_at",
            table: "payments",
            column: "last_sent_at",
            filter: "status = 'Submitted'");

        migrationBuilder.CreateIndex(
            name: "ix_payments_next_reconcile_at",
            table: "payments",
            column: "next_reconcile_at",
            filter: "status = 'Unknown' OR authorised_amount IS NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_payments_last_sent_at",
            table: "payments");

        migrationBuilder.DropIndex(
            name: "ix_payments_next_reconcile_at",
            table: "payments");

        migrationBuilder.DropColumn(
            name: "reconcile_attempts",
            table: "payments");

        migrationBuilder.DropColumn(
            name: "claim_count",
            table: "outbox_messages");

        migrationBuilder.DropColumn(
            name: "first_sent_at",
            table: "outbox_messages");

        migrationBuilder.RenameColumn(
            name: "last_sent_at",
            table: "payments",
            newName: "submitted_at");
    }
}
