using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zapper.Payments.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261221143602_AddStoredCardToPayment : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "stored_card_id",
            table: "payments",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

        migrationBuilder.CreateIndex(
            name: "ix_payments_stored_card_id",
            table: "payments",
            column: "stored_card_id");

        migrationBuilder.AddForeignKey(
            name: "fk_payments_stored_cards_stored_card_id",
            table: "payments",
            column: "stored_card_id",
            principalTable: "stored_cards",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_payments_stored_cards_stored_card_id",
            table: "payments");

        migrationBuilder.DropIndex(
            name: "ix_payments_stored_card_id",
            table: "payments");

        migrationBuilder.DropColumn(
            name: "stored_card_id",
            table: "payments");
    }
}
