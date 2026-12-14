using System.Net;
using System.Text.RegularExpressions;
using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BicycleRacing.Tests;

public partial class EnterAccountTests
{
    [Fact]
    public async Task FriendsCanBeAddedWithoutAnyClubMembership()
    {
        using var app = new AccountApplication();
        using var rider = app.CreateAccountClient();
        using var anonymous = app.CreateAccountClient();
        var me = await CreateUserAsync(app, confirmed: true);
        Assert.Equal(HttpStatusCode.Redirect, (await SubmitAsync(rider, LoginFields())).StatusCode);

        using var scope = app.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var friend = new User { UserName = "another_rider" };
        database.Users.Add(friend);
        await database.SaveChangesAsync();

        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.PostAsync("/Friends", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await rider.PostAsync("/Friends",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["friendId"] = friend.Id }))).StatusCode);

        var form = await rider.GetStringAsync("/Race/Edit");
        var token = WebUtility.HtmlDecode(
            Regex.Match(form, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
        Assert.Equal(HttpStatusCode.BadRequest, await AddFriendAsync(me.Id));
        Assert.Equal(HttpStatusCode.NotFound, await AddFriendAsync("missing-user"));
        Assert.Equal(HttpStatusCode.NoContent, await AddFriendAsync(friend.Id));
        Assert.Equal(HttpStatusCode.NoContent, await AddFriendAsync(friend.Id));

        var users = await database.Users.AsNoTracking().Include(user => user.Friends).ToListAsync();
        Assert.Equal(friend.Id, Assert.Single(users.Single(user => user.Id == me.Id).Friends).Id);
        Assert.Equal(me.Id, Assert.Single(users.Single(user => user.Id == friend.Id).Friends).Id);

        async Task<HttpStatusCode> AddFriendAsync(string friendId)
        {
            using var response = await rider.PostAsync("/Friends",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["friendId"] = friendId
                }));
            return response.StatusCode;
        }
    }
}
