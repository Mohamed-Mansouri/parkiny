# Feature Specification: AI Space Detection (M1)

**Feature Branch**: `003-ai-space-detection`

**Created**: 2026-12-14

**Status**: Draft

**Input**: User description (Med):

- In the builder, the Owner clicks "Détecter depuis une photo" and uploads an image of the current level:
  an aerial/satellite screenshot, a drone photo, or a plan (PNG/JPG, max 10 MB).
- The image appears as a semi-transparent background on the board; the Owner can move, scale and rotate
  it to line it up with the drawing, and hide or remove it.
- The AI proposes parking spaces (rotated rectangles) on the image, shown as a violet dashed suggestion
  layer as in mockup 5, with a count ("8 places détectées").
- The Owner accepts all, accepts one by one, adjusts a suggestion before accepting, or ignores. Nothing
  is added to the layout without the Owner's action (constitution: the AI proposes, the human
  validates). Accepted suggestions become normal spaces (loose or inside a zone), with codes, and are
  one undo step.
- If the AI is unavailable, slow or finds nothing, a clear message says so and manual drawing keeps
  working (non-AI fallback).
- The uploaded image belongs to the parking level and can be replaced; it is never shown to drivers.
- Out of scope: detecting aisles, entrances or zones; detecting occupied/free spaces from live cameras.
- The detection technique (on-device model vs vision API) is a plan decision: keep the spec
  technology-neutral and don't fix it there.

UI reference: `specs/design/5-builder.png` (the "ASSISTANT" card "Détecter depuis une photo" and the
violet dashed "Suggestion IA · 8 places détectées" layer with "Accepter" / "Ignorer") and
`specs/design/design.md` (AI suggestion colours: dashed outline `#B1A3E8`, background `#252338`).

This feature extends the Parking Builder of `specs/002-parking-builder/spec.md`; its rules (codes,
zones, undo/redo, autosave, ownership, desktop/tablet only) apply unchanged unless stated here.

## Clarifications

### Session 2026-12-14

- Q: When the Owner has AI suggestions on screen that they haven't accepted or ignored yet, should those
  suggestions still be there after they reload the page or come back to the builder later? → A: Option
  A (Med). Suggestions waiting for a decision are on screen only; a reload, leaving the builder or
  switching level drops them, and the Owner runs detection again. Plus: when leaving the builder or
  switching level would drop suggestions not yet reviewed, a small warning first gives their real count
  ("3 suggestions non traitées seront perdues" / "3 unreviewed suggestions will be lost") and lets the
  Owner stay or continue. (Extended to more triggers with the next answer, below.)
