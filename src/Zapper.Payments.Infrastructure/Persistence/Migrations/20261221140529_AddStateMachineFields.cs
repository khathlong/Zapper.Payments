using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zapper.Payments.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261221140529_AddStateMachineFields : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "response_description",
            table: "payments");

        migrationBuilder.AddColumn<string>(
            name: "attention_reasons",
            table: "payments",
            type: "character varying(500)",
            maxLength: 500,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "next_reconcile_at",
            table: "payments",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "outcome_at",
            table: "payments",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "requires_attention",
            table: "payments",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "retryable",
            table: "payments",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<long>(
            name: "reversed_amount",
            table: "payments",
            type: "bigint",
            nullable: false,
            defaultValue: 0L);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "acme_transaction_at",
            table: "payment_events",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "auth_code",
            table: "payment_events",
            type: "character varying(6)",
            maxLength: 6,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "authorised_amount",
            table: "payment_events",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "client_message",
            table: "payment_events",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "reason",
            table: "payment_events",
            type: "character varying(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "recon_id",
            table: "payment_events",
            type: "character varying(50)",
            maxLength: 50,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "response_source",
            table: "payment_events",
            type: "character varying(50)",
            maxLength: 50,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_payment_events_event_type_occurred_at",
            table: "payment_events",
            columns: new[] { "event_type", "occurred_at" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_payment_events_event_type_occurred_at",
            table: "payment_events");

        migrationBuilder.DropColumn(
            name: "attention_reasons",
            table: "payments");

        migrationBuilder.DropColumn(
            name: "next_reconcile_at",
            table: "payments");

        migrationBuilder.DropColumn(
            name: "outcome_at",
            table: "payments");

        migrationBuilder.DropColumn(
            name: "requires_attention",
            table: "payments");

        migrationBuilder.DropColumn(
            name: "retryable",
            table: "payments");

        migrationBuilder.DropColumn(
            name: "reversed_amount",
            table: "payments");

        migrationBuilder.DropColumn(
            name: "acme_transaction_at",
            table: "payment_events");

        migrationBuilder.DropColumn(
            name: "auth_code",
            table: "payment_events");

        migrationBuilder.DropColumn(
            name: "authorised_amount",
            table: "payment_events");

        migrationBuilder.DropColumn(
            name: "client_message",
            table: "payment_events");

        migrationBuilder.DropColumn(
            name: "reason",
            table: "payment_events");

        migrationBuilder.DropColumn(
            name: "recon_id",
            table: "payment_events");

        migrationBuilder.DropColumn(
            name: "response_source",
            table: "payment_events");

        migrationBuilder.AddColumn<string>(
            name: "response_description",
            table: "payments",
            type: "character varying(50)",
            maxLength: 50,
            nullable: true);
    }
}
