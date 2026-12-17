using BTCPayServer.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BTCPayServer.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261217140717_CapPlanMonthlyRevenue")]
public class CapPlanMonthlyRevenue : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Plans with revenue outside the decimal range can't be loaded to recompute their stats.
        migrationBuilder.Sql("""
            UPDATE subs_plans
            SET monthly_revenue = LEAST(ROUND(monthly_revenue, 8), 18446744073709551615);
            """);
    }
}
