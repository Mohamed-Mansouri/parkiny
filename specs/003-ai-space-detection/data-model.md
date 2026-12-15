# Data Model: AI Space Detection (M1)

Extends [002 data-model.md](../002-parking-builder/data-model.md). Coordinates on the board are in
canvas units (002 B2/B5; no metre scale). Image coordinates are in pixels of the stored image, after
EXIF orientation.

## LevelImage (new table `builder.LevelImages`)

One per level, at most (FR-001). It belongs to M1 (constitution I).

| Field | Type | Rules |
|---|---|---|
| `Id` | Guid | Key |
| `LevelId` | Guid | FK → `Levels.Id`, **unique** (one image per level); cascade delete |
| `ContentType` | string(20) | `image/png` or `image/jpeg`, from the magic bytes, not from the request |
| `Bytes` | varbinary(max) | 1 B – 10 485 760 B (10 MB) |
| `PixelWidth`, `PixelHeight` | int | > 0, read from the file header (after EXIF orientation for JPEG) |
| `X`, `Y` | double | Centre of the image on the board, in canvas units |
| `Scale` | double | Canvas units per image pixel, > 0. On upload it is set so the image fits the visible board |
| `Rotation` | double | Degrees, 0 ≤ r < 360 |
| `Hidden` | bool | FR-003; default false |
| `Version` | int | +1 on every replace, used in the image URL (`?v=`) so the browser never shows an old image |
| `UploadedAt` | DateTimeOffset | |

- **Opacity**: fixed at 50 % in the client, not stored.
- **Lifecycle** (spec assumption "a level image follows its level"):
  - Upload creates the row. Uploading again replaces the bytes, resets the placement and increments
    `Version`. Remove deletes the row.
  - Deleting a level deletes its image row physically, also when the level itself is only
    soft-deleted (002 B9): drivers and history never need the image.
  - Deleting a never-published parking removes its level images in the same transaction as its
    spaces and levels (002 `DeleteAsync`).
  - An archived parking keeps them, like its levels.
- **Never exposed** through `IParkingDirectory` (M2) or the read-only view (FR-005).

## SpaceSuggestion (client only, never stored)

The output of detection. It lives in the builder's `EditorState` until it is accepted, ignored or
dropped (FR-020).

| Field | Type | Notes |
|---|---|---|
| `Id` | int | Local key, for the selection and accept/ignore of one suggestion |
| `X`, `Y`, `Width`, `Length`, `Rotation` | double | Board units, from the image-pixel rectangle through the image's placement at detection time; changed by the Owner's adjustments |
| `Adjusted` | bool | True once the Owner moved, resized or rotated it |

The detection result held with the suggestions:
- `Shown`: the number still waiting. It goes down on each accept or ignore.
- `AlreadyDrawn`: the number hidden by the 30 % rule. Fixed at detection time (Q3 follow-up).

The result line ([contracts/api.md](contracts/api.md) "Result wording"):
- `AlreadyDrawn = 0`: "N places détectées".
- `Shown = 0` and `AlreadyDrawn > 0`: "N places détectées, toutes déjà dessinées".
- Otherwise: "N places détectées · M déjà dessinées".

**Moving the image while suggestions wait**: waiting suggestions follow the image (spec edge case).
The client keeps each suggestion's image-pixel rectangle plus the Owner's adjustment, and recomputes its
board position from the current placement.

## Accepted suggestion → Space (002 entity, unchanged)

FR-011, R6:
- `Type`: Standard; `OutOfService`: false.
- `ZoneId`: the zone whose rotated rectangle contains the suggestion's centre (first in drawing order
  if zones overlap), else null.
- `Code`: the zone's next free code `<letter><2 digits>`, else the next free loose code `P01`, `P02`…
  Free means not used in the parking (`ParkingDetails.spaceCodes` + the level being edited).
- Geometry: the suggestion's `X`, `Y`, `Width`, `Length`, `Rotation`.

It is saved by the normal layout PUT (002 contracts/api.md). The server sees an ordinary space.

## Overlap rule (FR-013, R5)

For a suggestion S and each existing space E of the level:
- `area(S ∩ E) > 0.30 × area(E)` **or** `area(S ∩ E) > 0.30 × area(S)` hides S, which is counted in
  `AlreadyDrawn`;
- zero area (touching edges), or ≤ 30 % of both, leaves S shown.

## Row (option C, chosen by Med; server side, transient)

The vision model's output, before expansion (contracts/detector.md):
- `P1`, `P2`: the ends of the row's front edge, in pixels of the detection copy;
- `Depth`: the space length, in the same pixels;
- `Count`: ≥ 1;
- `Angle`: 90, 60, 45 or 0;
- `Side`: which side of P1→P2 the spaces lie on.

`RowExpansion` turns a row into `Count` rotated rectangles with 002's auto-fill row geometry. A row
that fails the auto-fill ratio guard (1:1.5–1:3) is dropped and not shown. The 20-unit minimum is a
board size, so the client checks it after placement: suggestions under it, or not wholly on the board
(they couldn't become spaces), are dropped and not counted (P-0084).

## Detection copy (transient, never stored)

A JPEG made by the browser from the level image for each detection: long side ≤ 1600 px, ≤ 2 MB, EXIF
orientation applied (research.md R10). It is sent with the detect request, written to a temp folder
for `claude -p`, and deleted when the call ends.
