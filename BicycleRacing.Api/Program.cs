using BicycleRacing.Api.Development;
using BicycleRacing.Database;
using BicycleRacing.Database.Entities;
using BicycleRacing.Services;

const string seedClubsArgument = "--seed-clubs";
var seedClubs = args.Contains(seedClubsArgument) || args.Contains("--seed-races");
var builder = WebApplication.CreateBuilder(seedClubs ? args.Where(arg => arg != seedClubsArgument && arg != "--seed-races").ToArray() : args);

// Add services to the container.
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
builder.Services.AddBicycleRacingDatabase(connectionString);
builder.Services.AddScoped<FriendshipService>();
builder.Services.AddScoped<ClubService>();
builder.Services.AddScoped<ClubChatService>();
builder.Services.AddScoped<ProfileImageService>();
builder.Services.AddScoped<RaceService>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.Services.AddDefaultIdentity<User>(options =>
    {
        options.SignIn.RequireConfirmedAccount = true;
        options.User.RequireUniqueEmail = true;
    })
    .AddUserStore<ApplicationUserStore>()
    .AddEntityFrameworkStores<ApplicationDbContext>();
builder.Services.ConfigureApplicationCookie(options => options.LoginPath = "/enter-account");
builder.Services.AddControllersWithViews();

var app = builder.Build();

if (seedClubs)
{
    if (!app.Environment.IsDevelopment())
        throw new InvalidOperationException("The Clubs seed command requires the Development environment.");

    await ClubDevelopmentSeed.SeedAsync(app.Services);
    return;
}

if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapControllers();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapRazorPages()
   .WithStaticAssets();

app.Run();

public partial class Program { }
