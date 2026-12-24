using System.Net;
using System.Text.RegularExpressions;
using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using BicycleRacing.Database.Enums;
using BicycleRacing.Services;
using BicycleRacing.Services.Models.Enums;
using BicycleRacing.Services.Models.Requests;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BicycleRacing.Tests;

public partial class EnterAccountTests
{
    [Fact]
    public async Task RaceSearchPagesKeepAllFiltersAndTheFormStartsANewSearchOnPageOne()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        using var scope = app.Services.CreateScope();
        var applicationDbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var start = DateTimeOffset.UtcNow.AddDays(1);
        for (var i = 1; i <= 3; i++)
        {
            applicationDbContext.Races.Add(new Race
            {
                Name = $"Spring & Fall {i}", Status = RaceStatus.Published,
                Category = i == 2 ? RaceCategory.Gravel : RaceCategory.Road, StartDate = start.AddDays(i)
            });
        }
        await applicationDbContext.SaveChangesAsync();

        var url = new Uri(client.BaseAddress!, "/Races/Search?search=Spring+%26+Fall&orderBy=hostingDate" +
            "&type=1&type=3&difficulty=2&difficulty=4&joinable=true&upcoming=false&pageSize=2&page=1");
        var first = await client.GetStringAsync(url);
        Assert.Contains("1–2 of 3", first);
        Assert.Contains("Spring &amp; Fall 1", first);
        Assert.Contains("Spring &amp; Fall 2", first);
        Assert.DoesNotContain("Spring &amp; Fall 3", first);
        Assert.DoesNotContain("rel=\"prev\"", first);

        var next = WebUtility.HtmlDecode(Regex.Match(first, "rel=\"next\" href=\"([^\"]+)\"").Groups[1].Value);
        var nextUrl = new Uri(url, next);
        var query = QueryHelpers.ParseQuery(nextUrl.Query);
        Assert.Equal("2", query["page"].ToString());
        foreach (var (key, values) in QueryHelpers.ParseQuery(url.Query))
            if (key != "page") Assert.Equal(values, query[key]);

        var second = await client.GetStringAsync(nextUrl);
        Assert.Contains("3–3 of 3", second);
        Assert.Contains("Spring &amp; Fall 3", second);
        Assert.DoesNotContain("Spring &amp; Fall 1", second);
        Assert.Contains("rel=\"prev\"", second);
        Assert.DoesNotContain("rel=\"next\"", second);
        Assert.Contains("name=\"page\" value=\"1\"", second);
        Assert.Matches("name=\"pageSize\"[^>]*value=\"2\"", second);

        client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");
        var empty = await client.GetStringAsync("/Races/Search?search=Unmatched&pageSize=2");
        Assert.Contains("No races match", empty);
        Assert.DoesNotContain("<form", empty);
        Assert.DoesNotContain("class=\"pagination", empty);
    }

    [Fact]
    public async Task RaceSearchFiltersAvailabilityAndOrdersTiesBeforeTakingAPage()
    {
        using var app = new AccountApplication();
        using var client = app.CreateAccountClient();
        using var scope = app.Services.CreateScope();
        var applicationDbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var raceClock = new RaceClock(DateTimeOffset.UtcNow);
        var raceService = new RaceService(applicationDbContext, raceClock);
        var rider = new User { Id = "rider" };
        Race NewRace(string name) => new() { Name = name, StartDate = raceClock.Now.AddDays(1), Status = RaceStatus.Published };
        var closed = NewRace("Closed");
        closed.RegistrationEndsUtc = raceClock.Now.UtcDateTime;
        var started = NewRace("Started");
        started.StartDate = raceClock.Now;
        var full = NewRace("Full");
        full.Capacity = 1;
        full.Registrations.Add(new RaceRegistration { User = rider, Status = RegistrationStatus.Confirmed });
        var popular = NewRace("Popular");
        popular.Registrations.Add(new RaceRegistration { User = rider, Status = RegistrationStatus.Confirmed });
        var first = NewRace("First");
        var second = NewRace("Second");
        applicationDbContext.AddRange(closed, started, full, first, second, popular);
        await applicationDbContext.SaveChangesAsync();

        var request = new RaceSearchRequest { Joinable = true, PageSize = 2, OrderBy = RaceSortOrder.ParticipantCount };
        var guest = await raceService.FilterRaceSearchAsync(request, null);
        Assert.Equal(3, guest.TotalCount);
        Assert.Equal(2, guest.TotalPages);
        Assert.Equal(new[] { "Popular", "First" }, guest.Items.Select(race => race.Name));
        var last = await raceService.FilterRaceSearchAsync(request with { Page = int.MaxValue }, null);
        Assert.Equal(2, last.Page);
        Assert.Equal("Second", Assert.Single(last.Items).Name);

        var registered = await raceService.FilterRaceSearchAsync(request with { Page = 2 }, rider.Id);
        Assert.Equal(1, registered.Page);
        Assert.Equal(new[] { "First", "Second" }, registered.Items.Select(race => race.Name));
        var upcoming = await raceService.FilterRaceSearchAsync(new() { Page = -2, PageSize = 0 }, null);
        Assert.Equal(1, upcoming.Page);
        Assert.Equal(RaceSearchRequest.DefaultPageSize, upcoming.PageSize);
        Assert.Equal(5, upcoming.TotalCount);
        Assert.Equal(popular.Id, upcoming.Items.First().Id);
        var all = await raceService.FilterRaceSearchAsync(new() { Upcoming = false, PageSize = int.MaxValue }, null);
        Assert.Equal(RaceSearchRequest.MaxPageSize, all.PageSize);
        Assert.Equal(6, all.TotalCount);
    }
}
