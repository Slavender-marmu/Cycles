# Dependency naming

- Name service instances after the full service type in camelCase, including the `Service` suffix. Use `clubService`, `clubChatService`, `raceService`, `accountService`, `friendshipService`, and `profileImageService`. Avoid shorthand such as `clubs`, `chat`, `accService`, or `service`.
- Apply the same rule to managers, stores, providers, database contexts, and similar dependencies. Use `userManager` for `UserManager<User>`, `applicationDbContext` for `ApplicationDbContext`, and `emailSender` for `IEmailSender`. Drop the interface prefix and keep the identifying type name.
- Follow this convention for constructor parameters, fields, locals, and injected properties. Keep PascalCase for Razor injected properties, such as `ProfileImageService`. Reserve plural names like `clubs` and `users` for collections.

# Service models

Keep service inputs in `BicycleRacing.Services/Models/Requests`, operation outcomes and result wrappers in `Models/Results`, and data transfer objects in `Models/Dtos`. Match namespaces to these folders and keep the three categories separate.

End each DTO type name with `Dto` and use the same name for its file, for example `ClubSummaryDto.cs`.

# API models

Under `BicycleRacing.Api/Models`, keep display models in `ViewModels`, form inputs in `InputModels`, validation rules in `Validation`, and UI enums in `Enums`. Match namespaces to folders and use one file per type.
