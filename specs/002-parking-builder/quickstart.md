# Quickstart: Validate the Parking Builder (M1)

Setup, database and Google sign-in are as in [001 quickstart](../001-shared-core/quickstart.md).
In Development, `dotnet run` also applies the pending `ParkingBuilderDbContext` migrations (schema
`builder`).

```powershell
dotnet run --project src/Parkiny.Api      # API + client
dotnet test                               # unit + integration tests (ParkinyTests on .\SQLEXPRESS)
```

Contracts: [api.md](contracts/api.md), [services.md](contracts/services.md),
[navigation.md](contracts/navigation.md). Data: [data-model.md](data-model.md).

## Validation scenarios

Sign in as a Parking Owner. Check every scenario in French and in English.

| # | Story | Steps | Expected |
|---|---|---|---|
| 1 | US1 create | "Mes parkings" → "Créer un parking"; name, address, place the pin, Mon–Fri 07:00–22:00, Fri 18:00–02:00, save | Draft created; builder opens on its first level |
| 2 | US1 | Set a day 08:00–08:00 | Refused under the hours with an explanation |
| 3 | US2 list | Open "Mes parkings" as this Owner and as a second Owner | Each sees only their own parkings, with status and counts |
| 4 | US2 | As the second Owner, open the first Owner's `/parkings/{id}/builder` | "Not found"; the API returns `404` |
| 5 | US3 draw | Place a space, an aisle (one-way) and an entrance; set the space to PMR, then out of service; reload | All kept; footer counts updated; status line said "saved" before reload |
| 6 | US3 | Give two spaces on different levels the same code | Save refused, the code is named |
| 6b | US3 edit | Delete a space, then Ctrl+Z and Ctrl+Y; delete a zone holding spaces (cancel, then confirm); click "Ajuster"; with a mouse, turn the wheel over a corner of the board, then pan by dragging the empty board, with Space + drag, with a middle-button drag and with Shift + wheel; on a touchpad, pinch | Undo/Redo restore and are saved; the zone dialog names the zone and its space count, and confirming deletes them; the whole board is visible; the wheel and the pinch zoom around the pointer (the corner stays under it) within 25–200 % and the page itself never zooms; the board pans both ways (Shift + wheel sideways) |
| 7 | US4 auto-fill | Draw a zone, 10 spaces at 90° | 10 spaces A01–A10 inside the zone; zone label "Zone A · 10 places · 90°" |
| 8 | US4 | Same zone, ask for 40 spaces; then for 2 | Refused: "too narrow, fewer spaces" / "too wide, more spaces", with the count range that fits |
| 9 | US4 | Edit A03 to PMR, change the angle to 60°, "Régénérer les places" | Confirmation says 10 spaces will be replaced; cancel keeps A03 PMR; confirm regenerates (edit lost) |
| 10 | US5 levels | Add "Niveau -1", rename it, move it before "Niveau 0", delete it | Tabs follow; deletion asks for confirmation naming the level and its space count |
| 11 | US6 publish | Publish a parking with no entrance and no pin | Refused, both missing items listed; still a draft |
| 12 | US6 | Add them, publish | Status "Publié" in the builder and in "Mes parkings" |
| 13 | US8 | Unpublish (confirm), then delete (confirm) | Draft again, then gone from "Mes parkings"; the row is kept as archived (checked by tests) |
| 14 | US8 | Create a new draft and delete it | Gone for good |
| 15 | US7 view | At 360 px open a parking; at 1536 × 730 choose "Aperçu conducteur" | Read-only layout (message on the phone), no tools; at 1536 × 730 the builder fits with no page scroll |

## Automated checks that must pass

- **Unit tests**: auto-fill (angles, ratio and size guards, suggested range, codes), opening hours
  (validation, midnight crossing, `IsOpen`), publishing check, layout validation, zone letters.
- **Integration tests**: every endpoint of [api.md](contracts/api.md) as the owner, another owner, a
  Driver, an Administrator, anonymous and suspended. Also archived parkings, and booked spaces through
  a fake `IFutureBookings`: refused layout save, level delete and unpublish (SC-002, SC-003, SC-009).