- Q: When the Owner accepts a suggestion that lies inside a zone already drawn on the level, should the
  new space join that zone (and take the zone's next code), or always be added as a loose space? → A:
  Option A (Med). It joins the zone that contains its centre and takes that zone's next code; outside
  any zone it becomes a loose space (P01, P02…). Regenerating the zone later replaces it like the
  zone's other spaces.
- Warnings, extended by Med with the Q2 answer: the same warning (real count, stay or continue) is also
  shown before a new detection and before replacing or removing the image, when unreviewed suggestions
  exist. For a reload or closing the tab, the browser's standard "leave this page?" prompt is used, only
  while unreviewed suggestions exist; the browser shows its own text, not Parkiny's.
- Q: When the AI proposes a space that overlaps a space already drawn on the level, should that
  suggestion be shown at all, and can the Owner accept it? → A: Option A (Med), with a threshold. A
  suggestion is hidden when the overlap area is more than 30 % of the existing space's area, or more
  than 30 % of the suggestion's own area; touching edges (zero overlap area) don't count, and below the
  threshold the suggestion is shown normally. The result shows the hidden count: « 8 places détectées
  · 3 déjà dessinées » (8 = suggestions shown; 3 = suggestions hidden as already drawn). Suggestions
  only: manual drawing keeps allowing overlaps.
- Q3 follow-up points (Med): when nothing is hidden the result says only « 8 places détectées » (no
  "· 0 déjà dessinées"); when everything is hidden (0 shown) it says « 3 places détectées, toutes déjà
  dessinées », not the "no space detected" message; the "déjà dessinées" number stays as it was at
  detection while the Owner accepts or ignores suggestions.
- Q: If the plan chooses an outside AI service to detect spaces, may the Owner's uploaded image be sent
  to that service, and must the Owner be told before it is? → A: Option A (Med). Allowed, with a
  notice: a short line above the "Détecter" button, always visible there (no extra click, no dialog);
  the Owner decides whether to run detection, and the image is used only for that analysis. Plan
  constraint: an outside service is allowed only if its terms say uploaded images are not kept and not
  used for training. (Superseded by Med's FR-024 rewording, below in "Plan decisions confirmed by Med".)
- Q: When detection is slow, should it stop at a fixed limit with a "took too long" message, or keep
  waiting while telling the Owner it is taking longer than usual? → A: Option B (Med), two steps
  (the 10 s line was reworded calmly in P-0084, see below). After
  10 seconds a line says detection is still running and can take up to a minute (calm wording, P-0084),
  with "Annuler"; at 60 seconds it stops with « La détection a pris trop de temps » and the Owner can
  run it again or draw by hand.
- Clarify closed after 5 questions (2026-12-14). Coverage: scope, roles, data, UX flow, errors and
  fallback, performance, privacy, edge cases and testability are resolved or clear; the detection
  technique is deferred to the plan (as Med asked), under FR-023 and FR-024.

### Plan decisions confirmed by Med (2026-12-14, P-0081)

- Technique (plan.md D1): hybrid. The AI finds parking rows; the builder's auto-fill geometry draws the
  exact spaces. Detection runs on an outside AI service (details in plan.md and research.md).
- FR-024 reworded (replaces the Q4 plan constraint above): "University project: detection is used only
  with test images. A production version would use a paid service that doesn't train on or keep
  Owners' images (listed as future work)." The FR-023 notice says so.
- One detection at a time per Owner (D4). The "suggestions will be lost" warning uses the
  `ConfirmDialog` component (D5).

### Decisions by Med after the detector spike (2026-12-14, P-0084)

- Detection usually takes 20–25 s (spike), so the 10 s line shows on most detections: it is worded
  calmly, « Analyse en cours, cela peut prendre jusqu'à une minute… » / "Analysing, this can take up to
  a minute…" (replaces "taking longer than usual" in Q5, FR-015, US4 and SC-003).
- Image rotation in "Ajuster l'image" is free (any angle) while dragging, snaps to 15° steps only while
  Shift is held, and a small angle field sets an exact value (FR-003).

### Decisions by Med after the US3 + US4 check (2026-12-15, P-0087)

- A suggestion rotates like the image: free (any angle) while dragging, 15° steps only while Shift is
  held. An accepted suggestion keeps its exact angle. Spaces drawn by hand keep their 15° steps
  (FR-010, FR-011).
- The upload help adds « Plan d'un niveau souterrain ou couvert : photographiez le plan d'évacuation ou
  exportez le plan en image (PNG/JPG). » / "Plan of an underground or covered level: take a photo of the
  evacuation plan or export the plan as an image (PNG/JPG)." (FR-001).
- The evaluation uses one image only, `eval/1-tunis-city-geant.jpg`; the other cases (angled spaces, a
  full parking, an indoor plan) are future work (research.md R8, validation.md part 1).

### Decision by Med before the merge (2026-12-15, P-0088)

- The measured evaluation (hand count, precision/recall, 3 runs) is future work; validation.md part 1
  records the manual result of the US2 check instead.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Put a photo or plan behind a level (Priority: P1)

In the builder, the Owner clicks "Détecter depuis une photo" and uploads an image of the level being
edited: an aerial or satellite screenshot, a drone photo, or a plan. The image appears as a
semi-transparent background on the board, under the drawing. The Owner moves, scales and rotates it
until it lines up with what is drawn, and can hide it, show it again, replace it with another image or
remove it. The image stays with that level when the builder is reopened.

**Why this priority**: The image is what the AI works on, and on its own it already helps: the Owner
can trace spaces by hand over a real view of the parking. It is also the non-AI fallback when detection
is unavailable.

**Independent Test**: On a draft parking, upload a PNG on level 0, move, scale and rotate it, hide it
and show it again, then reload the builder: the image is still on level 0 at the same place, and not on
the other levels. Replace it with a JPG, then remove it.

**Acceptance Scenarios**:

1. **Given** a level open in the builder, **When** the Owner uploads a PNG or JPG of at most 10 MB,
   **Then** it appears semi-transparent behind the drawing of that level, and the existing drawing stays
   visible and usable on top of it.
2. **Given** a file that is not a PNG or JPG image, or is larger than 10 MB, **When** the Owner uploads
   it, **Then** it is refused with a message saying which rule it breaks, and the level is unchanged.
3. **Given** a level with an image, **When** the Owner moves, scales or rotates the image, **Then** the
   drawing does not move, and the image's new placement is kept when the builder is reopened.
4. **Given** a level with an image, **When** the Owner hides it, **Then** the board shows the drawing
   alone; showing it again brings it back at the same placement.
5. **Given** a level with an image, **When** the Owner replaces it with another file, **Then** the new
   image takes its place and the old one is gone.
6. **Given** a level with an image, **When** the Owner removes it, **Then** the image is gone from that
   level and the drawing is unchanged.
7. **Given** a parking with a level image, **When** a driver, or the Owner through the read-only view
   or "Aperçu conducteur", looks at the parking, **Then** the image is not shown.

---

### User Story 2 - Detect spaces and accept them all (Priority: P1)

With an image on the level, the Owner asks the AI to detect the parking spaces. The AI's proposals
appear on the image as rotated rectangles in the violet dashed suggestion layer of mockup 5, with a
count ("Suggestion IA · 8 places détectées"). Nothing is added to the layout yet. The Owner clicks
"Accepter" to turn all of them into normal spaces with codes, or "Ignorer" to drop them all. Accepting
them all is one undo step.

**Why this priority**: This is the AI feature of M1: drawing a large level space by space is slow, and
the AI does it in one step while the Owner stays in control.

**Independent Test**: Upload an aerial image with clearly marked spaces, run detection: suggestions and
their count appear and the level's space count in the footer has not changed. "Accepter" adds them as
spaces with codes; one Undo removes them all; Redo brings them back. Run again and click "Ignorer": the
layout is unchanged.

**Acceptance Scenarios**:

1. **Given** a level with an image, **When** the Owner runs detection, **Then** the proposed spaces are
   shown as rotated rectangles in the AI suggestion style (dashed violet outline, light violet fill)
   with the number found, and the layout (spaces, counts, saved data) is unchanged.
2. **Given** shown suggestions, **When** the Owner clicks "Accepter" (accept all), **Then** each becomes
   a normal space at the suggested position, size and angle, with a code following the builder's code
   rules, loose or inside a zone, and the change is saved like any other builder change.
3. **Given** suggestions just accepted all at once, **When** the Owner presses Undo, **Then** all the
   spaces they created are removed in one step; Redo adds them back in one step.
4. **Given** shown suggestions, **When** the Owner clicks "Ignorer", **Then** all of them disappear and
   nothing is added.
5. **Given** N suggestions not yet reviewed, **When** the Owner leaves the builder, switches level,
   runs a new detection, or replaces or removes the image, **Then** a warning first says the N
   suggestions will be lost ("N suggestions non traitées seront perdues" / "N unreviewed suggestions
   will be lost"): staying keeps them on screen and cancels the action; continuing drops them and goes
   on, and nothing is added to the layout.
6. **Given** suggestions not yet reviewed, **When** the Owner reloads the page or closes the tab,
   **Then** the browser's standard "leave this page?" prompt appears (with the browser's own text);
   leaving drops the suggestions and nothing was added to the layout, and the Owner can run detection
   again. With no suggestion waiting, no prompt appears.
7. **Given** a suggestion whose centre lies inside a zone, **When** the Owner accepts it, **Then** it
   joins that zone with the zone's next code (e.g. A11) and the zone's count goes up by one; a
   suggestion whose centre lies in no zone becomes a loose space (P01, P02…).
8. **Given** a level where some spaces are already drawn, **When** the Owner runs detection, **Then**
   a suggestion overlapping an existing space by more than 30 % of that space's area, or of its own
   area, is not shown, and the result gives both numbers: « 8 places détectées · 3 déjà dessinées » /
   "8 spaces detected · 3 already drawn" (8 = suggestions shown, 3 = suggestions hidden as already
   drawn). A suggestion that only touches an existing space, or overlaps it by 30 % or less of both
   areas, is shown normally.
9. **Given** detection hides none of its suggestions, **Then** the result says only « 8 places
   détectées » / "8 spaces detected", with no "already drawn" part.
10. **Given** detection hides all of its suggestions (none shown), **Then** the result says « 3 places
   détectées, toutes déjà dessinées » / "3 spaces detected, all already drawn", not the "no space
   detected" message, and there is nothing to accept.
11. **Given** a level with an image, **Then** a short line above the "Détecter" button, always visible
   there, says the image is sent to an outside AI service and that only test images should be used
   (FR-023), before the Owner runs detection (no extra click, no dialog).

---

### User Story 3 - Review suggestions one by one (Priority: P2)

Instead of accepting all, the Owner goes through the suggestions: accepts one, ignores one, or first
adjusts one (moves, resizes or rotates it) and then accepts it in its adjusted form. The count follows
the suggestions still waiting.

**Why this priority**: The AI can be partly wrong (a missed edge, a space that is really a path); the
Owner needs to keep the good ones and fix or drop the rest without redrawing everything.

**Independent Test**: Run detection, accept one suggestion, ignore another, adjust a third and accept
it: exactly two spaces are added, the second at its adjusted position and angle; the count drops by one
each time; each acceptance is undone on its own.

**Acceptance Scenarios**:

1. **Given** shown suggestions, **When** the Owner accepts one, **Then** only that one becomes a space
   (with a code, loose or inside a zone) and the others stay as suggestions; the count shows how many
   are left, and the "déjà dessinées" / "already drawn" number stays as it was at detection.
2. **Given** shown suggestions, **When** the Owner ignores one, **Then** only that one disappears and
   nothing is added.
3. **Given** a suggestion, **When** the Owner moves, resizes or rotates it and then accepts it,
   **Then** the space is created with the adjusted position, size and angle; until accepted, the
   adjusted suggestion keeps the AI suggestion style and is not part of the layout.
4. **Given** one suggestion accepted on its own, **When** the Owner presses Undo, **Then** that one
   space is removed in one step.
5. **Given** the last waiting suggestion is accepted or ignored, **Then** the suggestion layer and its
   count disappear.

---

### User Story 4 - When the AI can't help (Priority: P2)

If detection is unavailable, takes too long or finds no space, the Owner gets a clear message saying
so, and everything else in the builder keeps working: the image stays as a background to trace over,
and spaces, zones and auto-fill are drawn by hand as before.

**Why this priority**: Constitution IV requires a non-AI fallback; the Owner must never be stuck because
of the AI.

**Independent Test**: With detection made unavailable, run it: a message says the AI is unavailable and
to draw by hand; the image stays; drawing a space by hand works. With an image without any space (e.g.
a plain field), run it: a message says no space was found.

**Acceptance Scenarios**:

1. **Given** the detection service is unavailable, **When** the Owner runs detection, **Then** a message
   says the AI is unavailable and that spaces can be drawn by hand, and the layout is unchanged.
2. **Given** detection has run for 10 seconds without an answer, **Then** a line says « Analyse en
   cours, cela peut prendre jusqu'à une minute… » / "Analysing, this can take up to a minute…", with
   "Annuler"; **When** it reaches 60 seconds without an answer, **Then** it
   stops with « La détection a pris trop de temps » / "Detection took too long", the layout is
   unchanged, and the Owner can run it again or draw by hand.
3. **Given** detection finds no space, **Then** a message says no space was detected, and no suggestion
   layer is shown.
4. **Given** detection is running, **Then** the Owner can still draw, select and edit by hand, and can
   cancel the detection.
5. **Given** any of the cases above, **Then** the image stays on the board and the Owner can run
   detection again.

---

### Edge Cases

- The Owner runs detection again while suggestions are still waiting: after the warning, the new
  suggestions replace the waiting ones.
- The Owner replaces or removes the image while suggestions are waiting: after the warning, the waiting
  suggestions are dropped, since they belong to the old image.
- A suggestion accepted into an auto-filled zone is later wiped by regenerating that zone, like the
  zone's other spaces (after 002's regeneration confirmation).
- A suggestion overlaps a space already drawn on the level by more than 30 % of either area: it is
  hidden and counted as "déjà dessinée" / "already drawn", so detection on a partly drawn level proposes
  only what is missing. Exactly 30 %, a smaller overlap, or touching edges: shown normally (accepting
  it can then give a small overlap, as manual drawing allows).
- Manual drawing is not affected: spaces drawn by hand may still overlap, as in 002.
- Detection hides all its suggestions: the result says « N places détectées, toutes déjà dessinées »,
  which is not the "no space detected" fallback message.
- The Owner starts a second detection (e.g. from another tab) while one is running: it is refused with
  a message that a detection is already running; the first one goes on (FR-016).
- Some suggestions are accepted, then the Owner moves, scales or rotates the image: spaces already
  accepted stay where they are (they are normal spaces); waiting suggestions follow the image.
- The image is uploaded on a published parking: allowed, since a published parking stays editable;
  drivers still never see the image.
- The level is deleted: its image goes with it.
- The parking is deleted for good (never published): its level images are removed with it; when it is
  archived, they are kept with its levels like the rest of its contents.
- Accepting would give a code already used in the parking: the builder's code rules apply (codes stay
  unique in the parking).
