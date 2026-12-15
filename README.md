# Bicycle Racing

ASP.NET Core MVC website using .NET 10, Identity, EF Core, and SQL Server.

See [the security review](SECURITY.md) for existing attack protections, their limits, verified security gaps, and recommended fixes before public deployment.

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

`AccountController` handles form binding and validation, URL generation, views, JSON responses, and redirects. `AccountService` coordinates Identity registration, confirmation tokens and email delivery, login outcomes, and signup availability/password checks. Its request and result types live in `BicycleRacing.Services/Models`; Identity managers and user entities stay inside the service for these workflows.

The account page at `/Identity/Account/Manage` opens on your profile, with a banner, overlapping avatar, display name, handle, and bio. Edge rails below the navbar open Customization or Options. In either editor, a neighboring View profile rail reveals the saved profile while the opposite editor rail stays fixed. Switching editors moves the View profile rail across to the other side. The editor heading and section navigation stay fixed from the top; only the form content scrolls. Selected rail buttons fade out in place. An animated badge next to the heading shows red “unsaved” while any form in that editor has pending changes, then green “saved” after all changes are saved. Leaving an editor clears its saved badge; unsaved drafts remain. Password and two-factor authentication share the Security section. All three views retain their DOM elements, draft values, file selections, and scroll positions; reduced motion and section deep links are supported. Without JavaScript, the views appear in normal page flow.

Customization saves display name, bio (up to 160 characters), profile picture, and banner. PNG, JPEG, and WebP uploads are limited to 4 MB each, validated by their bytes, and stored in a separate `ProfileImages` table so authentication does not load image data. Images are served to the signed-in owner, and image rows are deleted with their account. Options contains username, phone, email, password, two-factor authentication, and personal data, with grey and navy navigation. Username edits use the same handle rules as signup; display names are optional, non-unique, and allow up to 80 printable ASCII characters. Apply the `AddUserDisplayName` and `AddProfileDetailsAndImages` migrations when updating an existing database.

To add account sections, extend `_CustomizationPanel.cshtml` or `_OptionsPanel.cshtml` and the corresponding sidebar navigation. `_ProfilePanel.cshtml` renders the profile. Keep form input models and POST handlers in `AccountSettingsInputModels.cs` and `Manage/Index.cshtml.cs`; `account-forms.js` handles validation and background saves, including multipart uploads. The reveal is isolated in `account-workspace.css` and `account-workspace.js`; `account-profile.js` handles image previews and updates the saved profile after a successful save.

## Account deletion

Apply the `AccountDeletionAndUniqueEmail` migration before running the updated app. It requires unique non-null normalized emails and stops if duplicates already exist. Once a score has been anonymized, rolling back to a required account link is blocked.

Use `UserManager<User>.DeleteAsync` for account deletion. The Identity store removes friendships and sole-organizer drafts in the same transaction as the account. Published races and shared drafts survive. Scores keep their time and placement and appear as **deleted user**.

Each owned club passes to the earliest remaining member by `JoinedAt`, with ordinal user ID breaking ties. If nobody remains, the store unlinks surviving races and deletes the club and its chat history.

## Race drafts

Choose **Organize a race** on the home page or open `/Race/Edit` while signed in. Enter a name, category, start date/time, and optional end date/time. Times are entered and displayed in UTC; the end must be on or after the start. An optional banner accepts PNG, JPEG, or WebP files up to 4 MB, with a local preview before upload. Four optional text boxes (up to 4,000 characters each) describe **What?**, **Who?**, **Where?**, and **When?**, with prompts shown as placeholders. Creating a draft assigns the signed-in user as an organizer and redirects to its preview at `/Race/{id}`. Drafts and their banners are only accessible to their organizers. Apply the `AddRaceBannerAndDescriptions` migration when updating an existing database.

Organizers can open **Edit** on the left of the race preview. It uses the same sliding reveal and save indicator as the profile editor. Saving updates the preview in place, and **Preview** lets you return while keeping any unsaved edits in the form. Leave the banner field empty to keep the current image.

The race preview follows the profile layout: a wide banner, a prominent title, and larger category/status badges directly below it. The content sits slightly left to make room for a large question wheel extending beyond the right edge. Selecting a question rotates its button to the vertical center of the viewport and enlarges it; questions loop off one edge and reappear at the other. The four descriptions switch with the selection, with dates also shown in When. The wheel supports arrow keys, Home, End, resizing, and reduced motion; without JavaScript all four sections remain readable. Existing drafts use a default banner and empty-section messages until descriptions are provided. Banner bytes live in a separate `RaceBanners` table and are deleted with their race. Profile and race uploads share `ImageUploadReader` for file-size and format checks.

`RaceController` handles form validation, uploads, and HTTP responses. `RaceService` owns draft creation, organizer edits, viewer-filtered previews, banner retrieval, and the home-page draft query. Its request and response records live in `BicycleRacing.Services/Models`; database entities stay inside the service, while `RacePreviewViewModel` supplies display formatting and URLs. Extend `RaceInputModel` and `Views/Race/_RaceFields.cshtml` to add form fields; `_RaceDescriptions.cshtml`, `race-page.css`, and `race-page.js` keep preview content, styling, and tab behavior separate. The race and profile workspaces share `_WorkspaceRail.cshtml`, `workspace-controls.css`, and `account-forms.js`. Future skill-level or featured badges can go in the existing `.race-tags` row. The temporary home-page list is isolated in `DraftRacesViewComponent` and `Views/Shared/Components/DraftRaces/Default.cshtml`. Remove the `Component.InvokeAsync("DraftRaces")` line from `Views/Home/Index.cshtml` to remove that placeholder.

## Clubs test pages

From the repository root, load the sample data into the development database.

```powershell
dotnet run --project BicycleRacing.Api --launch-profile https -- --seed-clubs
```

Start the app normally and open **Clubs** in the nav or visit [the Clubs directory](https://localhost:7166/Clubs/Browse). The seed command applies pending migrations and can be run again without duplicating the sample records.

| Account | Email | What to try |
| --- | --- | --- |
| Organizer | `club-organizer@example.test` | Publish **Demo Road Draft** or enter results for **Demo Road Awaiting Results**. |
| Rider | `club-rider@example.test` | Join and leave **Demo Gravel Club**, add a friend from the road roster, register for **Demo Road Open**, or send a chat message. |

Both sample accounts use `ClubDemo!2026`. Both can open **Demo Road Results** to see completed standings. Use separate browser sessions to watch chat updates between the two accounts.

## Development commands

```powershell
dotnet test BicycleRacing.slnx
dotnet ef migrations add MigrationName --project BicycleRacing.Database --startup-project BicycleRacing.Api --output-dir Migrations
```
