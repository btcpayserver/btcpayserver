using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BTCPayServer.Data.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261203131321_RemovePayjoin")]
    public partial class RemovePayjoin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PayjoinLocks");

            migrationBuilder.DropTable(
                name: "PlannedTransactions");
        }
    }
}
