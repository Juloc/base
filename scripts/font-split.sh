#!/usr/bin/env bash
# font-split.sh <InterTight variable font: .ttf or .woff2> : makes the two files of the look's font (decision 1084). Run by hand when the font gets a new version.
# InterTightVariable.woff2 has what our pages are written in (Latin, punctuation, currencies, arrows, signs), InterTightMore.woff2 the rest (Cyrillic, Greek, Vietnamese, rare signs):
# a browser asks for the second one only when a page holds such a letter (unicode-range in Kit/tokens.css; the ranges there and here are the same, FontFilesTests says so).
# Needs the program pyftsubset of fonttools with brotli in the PATH (pip install fonttools brotli, in a folder of its own). It is no part of the base and of no app.
set -euo pipefail
SRC=$1; OUT=$(cd "$(dirname "$0")/.." && pwd)/src/Base.Ui/Kit/fonts
# the marks of Latin letters stand in both files (a letter and its mark have to come from one file; a Mac writes an umlaut in a file name as two characters)
SMALL=U+20-7E,U+A0-17F,U+18F,U+192,U+218-21B,U+259,U+2BB-2BC,U+2C6,U+2DA,U+2DC,U+300-304,U+306-308,U+30A-30C,U+326-328,U+1E9E,U+2002-200B,U+2010-203F,U+2044,U+20A0-20BF,U+2116,U+2122,U+2153-2154,U+215B-215E,U+2190-2193,U+21AA,U+21B5,U+2212,U+221E,U+222B,U+2248,U+2260,U+2264-2265,U+232B,U+25A1,U+25B3,U+25B6,U+25CB,U+25CF,U+2605-2606,U+2713,U+2717,U+FEFF
MORE=U+180-18E,U+190-191,U+193-217,U+21C-258,U+25A-2BA,U+2BD-2C5,U+2C7-2D9,U+2DB,U+2DD-52F,U+E3F,U+1D00-1E9D,U+1E9F-1FFF,U+2040-2043,U+2045-209F,U+20D0-20FF,U+2100-2115,U+2117-2121,U+2123-2152,U+2155-215A,U+215F-218F,U+2194-21A9,U+21AB-21B4,U+21B6-2211,U+2213-221D,U+221F-222A,U+222C-2247,U+2249-225F,U+2261-2263,U+2266-232A,U+232C-23CF,U+2423,U+2460-24FF,U+25A0,U+25A2-25B2,U+25B4-25B5,U+25B7-25CA,U+25CC-25CE,U+25D0-25EF,U+2600,U+263C,U+2661,U+2665,U+26A0,U+2756,U+2764,U+2780-2788,U+27EF-27FA,U+2B06,U+2B12-2B13,U+2B1C,U+2C60-2DFF,U+2E18,U+A640-A7FF,U+A92E
KEEP=(--layout-features=kern,mark,mkmk,ccmp,locl,calt,tnum,case --flavor=woff2)
pyftsubset "$SRC" --unicodes="$SMALL" "${KEEP[@]}" --output-file="$OUT/InterTightVariable.new"
pyftsubset "$SRC" --unicodes="$MORE" "${KEEP[@]}" --output-file="$OUT/InterTightMore.new"
mv "$OUT/InterTightVariable.new" "$OUT/InterTightVariable.woff2"; mv "$OUT/InterTightMore.new" "$OUT/InterTightMore.woff2"
ls -l "$OUT"/InterTight*.woff2 | awk '{print int($5/1024) " KB " $9}' | sed 's/ .*\// /'
