using BTCPayServer.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BTCPayServer.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261216065414_BoltcardReprogramming")]
public class BoltcardReprogramming : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE boltcards ADD COLUMN can_reprogram boolean NOT NULL DEFAULT false");
    }
}
