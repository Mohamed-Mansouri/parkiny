# API Contract: AI Space Detection (M1)

Extends [002 contracts/api.md](../../002-parking-builder/contracts/api.md), under `/api/builder`. All of
its common rules apply:
- the `X-CSRF: 1` header on changes;
- RFC 7807 problems with a `type` code;
- `401` before `403` before `400`.

**Access**: policy `ParkingOwner` on every endpoint. A parking that isn't the caller's, or is
archived, is `404 not_found`, and so is its level.

## Level image

| Method & path | Body | Success | Errors |
|---|---|---|---|
| `PUT /api/builder/parkings/{id}/levels/{levelId}/image` | `multipart/form-data`, one part `file` | `200` `LevelImageInfo` (placement reset to fit the board) | `validation` (`file`: `image_type` or `image_too_large`), `not_found` |
| `GET /api/builder/parkings/{id}/levels/{levelId}/image` | – | `200` image bytes, `Content-Type` as stored, `Cache-Control: private, no-store` | `not_found` (also when the level has no image) |
| `GET /api/builder/parkings/{id}/levels/{levelId}/image/info` | – | `200` `LevelImageInfo` | `not_found` |
| `PUT /api/builder/parkings/{id}/levels/{levelId}/image/placement` | `ImagePlacement` | `200` `LevelImageInfo` | `validation`, `not_found` |
| `DELETE /api/builder/parkings/{id}/levels/{levelId}/image` | – | `204` | `not_found` |

- **Upload checks**:
  - The type is judged by magic bytes: PNG or JPEG only (`image_type`). The size is at most
    10 485 760 bytes (`image_too_large`).
  - The request body limit on this endpoint is 11 MB, to leave room for multipart overhead. A larger
    body is refused with the same `image_too_large`.
  - Replacing an image is the same `PUT`.
- **Placement** is saved by the builder's autosave (debounced like the layout). It is not part of the
  layout PUT and not an undo step (spec assumption).

`LevelImageInfo`
```json
{ "contentType": "image/jpeg", "pixelWidth": 4000, "pixelHeight": 3000, "sizeBytes": 3145728,
  "version": 2, "x": 1200, "y": 700, "scale": 0.35, "rotation": 0, "hidden": false }
```

`ImagePlacement`: `{ "x", "y", "scale" (> 0), "rotation" (0–360), "hidden" }`

`LevelLayout` (002) is **unchanged**. The builder reads `image/info` when it opens a level.

## Detection

| Method & path | Body | Success | Errors |
|---|---|---|---|
| `GET /api/builder/detection` | – | `200` `{ "available": true, "sendsImageOutside": true }` | |
| `POST /api/builder/parkings/{id}/levels/{levelId}/image/detect` | `multipart/form-data`: part `copy` (JPEG made by the browser, long side ≤ 1600 px, ≤ 2 MB), fields `width`, `height` | `200` `DetectionResult` | `validation` (`copy`: `image_type`, `image_too_large`), `not_found` (no parking, level or image), `detection_unavailable` (503), `detection_timeout` (504), `detection_running` (409, D4) |

- `available` is false when no detector is configured (`UnavailableSpaceDetector`). The client still
  shows "Détecter", and running it gives the "unavailable" message (FR-015).
- `sendsImageOutside` drives the FR-023 notice above "Détecter". It is always true with
  `ClaudeCliRowDetector`.
- **Detection copy** (research.md R10):
  - The browser makes the copy from the level image, with EXIF orientation applied.
  - The server checks it (JPEG magic bytes, ≤ 2 MB, request limit 3 MB) and hands it to the detector.
    It never decodes or keeps it.
  - The level must have a stored image (FR-006), or the call is `not_found`.
- The server gives the detector **55 s**. The client shows a line at **10 s** (« Analyse en cours,
  cela peut prendre jusqu'à une minute… » / "Analysing, this can take up to a minute…", P-0084) and
  cancels at **60 s** (R7). A detection with rows takes about 22–25 s (spike, research.md R10). A cancelled request stops the detector (`RequestAborted`, process killed).
- The endpoint **stores nothing** (FR-020).

`DetectionResult`: rotated rectangles in **pixels of the copy**. The client scales them to the stored
image (stored width / copy width), maps them to the board, and filters them (research.md R3, R5).
```json
{ "spaces": [ { "x": 812.5, "y": 410.0, "width": 95.0, "length": 190.0, "rotation": 90.0 } ] }
```
- `spaces: []` means none found. The client shows "no space detected" (FR-015).
- Rectangles that fall wholly outside the copy, or have a non-positive side, are dropped by the
  server.

## FR-023 notice (client, always above "Détecter")

| FR (`UiText`) | EN |
|---|---|
| « Projet universitaire : l'image est envoyée à un service d'IA externe pour l'analyse. N'utilisez que des images de test. » | "University project: the image is sent to an outside AI service for analysis. Use test images only." |

## Result wording (client, FR-013, Q3 follow-up)

`N` = suggestions found after the server's cleanup = shown + hidden as already drawn.

| Case | FR (`UiText`) | EN |
|---|---|---|
| None found | « Aucune place détectée » | "No space detected" |
| None hidden | « N places détectées » | "N spaces detected" |
| Some hidden | « S places détectées · H déjà dessinées » (S shown, H hidden) | "S spaces detected · H already drawn" |
| All hidden | « H places détectées, toutes déjà dessinées » | "H spaces detected, all already drawn" |

Mockup 5 prefixes the header with "Suggestion IA ·". The FR and EN text are resource keys
(`Builder_Ai_*`); the exact keys are set in tasks.

## Problem types added by 003

| Code | Status | When |
|---|---|---|
| `detection_unavailable` | 503 | No detector configured, the provider is unreachable, the key is missing, the answer can't be read, or the global cap of running detections (`MaxConcurrent`, all Owners) is full (P-0084) |
| `detection_timeout` | 504 | The detector did not answer within 55 s |
| `detection_running` | 409 | The Owner already has a detection running (D4) |

The upload errors are `validation` problems keyed `file`, with `image_type` and `image_too_large`.
Each code has a `Problem_<code>` resource key (002 rule).
