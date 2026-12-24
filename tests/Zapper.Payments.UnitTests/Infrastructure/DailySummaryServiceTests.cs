using Zapper.Payments.Infrastructure.Services.Reporting;

namespace Zapper.Payments.UnitTests.Infrastructure;

[TestFixture]
public sealed class DailySummaryServiceTests
{
    [Test, Property("Req", "REQ-31")]
    public void ToParameterisedSql_PsqlVariable_BecomesAParameterEverywhere()
    {
        var sql = DailySummaryService.ToParameterisedSql("SELECT (:'report_date')::date, :'report_date';");

        Assert.That(sql, Is.EqualTo("SELECT (@report_date)::date, @report_date;"));
    }

    [Test, Property("Req", "REQ-31")]
    public void Query_EmbeddedFile_HasNoPsqlVariableLeft()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(DailySummaryService.Query, Does.Contain("@report_date"));
            Assert.That(DailySummaryService.Query, Does.Not.Contain(":'"));
        }
    }
}
