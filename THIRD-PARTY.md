# Third-party code

What runs in an app besides our own code and Microsoft's .NET and ASP.NET Core (MIT):

| What | Used for | Licence |
|---|---|---|
| Npgsql | the PostgreSQL driver | PostgreSQL License |
| Konscious.Security.Cryptography.Argon2 | the password hash (Argon2id) | MIT |
| Microsoft.IdentityModel.JsonWebTokens (with Microsoft.IdentityModel.Tokens, Logging, Abstractions) | checks the signed tokens of the hub (sign-in through the hub) | MIT |

In the browser there is no third-party code at all: no framework, no library, nothing from another server. The only third-party files are the two fonts below; the app serves them itself.

## Fonts

Both are variable fonts in the woff2 format, taken unchanged from their official sources, licensed under the SIL Open Font License 1.1 (the licence texts lie beside the files in `src/Base.Ui/Theme/fonts/`).
They are used under the OFL as part of the program; they are not sold by themselves.

| Font | Used for | File | Source | Copyright |
|---|---|---|---|---|
| Inter 4.1 (variable, upright, weights 100 to 900) | text | `Theme/fonts/InterVariable.woff2` (352 KB) | `web/InterVariable.woff2` in `Inter-4.1.zip` of the release v4.1 of github.com/rsms/inter | Copyright (c) 2016 The Inter Project Authors (https://github.com/rsms/inter); licence `Theme/fonts/Inter-OFL.txt` |
| Space Grotesk (variable, upright, weights 300 to 700) | headings | `Theme/fonts/SpaceGrotesk-Variable.woff2` (49 KB) | `fonts/woff2/SpaceGrotesk[wght].woff2` of github.com/floriankarsten/space-grotesk | Copyright 2020 The Space Grotesk Project Authors (https://github.com/floriankarsten/space-grotesk); licence `Theme/fonts/SpaceGrotesk-OFL.txt` |

The icons (`src/Base.Ui/Icons/icons.svg`, drawn once from the `ui/icons.js` of 0.x) are own drawings, taken from JulOS and extended in the same style. The older everyday ones (folder, cloud, globe, shield ...)
follow the style of the Feather set by Cole Bemis (MIT License); where they match it, its MIT licence applies.
The brand logos (the `brand-*` symbols of the icon file: WhatsApp, Instagram, GitHub, since 0.5.1) are the paths of Simple Icons 16.39.0 (CC0 1.0); the marks
are trademarks of their owners (Meta Platforms; GitHub Inc.) and are shown only to link to their service.

The QR code generator (`src/Base.Ui/Qr.cs`, a port of the `qr.js` of 0.x) and the sign-in code under `src/Base.Accounts` were taken from JulOS (same owner, MIT).

Tests only: xunit.v3 (Apache-2.0), Microsoft.AspNetCore.Mvc.Testing (MIT).
