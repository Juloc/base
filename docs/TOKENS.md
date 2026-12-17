# Tokens of the look

Generated from `src/Base.Ui/Kit/tokens.css`: do not edit. Write it again with `PARTS_INDEX_WRITE=1 dotnet test tests/Base.Tests --filter PartsIndex` (the test fails when this file is stale).
One line per custom property with its light value, and `dark:` when dark sets it differently; values are cut at 100 characters. Colours derive from `--accent-base`. The parts are in [PARTS-INDEX.md](PARTS-INDEX.md).

## Accent source

- `--accent-hue`: 286
- `--accent-from-hue`: oklch(0.55 0.25 var(--accent-hue))
- `--accent-base`: var(--accent-person, var(--accent-color, var(--accent-from-hue)))

## Surfaces

- `--bg`: light-dark(oklch(from var(--accent-base) 0.997 min(c, 0.003) h), oklch(from var(--accent-base) 0.11…
- `--surface`: light-dark(oklch(1 0 0), oklch(from var(--accent-base) 0.185 min(c, 0.016) h))
- `--surface-1`: light-dark(oklch(from var(--accent-base) 0.972 min(c, 0.02) h), oklch(from var(--accent-base) 0.22…
- `--surface-2`: light-dark(oklch(from var(--accent-base) 0.955 min(c, 0.026) h), oklch(from var(--accent-base) 0.25…
- `--surface-3`: light-dark(oklch(from var(--accent-base) 0.93 min(c, 0.032) h), oklch(from var(--accent-base) 0.295…
- `--surface-4`: light-dark(oklch(from var(--accent-base) 0.9 min(c, 0.038) h), oklch(from var(--accent-base) 0.34 m…
- `--text`: light-dark(oklch(from var(--accent-base) 0.18 min(c, 0.03) h), oklch(from var(--accent-base) 0.97 m…
- `--text-2`: light-dark(oklch(from var(--accent-base) 0.4 min(c, 0.04) h), oklch(from var(--accent-base) 0.84 mi…
- `--text-3`: light-dark(oklch(from var(--accent-base) 0.52 min(c, 0.04) h), oklch(from var(--accent-base) 0.72 m…
- `--line`: transparent
- `--line-2`: transparent
- `--line-strong`: var(--text-3)
- `--hair`: transparent
- `--edge`: transparent
- `--glass-edge`: transparent
- `--track`: light-dark(oklch(from var(--accent-base) 0.55 min(c, 0.15) h / 0.13), oklch(from var(--accent-base)…
- `--glow`: light-dark(oklch(from var(--accent-base) 0.55 min(c, 0.18) h / 0.34), oklch(from var(--accent-base)…
- `--seg-track`: var(--accent-soft)
- `--field`: light-dark(var(--accent-soft), oklch(1 0 0 / 0.05))
- `--knob`: oklch(1 0 0)

## Accent of the app

- `--accent`: light-dark(oklch(from var(--accent-base) min(l, 0.8) c h), oklch(from var(--accent-base) max(l, 0.7…
- `--accent-2`: oklch(from var(--accent) calc(l + 0.05) c calc(h - 6))
- `--on-accent`: color(from var(--accent) xyz-d65 calc(clamp(0.0003, (0.1795 - y) * 1000, 1) * 0.95047) clamp(0.0003…
- `--accent-ink`: light-dark(oklch(from var(--accent-base) 0.49 min(c, 0.14) h), oklch(from var(--accent-base) 0.82 m…
- `--accent-fill`: linear-gradient(135deg, var(--accent-2), var(--accent))
- `--ico-bg`: light-dark(oklch(from var(--accent-base) 0.92 min(c, 0.05) h), oklch(from var(--accent-base) 0.32 m…
- `--ico-fg`: light-dark(oklch(from var(--accent-base) 0.4 min(c, 0.13) h), oklch(from var(--accent-base) 0.88 mi…
- `--accent-soft`: light-dark(oklch(from var(--accent-base) 0.55 min(c, 0.15) h / 0.11), oklch(from var(--accent-base)…
- `--on-accent-soft`: var(--accent-ink)
- `--secondary-soft`: var(--surface-2)
- `--on-secondary-soft`: var(--text)
- `--tertiary-soft`: light-dark(oklch(from var(--accent-base) 0.93 min(c, 0.055) calc(h - 55)), oklch(from var(--accent-…
- `--on-tertiary-soft`: light-dark(oklch(from var(--accent-base) 0.28 min(c, 0.07) calc(h - 55)), oklch(from var(--accent-b…
- `--sh-1`: light-dark(oklch(from var(--accent-base) 0.42 min(c, 0.14) h / 0.38), oklch(0 0 0 / 0.22))
- `--sh-3`: light-dark(oklch(from var(--accent-base) 0.42 min(c, 0.14) h / 0.14), transparent)

## States

- `--danger-hue`: 27
- `--danger`: light-dark(oklch(0.57 0.24 var(--danger-hue)), oklch(0.72 0.2 var(--danger-hue)))
- `--on-danger`: light-dark(oklch(0.99 0.01 var(--danger-hue)), oklch(0.2 0.05 var(--danger-hue)))
- `--danger-soft`: color-mix(in oklab, var(--danger) 13%, var(--surface))
- `--on-danger-soft`: light-dark(oklch(0.5 0.2 var(--danger-hue)), oklch(0.8 0.13 var(--danger-hue)))
- `--danger-glow`: light-dark(oklch(0.6 0.2 var(--danger-hue) / 0.34), oklch(0.74 0.15 var(--danger-hue) / 0.45))
- `--danger-tint`: light-dark(oklch(0.62 0.2 var(--danger-hue) / 0.11), oklch(0.74 0.15 var(--danger-hue) / 0.13))
- `--amber`: light-dark(oklch(0.62 0.17 68), oklch(0.84 0.17 82))
- `--amber-soft`: light-dark(oklch(0.75 0.15 75 / 0.16), oklch(0.82 0.15 80 / 0.13))
- `--ok`: light-dark(oklch(0.52 0.18 152), oklch(0.82 0.23 152))
- `--ok-soft`: light-dark(oklch(0.68 0.2 152 / 0.15), oklch(0.82 0.23 152 / 0.15))
- `--on-ok-soft`: light-dark(oklch(0.4 0.14 152), oklch(0.9 0.15 152))
- `--income`: light-dark(oklch(0.51 0.19 152), oklch(0.85 0.25 152))
- `--warn`: light-dark(oklch(0.74 0.18 68), oklch(0.85 0.18 82))
- `--warn-soft`: color-mix(in oklab, var(--warn) 18%, var(--surface))
- `--on-warn-soft`: light-dark(oklch(0.42 0.13 65), oklch(0.92 0.12 85))
- `--info`: light-dark(oklch(0.55 0.21 255), oklch(0.78 0.16 250))
- `--info-soft`: color-mix(in oklab, var(--info) 14%, var(--surface))
- `--on-info-soft`: light-dark(oklch(0.42 0.17 255), oklch(0.88 0.1 250))

## Categories

- `--cat-0`: light-dark(oklch(0.66 0.17 255), oklch(0.76 0.15 255))
- `--cat-1`: light-dark(oklch(0.81 0.16 78), oklch(0.87 0.15 85))
- `--cat-2`: light-dark(oklch(0.72 0.18 150), oklch(0.80 0.17 150))
- `--cat-3`: light-dark(oklch(0.70 0.19 350), oklch(0.79 0.16 350))
- `--cat-4`: light-dark(oklch(0.76 0.13 200), oklch(0.84 0.12 200))
- `--cat-5`: light-dark(oklch(0.75 0.18 52), oklch(0.81 0.16 55))
- `--cat-6`: light-dark(oklch(0.64 0.19 300), oklch(0.75 0.16 300))
- `--cat-7`: light-dark(oklch(0.84 0.19 128), oklch(0.89 0.18 128))
- `--cat-8`: light-dark(oklch(0.68 0.19 25), oklch(0.76 0.17 25))
- `--cat-9`: light-dark(oklch(0.70 0.11 62), oklch(0.78 0.10 65))
- `--log-bg`: light-dark(oklch(0.2 0.02 270), oklch(0.27 0.025 270))
- `--screen-bg`: light-dark(oklch(0.18 0.02 270), oklch(0.25 0.025 270))
- `--screen-bar`: light-dark(oklch(0.24 0.025 270), oklch(0.31 0.03 270))
- `--screen-key`: light-dark(oklch(0.32 0.03 270), oklch(0.4 0.035 270))
- `--screen-desk`: light-dark(oklch(0.14 0.015 270), oklch(0.2 0.02 270))
- `--log-ink`: oklch(0.9 0.01 270)
- `--log-dim`: oklch(0.65 0.02 270)
- `--log-info`: oklch(0.8 0.12 230)
- `--log-warn`: oklch(0.85 0.15 85)
- `--log-warn-text`: oklch(0.9 0.08 85)
- `--log-error`: oklch(0.75 0.17 25)
- `--log-error-text`: oklch(0.85 0.1 25)
- `--screen-ink`: oklch(0.92 0.01 270)
- `--screen-wait`: oklch(0.82 0.15 85)
- `--screen-ok`: oklch(0.8 0.17 150)
- `--screen-fail`: oklch(0.72 0.19 25)
- `--screen-key-hover`: oklch(0.38 0.035 270)
- `--screen-key-ink`: oklch(0.94 0.01 270)
- `--screen-dim`: oklch(0.75 0.02 270)

## Card of the look

- `--glass`: light-dark(oklch(1 0 0), oklch(from var(--accent-base) 0.185 min(c, 0.016) h))
- `--lifted`: light-dark(var(--surface), oklch(from var(--accent-base) 0.2 min(c, 0.018) h))
- `--glass-strong`: light-dark(oklch(1 0 0 / 0.94), oklch(from var(--accent-base) 0.23 min(c, 0.022) h))
- `--blur`: blur(20px) saturate(140%)
- `--blur-bar`: blur(22px) saturate(150%)
- `--scrim`: light-dark(oklch(from var(--accent-base) 0.2 min(c, 0.03) h / 0.26), oklch(0 0 0 / 0.55))
- `--scrim-block`: light-dark(oklch(from var(--accent-base) 0.2 min(c, 0.03) h / 0.42), oklch(0 0 0 / 0.62))
- `--page-bg`: var(--bg)

## Type

- `--font`: "Inter Tight", system-ui, -apple-system, "Segoe UI", Roboto, sans-serif
- `--font-head`: var(--font)
- `--font-mono`: ui-monospace, "SF Mono", "Cascadia Mono", "Roboto Mono", Menlo, Consolas, monospace
- `--text-xs`: 0.75rem
- `--text-s`: 0.8125rem
- `--text-m`: 0.9375rem
- `--text-l`: 1.125rem
- `--text-xl`: 2.125rem
- `--text-xxl`: 2rem
- `--text-label`: 0.6875rem

## Spacing

- `--s1`: 4px
- `--s2`: 10px
- `--s3`: 15px
- `--s4`: 20px
- `--s5`: 29px
- `--s6`: 38px
- `--s7`: 56px

## Radii

- `--r-k`: 1
- `--r-xs`: calc(6px * var(--r-k))
- `--r-s`: calc(10px * var(--r-k))
- `--r-m`: calc(14px * var(--r-k))
- `--r-l`: calc(16px * var(--r-k))
- `--r-xl`: calc(24px * var(--r-k))
- `--r-full`: 999px
- `--r-card`: calc(24px * var(--r-k))
- `--r-btn`: 999px
- `--r-field`: var(--r-btn)
- `--r-area`: calc(22px * var(--r-k))
- `--r-row`: calc(14px * var(--r-k))

## Sizes

- `--touch`: 44px
- `--control-h`: var(--touch)
- `--side-w`: 256px
- `--head-h`: 56px
- `--pill-h`: 64px
- `--input-h`: 44px
- `--row-h`: 64px
- `--pad-card`: 12px 22px 14px

## Elevation

- `--shadow-1`: none
- `--shadow-2`: 0 4px 14px -4px var(--sh-1)
- `--shadow-field`: none
- `--shadow-float`: var(--sh), 0 24px 50px -22px light-dark(oklch(from var(--accent-base) 0.42 min(c, 0.14) h / 0.45),… · dark: var(--sh)
- `--shadow-card`: var(--sh)
- `--ring`: 0 0 0 2px var(--surface), 0 0 0 4px var(--accent-ink)
- `--shadow-btn`: 0 1px 2px var(--sh-3), 0 8px 22px -14px var(--sh-1) · dark: 0 4px 12px -8px oklch(0 0 0 / 0.22)
- `--shadow-btn-up`: 0 2px 4px var(--sh-3), 0 14px 28px -14px var(--sh-1) · dark: 0 4px 12px -8px oklch(0 0 0 / 0.22)
- `--shadow-btn-hover`: 0 2px 4px oklch(from var(--shc) l c h / 0.08), 0 14px 28px -14px oklch(from var(--shc) l c h / 0.5)
- `--shadow-btn-down`: 0 1px 2px oklch(from var(--shc) l c h / 0.1), 0 4px 10px -8px oklch(from var(--shc) l c h / 0.5)
- `--shadow-btn-go`: inset 0 1px 0 oklch(1 0 0 / 0.22), 0 12px 26px -12px oklch(from var(--shc) l c h / 0.65)
- `--shadow-btn-danger`: 0 1px 2px oklch(0.6 0.2 27 / 0.1), 0 10px 22px -14px var(--danger-glow)
- `--shadow-fill`: inset 0 1px 0 oklch(1 0 0 / 0.22), 0 2px 6px -2px oklch(from var(--accent) l c h / 0.45), 0 14px 30… · dark: inset 0 1px 0 oklch(1 0 0 / 0.22), 0 10px 22px -16px oklch(0 0 0 / 0.20)
- `--shadow-3`: 0 24px 70px -26px var(--glow) · dark: 0 24px 70px -34px oklch(0 0 0 / 0.25)
- `--knob-shadow`: oklch(0 0 0 / 0.26)
- `--hi`: oklch(1 0 0 / 0.18)
- `--hi-2`: oklch(1 0 0 / 0.3)
- `--fill-glow`: oklch(from var(--accent) l c h / 0.7)
- `--fill-glow-2`: oklch(from var(--accent) l c h / 0.8)
- `--dur`: 150ms
- `--dur-m`: 250ms
- `--dur-l`: 400ms
- `--ease`: cubic-bezier(0.2, 0, 0, 1)
- `--ease-out`: cubic-bezier(0.05, 0.7, 0.1, 1)
- `--ease-in`: cubic-bezier(0.3, 0, 0.8, 0.15)
- `--ease-soft`: cubic-bezier(0.22, 0.8, 0.24, 1)
- `--spring`: linear(0, 0.2 7%, 0.55 15%, 0.84 25%, 1.03 38%, 1.045 47%, 1.02 60%, 0.997 76%, 1)
- `--shc`: light-dark(oklch(from var(--accent-base) 0.42 min(c, 0.14) h), oklch(from var(--accent-base) 0.55 m…
- `--hair-2`: light-dark(oklch(from var(--accent-base) 0.55 min(c, 0.12) h / 0.13), oklch(from var(--accent-base)…
- `--sh`: 0 0 0 1px oklch(from var(--shc) l c h / 0.08), 0 12px 30px -20px oklch(from var(--shc) l c h / 0.3)… · dark: 0 0 0 1px oklch(1 0 0 / 0.07), 0 12px 30px -22px oklch(0 0 0 / 0.5)

## Look steps

Set only when the page has the `data-*` attribute (or the media condition) named in front.

- `@media (min-width: 900px) and (not (pointer: coarse))` `--control-h`: 36px
- `[data-radius="square"]` `--r-k`: 0.33
- `[data-radius="square"]` `--r-btn`: 8px
- `[data-radius="soft"]` `--r-k`: 0.6
- `[data-radius="soft"]` `--r-btn`: 10px
- `[data-radius="round"]` `--r-k`: 1
- `[data-radius="round"]` `--r-btn`: 999px
- `[data-density="compact"]` `--row-h`: 34px
- `[data-density="compact"]` `--pad-card`: 6px 14px 8px
- `[data-density="normal"]` `--row-h`: 48px
- `[data-density="normal"]` `--pad-card`: 9px 18px 11px
- `[data-density="airy"]` `--row-h`: 64px
- `[data-density="airy"]` `--pad-card`: 12px 22px 14px
- `[data-density="compact"] @media (min-width: 900px) and (not (pointer: coarse))` `--control-h`: 32px
- `[data-density="compact"] @media (min-width: 900px) and (not (pointer: coarse))` `--input-h`: 36px
- `[data-density="normal"] @media (min-width: 900px) and (not (pointer: coarse))` `--control-h`: 36px
- `[data-density="normal"] @media (min-width: 900px) and (not (pointer: coarse))` `--input-h`: 40px
- `[data-density="compact"] @media (pointer: coarse), (max-width: 600px)` `--row-h`: 48px
- `[data-density="compact"] @media (pointer: coarse), (max-width: 600px)` `--control-h`: max(var(--touch), 32px)
- `[data-density="compact"] @media (pointer: coarse), (max-width: 600px)` `--input-h`: max(var(--touch), 36px)
- `[data-density="normal"] @media (pointer: coarse), (max-width: 600px)` `--row-h`: 48px
- `[data-density="normal"] @media (pointer: coarse), (max-width: 600px)` `--control-h`: max(var(--touch), 36px)
- `[data-density="normal"] @media (pointer: coarse), (max-width: 600px)` `--input-h`: max(var(--touch), 40px)
- `[data-elevation="none"]` `--sh`: none
- `[data-elevation="none"]` `--shadow-1`: none
- `[data-elevation="none"]` `--shadow-2`: none
- `[data-elevation="none"]` `--shadow-field`: none
- `[data-elevation="none"]` `--shadow-float`: none
- `[data-elevation="none"]` `--shadow-card`: none
- `[data-elevation="none"]` `--shadow-btn`: none
- `[data-elevation="none"]` `--shadow-btn-up`: none
- `[data-elevation="none"]` `--shadow-btn-hover`: none
- `[data-elevation="none"]` `--shadow-btn-down`: none
- `[data-elevation="none"]` `--shadow-btn-go`: none
- `[data-elevation="none"]` `--shadow-btn-danger`: none
- `[data-elevation="none"]` `--shadow-fill`: none
- `[data-elevation="none"]` `--shadow-3`: none
- `[data-elevation="soft"]` `--shadow-1`: none
- `[data-elevation="strong"]` `--sh`: 0 20px 44px -16px oklch(from var(--shc) l c h / 0.55), 0 3px 10px -3px oklch(from var(--shc) l c h… · dark: inset 0 1px 0 oklch(1 0 0 / 0.06), 0 18px 40px -18px oklch(0 0 0 / 0.6), 0 6px 14px -8px oklch(0 0…
- `[data-elevation="strong"]` `--shadow-2`: 0 8px 20px -6px var(--sh-1)
- `[data-elevation="strong"]` `--shadow-float`: var(--sh), 0 32px 64px -22px light-dark(oklch(from var(--accent-base) 0.42 min(c, 0.14) h / 0.6), o… · dark: var(--sh), 0 32px 64px -24px oklch(0 0 0 / 0.6)
- `[data-elevation="strong"]` `--shadow-btn`: 0 2px 4px var(--sh-3), 0 12px 28px -12px var(--sh-1) · dark: 0 6px 16px -8px oklch(0 0 0 / 0.42)
- `[data-elevation="strong"]` `--shadow-btn-up`: 0 4px 8px var(--sh-3), 0 18px 34px -12px var(--sh-1) · dark: 0 8px 20px -8px oklch(0 0 0 / 0.46)
- `[data-elevation="strong"]` `--shadow-fill`: inset 0 1px 0 oklch(1 0 0 / 0.22), 0 4px 10px -2px oklch(from var(--accent) l c h / 0.55), 0 18px 3… · dark: inset 0 1px 0 oklch(1 0 0 / 0.22), 0 14px 28px -14px oklch(0 0 0 / 0.4)
- `[data-elevation="strong"]` `--shadow-3`: 0 30px 80px -24px var(--glow) · dark: 0 30px 80px -30px oklch(0 0 0 / 0.4)
- `[data-font="inter-tight"]` `--font`: "Inter Tight", system-ui, -apple-system, "Segoe UI", Roboto, sans-serif
- `[data-font="manrope"]` `--font`: "Manrope", system-ui, -apple-system, "Segoe UI", Roboto, sans-serif
- `[data-font="plex"]` `--font`: "IBM Plex Sans", system-ui, -apple-system, "Segoe UI", Roboto, sans-serif
