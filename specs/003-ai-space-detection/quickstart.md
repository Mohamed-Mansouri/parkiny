# Quickstart: AI Space Detection (M1)

Run and validation guide. Details are in [contracts/api.md](contracts/api.md),
[contracts/detector.md](contracts/detector.md) and [data-model.md](data-model.md).

## Prerequisites

- 002's quickstart works: the app runs, and an Owner account has a draft parking with a level.
- Test images: a PNG and a JPG (≤ 10 MB) of a parking seen from above, a file over 10 MB, a `.txt`
  renamed `.png`, and an image with no parking (e.g. a field).
- Detection runs through the developer's Claude Code (research.md R10):
  - Claude Code is installed and signed in on the machine running the API (`claude --version` works
    in the same user session).
  - `dotnet user-secrets set "Detection:Provider" "ClaudeCli"` (and `Detection:ClaudePath` if `claude`
    isn't on PATH). There is no API key.
  - Without the setting, detection is "unavailable" (scenario 9).
- **Only test images** are used (FR-024).

## Run

```powershell
dotnet ef database update --project src/Parkiny.Api --context ParkingBuilderDbContext   # LevelImages
dotnet run --project src/Parkiny.Api
dotnet test Parkiny.sln
```

## Validation scenarios (FR and EN)

| # | Scenario | Expected |
|---|---|---|
| 1 | Builder, level 0, ASSISTANT "Détecter depuis une photo", upload the PNG | Upload help also says how to get a plan of an underground or covered level (FR-001); Image 50 % transparent behind the drawing, fitted to the board; drawing still selectable (FR-001, FR-002) |
| 2 | Upload the 10 MB+ file, then the renamed `.txt` | Refused with the size message, then the type message; level unchanged |
| 3 | "Ajuster l'image": move, scale, rotate (free; Shift held snaps to 15°; type an exact angle); hide, show; reload | Drawing doesn't move; same placement after reload; image only on level 0 (FR-003) |
| 4 | Replace with the JPG; then remove | New image shown; then gone; drawing unchanged (FR-004) |
| 5 | Open "Aperçu conducteur", the read-only view and a phone width; as a driver, call the image URL | No image anywhere; direct call `401/403/404` (FR-005, SC-005) |
| 6 | Look above "Détecter" | Notice « Projet universitaire : l'image est envoyée à un service d'IA externe pour l'analyse. N'utilisez que des images de test. » visible without a click (EN in English) (FR-023) |
| 7 | Detect on an empty level | Violet dashed suggestions, « N places détectées »; footer counts unchanged (FR-006–FR-008) |
| 8 | "Accepter"; Undo; Redo | All become spaces with codes (in a zone: next zone code; else P01…); one Undo removes all; Redo adds all (FR-011, FR-012, SC-006) |
| 9 | Remove the detector setting, restart, detect | « unavailable » message; drawing by hand works (FR-015, FR-016) |
| 10 | Detect on the field image | « Aucune place détectée », no layer |
| 11 | Slow detector (test fake, or throttled network): wait | At 10 s the line « Analyse en cours, cela peut prendre jusqu'à une minute… » with "Annuler"; at 60 s « La détection a pris trop de temps »; "Annuler" before stops it (FR-015, Q5) |
| 12 | Detect, accept one, ignore one, adjust one (move, resize, rotate freely; Shift snaps to 15°) and accept | Two spaces, the second as adjusted (exact angle kept); count drops; the "déjà dessinées" number unchanged (US3) |
| 13 | Draw 3 spaces over the image's spaces; detect | Those 3 hidden: « S places détectées · 3 déjà dessinées »; a suggestion only touching a space is shown (FR-013) |
| 14 | Accept all; detect again on the same image | « N places détectées, toutes déjà dessinées », nothing to accept (SC-007) |
| 15 | With suggestions waiting: switch level; leave the builder; detect again; replace the image; remove it | Each time « N suggestions non traitées seront perdues »: "Rester" keeps them, "Continuer" goes on (FR-021) |
| 16 | With suggestions waiting: reload / close the tab; then with none waiting | Browser's own "leave this page?" prompt; none without suggestions (FR-022) |
| 17 | Accept a suggestion into an auto-filled zone; regenerate the zone | It is replaced with the zone's other spaces after 002's confirmation |
| 18 | Delete the level (or a never-published parking) | Its image is gone from the database |

## Automated checks

- **Unit**:
  - `ImagePlacement` round trips;
  - `SuggestionFilter`: 30 % of either area, exactly 30 %, touching, rotated cases;
  - `SuggestionAcceptance`: zone by centre, next codes, P codes, codes used on other levels;
  - `RowExpansion`;
  - parsing the CLI answer (rows JSON, wrapper errors, out-of-range values);
  - `LevelImageRules`: magic bytes, 10 MB edge.
- **Integration** (test fake detector):
  - every endpoint × anonymous / non-Owner / other Owner / Owner;
  - upload limits;
  - detect outcomes: spaces, none, unavailable, timeout, cancel, already running;
  - image removed with its level and with a never-published parking;
  - `IParkingDirectory` never exposes images.
- **bUnit**: result wording (4 cases), the accept-all single undo, the warning dialog on level switch.
- **Evaluation**: [validation.md](validation.md), one image (`eval/1-tunis-city-geant.jpg`): the manual result; the measured runs (`tools/claude-eval.ps1`) are future work.
