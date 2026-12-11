# Navigation Contract: Parking Builder (M1)

Pages are in `src/Parkiny.Client/Modules/ParkingBuilder/Pages`. Every page requires the Parking Owner
role (client policy, as in 001's navigation.md). The API checks every call again.

| Route | Page | Layout | Notes |
|---|---|---|---|
| `/parkings` | Mes parkings | App frame (side menu / drawer) | List with status and counts (FR-005); empty state with "Créer un parking"; usable at 360 px |
| `/parkings/new` | New parking | App frame | Details form: name, address, map pin, opening hours (FR-001, FR-025). Saving opens the builder |
| `/parkings/{id}/details` | Parking details | App frame | Same form for an existing parking (FR-003); also holds "Dépublier" and "Supprimer" (FR-022–FR-024) |
| `/parkings/{id}/builder` | Builder | **Full-screen builder layout**, no side menu (mockup 5, B12) | Edits from 768 px; below that it shows the read-only view and the message (FR-018) |
| `/parkings/{id}/view` | Read-only view | Full-screen builder layout | The builder page in its read-only form (B12): same SVG and level tabs, no tools; reached from "Aperçu conducteur" (FR-026), `?level=` opens that level; back returns to the builder |

## Menu and home

- The 001 entry `Nav_Parkings` (group Parking Owner) moves from the placeholder `/owner` to
  `/parkings`. The placeholder page `OwnerHome.razor` is removed (spec assumption). 001's
  `NavigationTests` route-existence test then checks `/parkings`.
- The home shortcut for Parking Owners points to `/parkings`.
- No new menu entries: the builder, details and view pages are reached from "Mes parkings".

## Builder top bar (mockup 5)

The top bar shows, from left to right:
- back to `/parkings`;
- the parking name, with the status line "Brouillon · enregistré automatiquement" (Saving / Saved /
  Not saved);
- Undo / Redo (also Ctrl+Z and Ctrl+Y / Ctrl+Shift+Z on the canvas; research.md B4);
- the level tabs: click to open; double-click or a menu to rename, move or delete (`ConfirmDialog`);
  "+" adds a level;
- "Aperçu conducteur" (opens `/parkings/{id}/view`);
- "Publier le parking", which becomes "Publié" with "Dépublier" once published ("Dépublier" asks first,
  `ConfirmDialog`).

The "ASSISTANT" panel of mockup 5 is not shown (feature 003).
