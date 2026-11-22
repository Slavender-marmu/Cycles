# Bicycle Racing

ASP.NET Core MVC website using .NET 10, Identity, EF Core, and SQL Server.

## Project map

| Project | Where to look |
| --- | --- |
| `BicycleRacing.Api` | `Program.cs` for startup; `Controllers`, `Views`, and `Areas/Identity` for pages and accounts; `wwwroot` for static assets. |
| `BicycleRacing.Database` | `Entities` and `Enums` for models; `ApplicationDbContext.cs` for relationships; `Migrations` for schema changes. |
| `BicycleRacing.Services` | Business logic |
| `BicycleRacing.Tests` | Account flow and database relationship tests using SQLite. |

## Start locally

Requires the **.NET 10 SDK** and **SQL Server** (Windows LocalDB by default). Run commands from the repository root.

The connection is configured in `BicycleRacing.Api/appsettings.json`. To use another SQL Server instance:

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<your SQL Server connection string>" --project BicycleRacing.Api
```

First-time setup:

```powershell
dotnet restore BicycleRacing.slnx
dotnet tool install --global dotnet-ef --version 10.0.12
dotnet dev-certs https --trust
dotnet ef database update --project BicycleRacing.Database --startup-project BicycleRacing.Api
```

If `dotnet-ef` is already installed, ensure it uses version 10.x. Apply `database update` again after pulling new migrations.

Start the website:

```powershell
dotnet run --project BicycleRacing.Api --launch-profile https
```

Keep the terminal running and open [https://localhost:7166/enter-account](https://localhost:7166/enter-account) to register or log in. Signup requires a unique username (1–32 ASCII letters, digits, or underscores) and email address. Confirming the email signs you in automatically; login continues to use your email address. Without an email sender, the development confirmation page provides a confirmation link. Stop the app with Ctrl+C before starting another instance.

The account page at `/Identity/Account/Manage` opens on your profile, with a banner, overlapping avatar, display name, handle, and bio. Full-height edge rails open Customization or Options. In either editor, a neighboring View profile rail reveals the saved profile while the opposite editor rail stays fixed. Switching editors moves the View profile rail across to the other side. All three views retain their DOM elements, draft values, file selections, and scroll positions; reduced motion and section deep links are supported. Without JavaScript, the views appear in normal page flow.

Customization saves display name, bio (up to 160 characters), profile picture, and banner. PNG, JPEG, and WebP uploads are limited to 4 MB each, validated by their bytes, and stored in a separate `ProfileImages` table so authentication does not load image data. Images are served to the signed-in owner, and image rows are deleted with their account. Options contains username, phone, email, password, two-factor authentication, and personal data, with grey and navy navigation. Username edits use the same handle rules as signup; display names are optional, non-unique, and allow up to 80 printable ASCII characters. Apply the `AddUserDisplayName` and `AddProfileDetailsAndImages` migrations when updating an existing database.

To add account sections, extend `_CustomizationPanel.cshtml` or `_OptionsPanel.cshtml` and the corresponding sidebar navigation. `_ProfilePanel.cshtml` renders the profile. Keep form input models and POST handlers in `AccountSettingsInputModels.cs` and `Manage/Index.cshtml.cs`; `account-forms.js` handles validation and background saves, including multipart uploads. The reveal is isolated in `account-workspace.css` and `account-workspace.js`; `account-profile.js` handles image previews and updates the saved profile after a successful save.

## Development commands

```powershell
dotnet test BicycleRacing.slnx
dotnet ef migrations add MigrationName --project BicycleRacing.Database --startup-project BicycleRacing.Api --output-dir Migrations
```
