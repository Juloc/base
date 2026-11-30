# Third-party code

What runs in an app besides our own code and Microsoft's .NET and ASP.NET Core (MIT):

| What | Used for | Licence |
|---|---|---|
| Npgsql | the PostgreSQL driver | PostgreSQL License |
| Konscious.Security.Cryptography.Argon2 | the password hash (Argon2id) | MIT |
| Microsoft.IdentityModel.JsonWebTokens (with Microsoft.IdentityModel.Tokens, Logging, Abstractions) | checks the signed tokens of the hub (sign-in through the hub) | MIT |

In the browser there is no third-party code at all: no framework, no library, no font, nothing from another server.

The icons (`src/Base.Ui/Icons/icons.svg`, drawn once from the `ui/icons.js` of 0.x) are own drawings, taken from JulOS and extended in the same style. The older everyday ones (folder, cloud, globe, shield ...)
follow the style of the Feather set by Cole Bemis (MIT License); where they match it, its MIT licence applies.
The brand logos (the `brand-*` symbols of the icon file: WhatsApp, Instagram, GitHub, since 0.5.1) are the paths of Simple Icons 16.39.0 (CC0 1.0); the marks
are trademarks of their owners (Meta Platforms; GitHub Inc.) and are shown only to link to their service.

The QR code generator (`src/Base.Ui/Qr.cs`, a port of the `qr.js` of 0.x) and the sign-in code under `src/Base.Accounts` were taken from JulOS (same owner, MIT).

Tests only: xunit.v3 (Apache-2.0), Microsoft.AspNetCore.Mvc.Testing (MIT).
