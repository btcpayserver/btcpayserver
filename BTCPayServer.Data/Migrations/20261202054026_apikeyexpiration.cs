using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BTCPayServer.Data.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261202054026_apikeyexpiration")]
    public partial class apikeyexpiration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "expires_at",
                table: "ApiKeys",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "idx_api_keys_expires_at",
                table: "ApiKeys",
                column: "expires_at",
                filter: "expires_at IS NOT NULL");
        }
    }
}