- The Owner is on a phone-size screen: the builder is read-only (002 FR-018), so there is no upload and
  no detection.
- Another Owner tries to read or change the image or run detection on a level that is not theirs:
  refused, as for every builder action.

## Requirements *(mandatory)*

### Functional Requirements

**Level image**

- **FR-001**: In the builder, Owners MUST be able to upload one image per level from the "Détecter
  depuis une photo" action of the "ASSISTANT" panel (mockup 5). Only PNG and JPG files of at most 10 MB
  MUST be accepted; any other file MUST be refused with a message naming the broken rule. The upload
  help MUST say how to get an image of an underground or covered level (a photo of the evacuation plan,
  or the plan exported as PNG/JPG).
- **FR-002**: The level image MUST be shown semi-transparent behind the level's drawing, and MUST never
  block selecting or editing the drawing.
- **FR-003**: Owners MUST be able to move, scale and rotate the image to line it up with the drawing,
  and to hide and show it. Rotation MUST be free while dragging, snap to 15° steps only while Shift is
  held, and accept an exact angle typed in a small field. Its placement MUST be saved with the level,
  like other builder changes.
- **FR-004**: Owners MUST be able to replace the level image with another file and to remove it.
  Replacing or removing it MUST NOT change the drawing.
- **FR-005**: The level image MUST belong to its level: it MUST be shown only on that level, and only
  to the parking's Owner in the builder. It MUST NOT be shown or made available to drivers, M2, the
  read-only view or "Aperçu conducteur".

