# Third-party code

What runs in an app besides our own code and Microsoft's .NET and ASP.NET Core (MIT):

| What | Used for | Licence |
|---|---|---|
| Npgsql | the PostgreSQL driver | PostgreSQL License |
| Konscious.Security.Cryptography.Argon2 | the password hash (Argon2id) | MIT |
| Microsoft.IdentityModel.JsonWebTokens (with Microsoft.IdentityModel.Tokens, Logging, Abstractions) | checks the signed tokens of the hub (sign-in through the hub) | MIT |
| NetVips (the .NET binding) and NetVips.Native (libvips with its codecs) | the thumbnails of pictures (FILE-06), only png, jpeg, gif and webp | NetVips MIT, libvips LGPL-2.1 (shared library, used unchanged) |
| RapidOcrNet (with its PP-OCRv5 models: text detection, text direction and Latin text recognition, about 14 MB, inside the package) and Clipper2 | reading text from pictures and scanned PDFs (OCR-01), only in an app that references `Base.Ocr` | RapidOcrNet Apache-2.0 (models Apache-2.0, from PaddleOCR through RapidOCR), Clipper2 BSL-1.0 |
| Microsoft.ML.OnnxRuntime | runs the models of RapidOcrNet (OCR-01), only with `Base.Ocr` | MIT |
| SkiaSharp and SkiaSharp.NativeAssets.Linux.NoDependencies | decodes, turns and scales the pictures to read (OCR-01), only with `Base.Ocr` | MIT |
| PdfPig | reads the text and the pictures of PDF files (OCR-01), only with `Base.Ocr` | Apache-2.0 |

The base itself ships no third-party code in the browser besides the fonts below, which the app serves itself. An app may vendor a browser library (decisions 420, 435, 450, 702); it must name it in its own `docs/THIRD-PARTY.md`, and the library carries its LICENSE and VERSION, checked at start. The page `/settings/licences` lists what an installation ships.

## Font

A variable font in the woff2 format, licensed under the SIL Open Font License 1.1 (the licence text lies beside the file in `src/Base.Ui/Kit/fonts/`). It is used under the OFL as part of the program; it is not sold by itself.

| Font | Used for | File | Source | Copyright |
|---|---|---|---|---|
| Inter Tight (variable, upright, weights 100 to 900) | text and headings | `Kit/fonts/InterTightVariable.woff2` (229 KB) | `ofl/intertight/InterTight[wght].ttf` of github.com/google/fonts (built from github.com/rsms/inter-gf-tight), packed to woff2 without any change to the glyphs or the axis (fontTools, brotli) | Copyright 2022 The Inter Project Authors (https://github.com/rsms/inter-tight); licence `Kit/fonts/InterTight-OFL.txt` |
| Manrope (variable, upright, Latin, weights 200 to 800) | text and headings, when an app chooses it (`Look.Font`) | `Kit/fonts/ManropeVariable.woff2` (24 KB) | the npm package `@fontsource-variable/manrope` 5.3.2 (github.com/fontsource/font-files), built from `ofl/manrope` of github.com/google/fonts (github.com/googlefonts/manrope); used as downloaded | Copyright 2019 The Manrope Project Authors (https://github.com/googlefonts/manrope); SIL OFL 1.1, `Kit/fonts/Manrope-OFL.txt` |
| IBM Plex Sans (variable, upright, Latin, weights 100 to 700) | text and headings, when an app chooses it (`Look.Font`) | `Kit/fonts/IBMPlexSansVariable.woff2` (46 KB) | the npm package `@fontsource-variable/ibm-plex-sans` (github.com/fontsource/font-files), built from `ofl/ibmplexsans` of github.com/google/fonts (github.com/IBM/plex); used as downloaded | Copyright 2019 IBM Corp.; SIL OFL 1.1, `Kit/fonts/IBMPlexSans-OFL.txt` |

Before 1.1 the base carried Inter and Space Grotesk; both are gone.

The icons (`src/Base.Ui/Kit/icons.svg`, drawn once from the `ui/icons.js` of 0.x) are own drawings, taken from JulOS and extended in the same style. The older everyday ones (folder, cloud, globe, shield ...)
follow the style of the Feather set by Cole Bemis (MIT License); where they match it, its MIT licence applies.
The brand logos (the `brand-*` symbols of the icon file: WhatsApp, Instagram, GitHub, since 0.5.1) are the paths of Simple Icons 16.39.0 (CC0 1.0); the marks
are trademarks of their owners (Meta Platforms; GitHub Inc.) and are shown only to link to their service.

The QR code generator (`src/Base.Ui/Qr.cs`, a port of the `qr.js` of 0.x) and the sign-in code under `src/Base.Accounts` were taken from JulOS (same owner, MIT).

Tests only: xunit.v3 (Apache-2.0), Microsoft.AspNetCore.Mvc.Testing (MIT).
