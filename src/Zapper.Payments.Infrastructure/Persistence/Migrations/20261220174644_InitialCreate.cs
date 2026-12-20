using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zapper.Payments.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261220174644_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateSequence(
            name: "order_number_seq");

        migrationBuilder.CreateTable(
            name: "acme_interactions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                payment_id = table.Column<Guid>(type: "uuid", nullable: true),
                direction = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                operation = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                our_message_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                acme_message_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                http_status = table.Column<int>(type: "integer", nullable: true),
                duration_ms = table.Column<long>(type: "bigint", nullable: true),
                request_body = table.Column<string>(type: "jsonb", nullable: false),
                response_body = table.Column<string>(type: "jsonb", nullable: true),
                error = table.Column<string>(type: "text", nullable: true),
                occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_acme_interactions", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "inbox_messages",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                dedupe_key = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                raw_body = table.Column<string>(type: "text", nullable: false),
                received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                attempts = table.Column<int>(type: "integer", nullable: false),
                processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_error = table.Column<string>(type: "text", nullable: true),
                trace_parent = table.Column<string>(type: "character varying(55)", maxLength: 55, nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_inbox_messages", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "stored_cards",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                customer_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                token = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stored_cards", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "sub_merchants",
            columns: table => new
            {
                id = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                trading_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                city = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                region = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                country = table.Column<string>(type: "character(2)", fixedLength: true, maxLength: 2, nullable: false),
                merchant_category_code = table.Column<string>(type: "character(4)", fixedLength: true, maxLength: 4, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_sub_merchants", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "payments",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                app_payment_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                request_hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                customer_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                sub_merchant_id = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                amount = table.Column<long>(type: "bigint", nullable: false),
                currency_code = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false, defaultValue: "ZAR"),
                transaction_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                order_number = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                authorised_amount = table.Column<long>(type: "bigint", nullable: true),
                refunded_amount = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                response_source = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                response_code = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                response_description = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                client_message = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                auth_code = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: true),
                recon_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                acme_transaction_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_payments", x => x.id);
                table.ForeignKey(
                    name: "fk_payments_sub_merchants_sub_merchant_id",
                    column: x => x.sub_merchant_id,
                    principalTable: "sub_merchants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "outbox_messages",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                payment_id = table.Column<Guid>(type: "uuid", nullable: false),
                type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                payload = table.Column<string>(type: "jsonb", nullable: false),
                trace_parent = table.Column<string>(type: "character varying(55)", maxLength: 55, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                available_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                attempts = table.Column<int>(type: "integer", nullable: false),
                locked_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                locked_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_error = table.Column<string>(type: "text", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_outbox_messages", x => x.id);
                table.ForeignKey(
                    name: "fk_outbox_messages_payments_payment_id",
                    column: x => x.payment_id,
                    principalTable: "payments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "payment_events",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                payment_id = table.Column<Guid>(type: "uuid", nullable: false),
                event_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                source_event_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                amount = table.Column<long>(type: "bigint", nullable: true),
                response_code = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_payment_events", x => x.id);
                table.ForeignKey(
                    name: "fk_payment_events_payments_payment_id",
                    column: x => x.payment_id,
                    principalTable: "payments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_acme_interactions_payment_id_occurred_at",
            table: "acme_interactions",
            columns: new[] { "payment_id", "occurred_at" });

        migrationBuilder.CreateIndex(
            name: "ix_inbox_messages_source_dedupe_key",
            table: "inbox_messages",
            columns: new[] { "source", "dedupe_key" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_outbox_messages_available_at",
            table: "outbox_messages",
            column: "available_at",
            filter: "processed_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_outbox_messages_payment_id",
            table: "outbox_messages",
            column: "payment_id");

        migrationBuilder.CreateIndex(
            name: "ix_payment_events_payment_id_source_event_key",
            table: "payment_events",
            columns: new[] { "payment_id", "source_event_key" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_payments_app_payment_id",
            table: "payments",
            column: "app_payment_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_payments_order_number",
            table: "payments",
            column: "order_number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_payments_status",
            table: "payments",
            column: "status");

        migrationBuilder.CreateIndex(
            name: "ix_payments_sub_merchant_id_created_at",
            table: "payments",
            columns: new[] { "sub_merchant_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_payments_transaction_id",
            table: "payments",
            column: "transaction_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_stored_cards_customer_id",
            table: "stored_cards",
            column: "customer_id",
            unique: true,
            filter: "is_active = true");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "acme_interactions");

        migrationBuilder.DropTable(
            name: "inbox_messages");

        migrationBuilder.DropTable(
            name: "outbox_messages");

        migrationBuilder.DropTable(
            name: "payment_events");

        migrationBuilder.DropTable(
            name: "stored_cards");

        migrationBuilder.DropTable(
            name: "payments");

        migrationBuilder.DropTable(
            name: "sub_merchants");

        migrationBuilder.DropSequence(
            name: "order_number_seq");
    }
}
