using System;
using BTCPayServer.Client.Models;
using BTCPayServer.Components.DateRangeSelector;
using BTCPayServer.Models.StoreReportsViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Newtonsoft.Json.Linq;
using Xunit;

namespace BTCPayServer.Tests;

[Trait("Fast", "Fast")]
public class ReportsTests
{
    [Theory]
    [InlineData("Europe/Kiev", 120, 180)]
    [InlineData("Europe/Kyiv", 120, 180)]
    [InlineData("Asia/Calcutta", 330, 330)]
    [InlineData("Asia/Kolkata", 330, 330)]
    [InlineData("UTC", 0, 0)]
    [InlineData("EST", -300, -240)]
    [InlineData("Not/AZone", 0, 0)]
    [InlineData("", 0, 0)]
    public void BrowserTimeZoneSurvivesReportRedirect(string timeZone, int winterOffset, int summerOffset)
    {
        var model = new StoreReportsViewModel
        {
            FilterCommand = $"set-timezone:{timeZone}",
            SearchTerm = "startdate:2026-01-15 00:00:00,enddate:2026-07-15 00:00:00",
            SearchText = "view:Invoices"
        };
        model.GetSearch();

        var request = new DefaultHttpContext().Request;
        request.Path = "/stores/test/reports";
        request.QueryString = QueryString.Create("FilterCommand", model.FilterCommand);
        var redirect = Assert.IsType<LocalRedirectResult>(model.Redirect(request));
        var query = QueryHelpers.ParseQuery(new Uri("https://example.com" + redirect.Url).Query);
        Assert.False(query.ContainsKey("FilterCommand"));

        var redirected = new StoreReportsViewModel
        {
            SearchTerm = query["SearchTerm"],
            SearchText = query["SearchText"]
        }.GetSearch();

        // Reports only prompts for the browser timezone when this filter is missing.
        Assert.NotNull(redirected.GetExplicitTimeZone());
        Assert.NotNull(TimeZones.TryGet(redirected.GetExplicitTimeZone()));
        Assert.Equal("Invoices", redirected.GetFilterString("view"));
        var range = redirected.GetDateRange();
        Assert.Equal(new DateTimeOffset(2026, 1, 15, 0, 0, 0, TimeSpan.FromMinutes(winterOffset)).ToUniversalTime(), range.StartDate);
        Assert.Equal(new DateTimeOffset(2026, 7, 15, 0, 0, 0, TimeSpan.FromMinutes(summerOffset)).ToUniversalTime(), range.EndDate);
    }

    [Theory]
    [InlineData("Not/AZone")]
    [InlineData("")]
    public void InvalidTimeZoneCommandPreservesExistingTimeZone(string timeZone)
    {
        var model = new StoreReportsViewModel
        {
            FilterCommand = $"set-timezone:{timeZone}",
            SearchTerm = "timezone:Europe/Paris,daterange:alltime"
        };

        var search = model.GetSearch();

        Assert.Equal("Europe/Paris", search.GetExplicitTimeZone());
        Assert.Equal("alltime", search.GetFilterString("daterange"));
        Assert.False(TimeZones.TryGet(timeZone, out _));
    }

    [Fact]
    public void ReportsWithoutTimeZoneStillRequestBrowserTimeZone()
    {
        Assert.Null(new StoreReportsViewModel().GetSearch().GetExplicitTimeZone());
    }

    [Fact]
    public void AllTimeFilterIsPreservedForReports()
    {
        var model = new StoreReportsViewModel
        {
            FilterCommand = "alltime",
            SearchTerm = "timezone:UTC"
        };

        var search = model.GetSearch();

        Assert.Equal("alltime", search.GetFilterString("daterange"));
    }

    [Fact]
    public void RollingDateRangeEndsNow()
    {
        var before = DateTimeOffset.UtcNow;
        var range = new SearchString("daterange:-24h,timezone:UTC").GetDateRange(TimeZoneInfo.Utc);
        var after = DateTimeOffset.UtcNow;

        Assert.NotNull(range.StartDate);
        Assert.InRange(range.EndDate!.Value, before, after);
    }

    [Fact]
    public void AllTimeDateRangeStartsAtUnixEpoch()
    {
        var before = DateTimeOffset.UtcNow;
        var range = new SearchString("daterange:alltime,timezone:UTC").GetDateRange(TimeZoneInfo.Utc);
        var after = DateTimeOffset.UtcNow;

        Assert.Equal(DateTimeOffset.UnixEpoch, range.StartDate);
        Assert.InRange(range.EndDate!.Value, before, after);
    }

    [Fact]
    public void DateRangeSelectorRecognizesAllTimeFilter()
    {
        var model = new DateRangeSelectorModel
        {
            Search = new SearchString("daterange:alltime,timezone:UTC"),
            CustomRangeTitle = "Custom range"
        };

        Assert.True(model.HasDateFilter);
        Assert.True(model.IsAllTime);
        Assert.False(model.HasCustomDateFilter);
    }

    [Fact]
    public void ReportBoundsAreSerializedAsUnixTimestamps()
    {
        var report = JObject.FromObject(new StoreReportResponse
        {
            From = DateTimeOffset.UnixEpoch,
            To = DateTimeOffset.UnixEpoch.AddMinutes(1)
        });

        Assert.Equal(0L, report["From"]?.Value<long>());
        Assert.Equal(60L, report["To"]?.Value<long>());
    }
}
