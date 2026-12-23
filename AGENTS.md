# Dependency naming

- Name service instances after the full service type in camelCase, including the `Service` suffix. Use `clubService`, `clubChatService`, `raceService`, `accountService`, `friendshipService`, and `profileImageService`. Avoid shorthand such as `clubs`, `chat`, `accService`, or `service`.
- Apply the same rule to managers, stores, providers, database contexts, and similar dependencies. Use `userManager` for `UserManager<User>`, `applicationDbContext` for `ApplicationDbContext`, and `emailSender` for `IEmailSender`. Drop the interface prefix and keep the identifying type name.
- Follow this convention for constructor parameters, fields, locals, and injected properties. Keep PascalCase for Razor injected properties, such as `ProfileImageService`. Reserve plural names like `clubs` and `users` for collections.