**Detection and suggestions**

- **FR-006**: With an image on the level, Owners MUST be able to run detection. The system MUST propose
  parking spaces found in the image as rotated rectangles placed on the board where they appear in
  the image as currently lined up.
- **FR-007**: Suggestions MUST be shown in the AI suggestion style of design.md (dashed `#B1A3E8`
  outline, `#252338` fill) as in mockup 5, with the number of waiting suggestions ("Suggestion IA ·
  N places détectées").
- **FR-008**: Suggestions MUST NOT be part of the layout: they MUST NOT be saved as spaces, counted in
  the footer, offered to drivers or used by publishing until the Owner accepts them.
- **FR-009**: Owners MUST be able to accept all waiting suggestions at once ("Accepter"), and to ignore
  all of them ("Ignorer").
- **FR-010**: Owners MUST be able to accept or ignore a single suggestion, and to move, resize or rotate
  a single suggestion before accepting it. A suggestion MUST rotate freely while dragging and snap to
  15° steps only while Shift is held (like the image, FR-003); spaces keep their 15° steps.
- **FR-011**: An accepted suggestion MUST become a normal space at its (possibly adjusted) position,
  size and exact angle, of type Standard and in service. When its centre lies inside a zone of the level, it
  MUST join that zone and take the zone's next code; otherwise it MUST be a loose space with the next
  loose code (P01, P02…). It is then editable like any other space, and regenerating its zone replaces
  it like the zone's other spaces (002 FR-014).
- **FR-012**: Each acceptance (one suggestion, or all at once) MUST be a single Undo / Redo step.
- **FR-013**: A suggestion MUST NOT be shown when its overlap with an existing space of the level is
  more than 30 % of that space's area or more than 30 % of the suggestion's own area; touching edges
  (zero overlap area) don't count, and any smaller overlap leaves the suggestion shown normally. The
  result MUST show both numbers: suggestions shown and suggestions hidden as already drawn
  (« 8 places détectées · 3 déjà dessinées » / "8 spaces detected · 3 already drawn"). When none is
  hidden it MUST say only « 8 places détectées » / "8 spaces detected"; when all are hidden it MUST say
  « 3 places détectées, toutes déjà dessinées » / "3 spaces detected, all already drawn" (not the "no
  space detected" message). The hidden number MUST stay as it was at detection while the Owner accepts
  or ignores suggestions. This rule applies to suggestions only; manual drawing keeps allowing overlaps.
- **FR-014**: Running detection again, or replacing or removing the image, MUST drop the waiting
  suggestions.
- **FR-020**: Waiting suggestions MUST NOT be saved: they exist on screen only, and a reload, closing
  the tab, leaving the builder, switching level, a new detection, or replacing or removing the image
  drops them (the Owner runs detection again).
- **FR-021**: When leaving the builder, switching level, running a new detection, or replacing or
  removing the image would drop suggestions not yet reviewed, the builder MUST first show a small
  warning with their real count ("N suggestions non traitées seront perdues" / "N unreviewed
  suggestions will be lost") and let the Owner stay (action cancelled, suggestions kept) or continue
  (suggestions dropped, action done).
- **FR-022**: While suggestions not yet reviewed exist, reloading the page or closing the tab MUST
  trigger the browser's standard "leave this page?" prompt; the browser shows its own text, not
  Parkiny's, so this prompt has no count and no resource-file text. With no suggestion waiting, no
  prompt MUST appear.

**Fallback**

- **FR-015**: When detection is unavailable, exceeds its time limit, or finds no space, the builder MUST
  show a clear message saying which case it is, leave the layout unchanged, and let the Owner run it
  again. Slow detection has two steps: after 10 seconds without an answer, a line MUST say « Analyse en
  cours, cela peut prendre jusqu'à une minute… » / "Analysing, this can take up to a minute…", with
  "Annuler"; at 60 seconds it MUST stop with « La détection a pris trop de
  temps » / "Detection took too long", and the Owner can run it again or draw by hand.
- **FR-016**: While detection runs, the Owner MUST be able to keep drawing by hand and to cancel it.
  Manual drawing, zones and auto-fill MUST keep working whether or not detection is available. An
  Owner MUST have at most one detection running at a time; a second one MUST be refused with a message
  while the first goes on.

**Access and screens**

- **FR-017**: Uploading, changing and removing a level image, and running detection, MUST be allowed
  only to the parking's Owner, under the same authorization rules as the rest of the builder, checked
  on the server.
- **FR-018**: The upload, image controls and suggestion layer MUST follow design.md and mockup 5, in
  French and English, with all text from the resource files; they are available where the builder
  allows editing (desktop and tablet).

**Image privacy**

- **FR-023**: Detection sends the image to an outside AI service, so the builder MUST show a short
  notice on a line above the "Détecter" button, always visible there (no extra click, no dialog):
  « Projet universitaire : l'image est envoyée à un service d'IA externe pour l'analyse. N'utilisez que
  des images de test. » / "University project: the image is sent to an outside AI service for analysis.
  Use test images only." The Owner decides whether to run detection; the image MUST be used only for
  that analysis.
- **FR-024**: University project: detection is used only with test images. A production version would
  use a paid service that doesn't train on or keep Owners' images (listed as future work).

**Out of scope**

- **FR-019**: Detection MUST propose only parking spaces: no aisles, entrances/exits or zones. Detecting
  occupied or free spaces from live cameras is not part of this feature.

### Key Entities

- **Level image**: belongs to one level (at most one per level); the image file (PNG or JPG, at most
  10 MB) and its placement on the board (position, scale, rotation) and whether it is hidden. Visible
  only to the parking's Owner in the builder.
- **Space suggestion**: a proposed space from detection: a rotated rectangle (position, size, angle)
  on the board. On screen only, never saved: it is not part of the layout and becomes a **Space** (002)
  only when the Owner accepts it.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: On a clear aerial image of a level of about 20 spaces, an Owner gets that level drawn
  (detect, review, accept) in under 2 minutes.
- **SC-002**: 100% of suggestions stay out of the layout until accepted: running detection and then
  ignoring or leaving never changes the saved level.
- **SC-007**: Running detection again on the same image after accepting all suggestions unchanged
  shows none of those spaces again as suggestions: each is counted as already drawn.
- **SC-003**: Detection gives suggestions, or one of the fallback messages, within 60 seconds of being
  run; when it has no answer after 10 seconds, the Owner is told it can take up to a minute and can
  cancel.
- **SC-004**: When detection is unavailable, an Owner can still draw the level by hand over the image
  with no loss of builder features.
- **SC-005**: 100% of attempts to see a level image as a driver, or to read, change or run detection on
  another Owner's level, are refused, when tested directly, not only through the pages.
- **SC-006**: Accepting all suggestions and pressing Undo once restores the level exactly as before.

## Assumptions

Defaults chosen where Med's description is silent (to confirm in `/speckit-clarify`):

- One image per level; uploading another replaces it.
- The image is uploaded and aligned from the builder only, at desktop and tablet widths, like every
  builder edit (002 FR-018).
- The image's placement and hidden state are saved with the level by the builder's autosave; moving,
  scaling, rotating, hiding, replacing and removing the image are not Undo steps (Undo covers the
  layout).
- An accepted space is Standard and in service (its zone and code were confirmed by Med, see
  Clarifications and FR-011).
- There is no metre scale (as in 002): suggestions take their size from the image as lined up by the
  Owner.
- A level image follows its level: deleted with it, removed with a never-published parking, kept with an
  archived one.
- The detection technique was decided in the plan (Med, P-0081): an outside AI service finds rows,
  the builder's geometry draws the spaces; it is used with test images only (FR-023, FR-024).
