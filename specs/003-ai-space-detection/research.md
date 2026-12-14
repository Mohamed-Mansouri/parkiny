# Research: AI Space Detection (M1)

Decisions behind [plan.md](plan.md). Each item gives the decision, the reason and the alternatives.
**R1 (the detection technique) is open: Med chooses** (plan.md D1). The other items are written so
they hold whatever technique is chosen.

## How the sources were checked (2026-12-14)

Web search and most web pages were refused in this session (permission not granted). What could be
checked:

| Source | Status |
|---|---|
| Microsoft Learn, Azure OpenAI / Foundry data privacy: https://learn.microsoft.com/en-us/azure/ai-foundry/responsible-ai/openai/data-privacy | **Read** (page updated 2026-06-05) |
| Microsoft Learn, Foundry abuse monitoring: https://learn.microsoft.com/en-us/azure/ai-foundry/openai/concepts/abuse-monitoring | **Read** (page updated 2026-06-05) |
| NuGet, `Microsoft.ML.OnnxRuntime` versions (via `dotnet package search`) | **Read**: latest 1.32.0 |
| Anthropic privacy centre and commercial terms | **Not reachable** |
| Google Gemini API terms | **Not reachable** |
| OpenAI API data controls | **Not reachable** |
| Ultralytics docs (OBB models, DOTA, licence) | **Not reachable** |
| Datasets of aerial parking spaces (Roboflow Universe, papers) | **Not reachable** |

Every claim below is tagged:
- **[verified]**: read today at the URL given;
- **[unverified]**: from general knowledge (training data up to mid-2026). It is **not** a fact for
  this decision until someone opens the URL given and confirms it. The URLs of unverified claims are
  where to check; they were not opened.

Before Med decides, the [unverified] rows that matter for his choice (R1 table, FR-024 rows) should be
checked by a person with web access. Each one names its page.

## R1. Detection technique (open: plan.md D1)

### Option A: on-device model (YOLO oriented boxes, ONNX, run in the API)

A YOLO model that outputs oriented boxes (OBB: centre, size, angle) is trained or fine-tuned to find
parking spaces. It is exported to ONNX and run inside `Parkiny.Api` with ONNX Runtime.

**Is there a pretrained model for empty parking spaces seen from above?**
- Ultralytics' pretrained OBB models are trained on DOTA (aerial images, 15 classes in DOTA v1:
  plane, ship, storage tank, baseball diamond, tennis court, basketball court, ground track field,
  harbor, bridge, large vehicle, small vehicle, helicopter, roundabout, soccer ball field, swimming
  pool). There is **no parking-space class**: they find vehicles, not the spaces.
  **[unverified]** Check: https://docs.ultralytics.com/tasks/obb/ and
  https://docs.ultralytics.com/datasets/obb/dota-v2/
- Datasets with parking spaces exist, but most are seen from a fixed camera at an angle (PKLot,
  CNRPark), not from above. One aerial dataset is reported: APKLOT (satellite tiles with parking-space
  polygons). Community datasets on Roboflow Universe also exist, but their licences and quality vary.
  **[unverified]** Check: search "APKLOT aerial parking lot dataset" and
  https://universe.roboflow.com/search?q=parking%20space%20aerial
- **I found no pretrained, openly licensed model for empty parking spaces from aerial views that I
  could confirm.** Unless the check above finds one, option A means training our own.

**What training would need** (estimates, to check during a spike):
- **Images**: about 300–500 aerial tiles (about 1024 × 1024 px), with Tunisian parkings among them.
  Satellite screenshots from map services may have terms that forbid this use **[unverified]**, so
  APKLOT-like open data, own drone photos or public-domain imagery are safer.
- **Labels**: one rotated box per space, **occupied spaces included**: from above, most spaces are
  under a car. At about 20–60 spaces per tile, that is about 10 000–25 000 boxes.
  - Tools that support rotated boxes: CVAT, Label Studio, Roboflow **[unverified]**.
  - At 3–6 s a box, about **10–40 hours** of labelling for one person.
- **GPU**: fine-tuning a small OBB model (n or s size) from DOTA weights, about 100 epochs on 500
  tiles. That is about **1–4 GPU hours** on one T4 or RTX 3060-class card (a free Colab or Kaggle GPU
  could do it) **[unverified estimate]**. Several runs are needed to tune it, so plan for about a day
  of GPU time.
- **Code** in C#:
  - image decoding, EXIF orientation and letterbox resize;
  - tensor input;
  - decoding the OBB output, rotated non-maximum suppression, and mapping back to image pixels.
  - About 300–500 lines plus tests, and an image library to decode and resize (e.g. SkiaSharp,
    licence to check **[unverified]**).
- **Runtime**: `Microsoft.ML.OnnxRuntime` **1.32.0** is the latest on NuGet **[verified, dotnet package
  search]**. Its target frameworks were not read. A CPU inference of a small model at 1024 px is
  probably under 1–2 s on a laptop **[unverified estimate]**.
- **Licence**: Ultralytics code and weights are AGPL-3.0 unless an enterprise licence is bought. Serving
  an AGPL model from a web service may oblige publishing the service's source under AGPL
  **[unverified]**. Check: https://www.ultralytics.com/license. Other OBB implementations with
  permissive licences may avoid this (e.g. MMRotate, Apache-2.0 **[unverified]**).

### Option B: vision API returning JSON spaces

The API sends the image to a hosted vision model with a prompt and a JSON schema: "return every parking
space as a rotated rectangle (centre, width, length, angle) in image pixels".

**Accuracy** (to measure, R8):
- General vision-language models localise less precisely than detectors. Their known weak points are
  counting many small, identical objects and giving exact coordinates **[unverified, general
  knowledge]**.
- Some models are trained to give boxes: Gemini returns axis-aligned boxes on a 0–1000 grid
  **[unverified]**. Rotated rectangles are not a native output of any of them **[unverified]**.
- Expected: the rows are roughly right, the count is often off, and the shapes are uneven, so the
  Owner needs many adjustments.

**Cost**: one image is about 1–2 thousand input tokens after resizing to about 1500 px **[unverified]**,
plus a few thousand output tokens for 50 spaces. That is in the order of **$0.01–0.05 per
detection** at current list prices **[unverified]**, so under $5 for the whole project.

**Setup effort**: low. One HTTP client, a prompt, a JSON schema, parsing and validation (about 1–2
days). Needs an API key kept server-side (user secrets / environment variable, never in the repo).

**Offline demo risk**: high. It needs internet, a valid key, quota, and the provider being up. If any
is missing, the demo shows only the fallback message (FR-015), which is correct behaviour but no AI.

**Fit with FR-024** ("terms say uploaded images are not kept and not used for training"):

| Provider | Not used for training? | Not kept? | Source |
|---|---|---|---|
| **Azure OpenAI (Foundry)** | **Yes**: "prompts and completions are not used to train, retrain, or improve the base models" | **Not by default**: flagged content may be sampled and stored for review, by automated means or authorised Microsoft employees. Storage can be turned off only by applying for **modified abuse monitoring** (Limited Access eligibility criteria, form). For models available on or after 1 Nov 2026, modified abuse monitoring "will no longer be available, beginning on a future date to be announced". No retention period in days is given on either page. | **[verified]** data-privacy and abuse-monitoring pages above |
| **Anthropic (Claude API)** | Yes by default for API (commercial) customers **[unverified]** | Not by default: API inputs and outputs are kept for a limited period, about 30 days, longer if flagged by trust & safety; zero data retention needs an agreement **[unverified]** | https://privacy.anthropic.com (articles "Is my data used for model training?", "How long do you store my organization's data?"), https://www.anthropic.com/legal/commercial-terms |
| **Google (Gemini API)** | Paid tier: yes. **Free tier: no**, content may be used to improve Google products **[unverified]** | Not by default: kept for a limited period for abuse monitoring (about 55 days) **[unverified]** | https://ai.google.dev/gemini-api/terms |
| **OpenAI API** | Yes by default since 2023 **[unverified]** | Not by default: kept up to about 30 days for abuse monitoring; zero data retention on approval for eligible customers **[unverified]** | https://platform.openai.com/docs/guides/your-data |

**Reading**: on these sources, **no provider meets "not kept" with its default terms**. Each keeps
inputs for a limited time for abuse monitoring. Zero retention needs an agreement or an approval that
a student project may not get. "Not used for training" is met by the paid tiers (Azure verified; the
others unverified). Hence plan.md **D2**: Med decides whether a short, abuse-monitoring-only retention
counts as "kept". If it does, B and C need a zero-retention agreement or are out, and A is the only
option that meets FR-024.

### Option C: hybrid, where the AI finds rows and our geometry makes the spaces

The vision model returns only **rows** of spaces:
- the two end points of the row's front edge (image pixels);
- the row depth (the length of a space);
- the number of spaces;
- the angle (90°, 60°, 45° or 0°, as in auto-fill).

The server turns each row into rotated rectangles with the row geometry of 002's auto-fill
(`Parkiny.Shared/ParkingBuilder/AutoFill.cs`: N spaces sharing a row evenly at an angle). The
suggestions are then regular and aligned, and the count per row is easy to correct.

**Accuracy** (to measure, R8):
- A row is a large, regular object. One parking has about 2–10 rows instead of 20–100 small boxes, so
  the model has much less to localise **[reasoned, unverified]**.
- The usual errors become one per row: the count off by 1–2, or the end points slightly short. Inside
  a row the shapes are exact.
- Rows that bend, or spaces of mixed sizes in one row, come out as a straight even row. The Owner
  adjusts them, or ignores and draws them by hand.

**Cost**: the same call as B, with a smaller output (a few rows instead of every space): about **$0.01
per detection** **[unverified]**.

**Setup effort**: low to medium. B's HTTP client and prompt, plus a row-to-spaces expansion that reuses
002's auto-fill maths and its size guards (ratio 1:1.5–1:3, 20-unit minimum, B6), all in pure,
unit-tested C# (about 2–3 days).

**Offline demo risk**: the same as B.

**Fit with FR-024**: the same as B (same providers). Option C could later run on a local row model
instead, if one is trained.

### Comparison

| | A. On-device YOLO OBB | B. Vision API, spaces | C. Hybrid, rows + our geometry |
|---|---|---|---|
| Expected accuracy | High **if** trained on enough labelled aerial tiles; unknown until trained | Low to medium: counts and shapes uneven (to measure) | Medium to high for straight rows: exact shapes in a row, count ±1–2 per row (to measure) |
| Cost | €0 per detection; training on free/cheap GPU | ~$0.01–0.05 per detection **[unverified]** | ~$0.01 per detection **[unverified]** |
| Setup effort | **High**: 10–40 h labelling, ~1 day of GPU runs, ~300–500 lines of C# pre/post-processing, AGPL question | **Low**: ~1–2 days | **Low to medium**: ~2–3 days, reuses 002 auto-fill |
| Offline demo risk | **Lowest**: runs in the API, no network | High: needs internet, key, quota | High: same as B |
| FR-024 | **Met**: the image never leaves Parkiny; no FR-023 notice | Training: met on paid tiers. "Not kept": **not met by default terms** (D2) | Same as B |
| New dependencies | ONNX Runtime, image library (resize), model file (~10–30 MB) | None (HttpClient) | None (HttpClient) |

### Recommendation (Med decides)

**Option C, behind a technique-neutral `ISpaceDetector` (R2)**, provided Med reads FR-024 as
allowing short abuse-monitoring retention (D2).
- It gives the most usable suggestions for the least work: regular, aligned spaces that the Owner
  fixes per row.
- It reuses tested 002 code.
- It costs cents.
- Its demo risk is covered by the fallback (FR-015) and by the evaluation (R8), which shows real
  results recorded beforehand.
- The evaluation runs B's prompt on the same 5 images at almost no extra cost, so the choice between B
  and C rests on measured numbers.

If Med reads FR-024 strictly (no retention at all), C and B need a zero-retention agreement. Without
one, **option A is the only compliant option**: budget the labelling and training (about 2 person-weeks
in all) and settle the AGPL question first.

The provider for B or C is a second choice (D3). Choose it once the [unverified] terms above are
checked. Gemini's free tier is excluded, because it may use content for training.

## R2. One detector interface, whatever the technique

- **Decision**:
  - The API depends on `ISpaceDetector` (contracts/detector.md). It takes the stored image and returns
    rotated rectangles in **image pixels**, or `Unavailable`. It also says whether it sends images
    outside (`SendsImageOutside`, for FR-023).
  - Implementations:
    - `UnavailableSpaceDetector`, the default when nothing is configured, so the fallback always
      works;
    - the chosen one (`OnnxSpaceDetector`, `VisionSpaceDetector` or `RowVisionSpaceDetector`);
    - a test fake, registered only in the test host and never in the app.
- **Rationale**: the spec is technology-neutral. Everything else (storage, endpoints, overlap filter,
  acceptance, UI) stays the same whatever D1 is. Tests run without network or model.
- **Alternatives**: a client-side detector in the browser (WASM/WebGPU model). Rejected: a big download
  for every Owner, and it cannot hold an API key.

## R3. Where the geometry runs

- **Decision**:
  - The server returns suggestions in image pixels.
  - The client turns them into board units with the image's current placement (FR-006: "where they
    appear in the image as currently lined up").
  - The client then applies the overlap filter (R5) and builds the accepted spaces (R6).
  - All of this is pure C# in `Parkiny.Shared/ParkingBuilder`, unit-tested, like auto-fill (002 B6).
- **Rationale**: the client holds the current placement and the unsaved layout. The server never has
  to know the drawing, and accepted spaces reach it as ordinary spaces through the existing layout
  save (FR-011, 002 contracts/api.md).
- **Alternatives**: filtering on the server. Rejected: it would need the live, possibly unsaved,
  layout.

## R4. Storing the level image

- **Decision**:
  - A table `builder.LevelImages` with **one row per level** holds the bytes (`varbinary(max)`, at most
    10 MB), the content type, the pixel size, the placement (centre X/Y in board units, scale in board
    units per pixel, rotation) and `Hidden`.
  - Opacity is fixed at 50 %, not stored.
  - Uploads are checked by magic bytes (PNG `89 50 4E 47`, JPEG `FF D8 FF`) and by size, not only by
    the file name or content type. The pixel size is read from the header.
  - JPEG EXIF orientation is applied when the image is read for detection.
- **Rationale**:
  - The stack has SQL Server only (constitution): no new storage service.
  - Images are read only by their Owner (FR-005), are rare, and are at most 10 MB each.
  - The row is deleted with its level, and is removed with a never-published parking by the same
    transaction (data-model.md).
- **Alternatives**:
  - Files on disk or blob storage: new infrastructure, plus a second place to keep consistent with
    the database.
  - Storing the image in the browser only: lost on another computer, against "belongs to the level".

## R5. Overlap filter (FR-013)

- **Decision**:
  - A suggestion and an existing space are both rotated rectangles, so both are convex quadrilaterals.
  - Their intersection area is computed by clipping one polygon with the other (Sutherland–Hodgman),
    then the shoelace formula.
  - The suggestion is hidden when that area is more than 30 % of the space's area or more than 30 % of
    its own area. Exactly 30 %, and zero area (touching edges), keep it shown.
  - A bounding-box pre-check skips far pairs. That is enough for 300 spaces × 100 suggestions.
- **Rationale**: exact, small and testable. It extends `ShapeGeometry`.
- **Alternatives**: centre-in-rectangle tests (wrong for partial overlaps), and IoU (Med's rule is per
  area, not IoU).

## R6. Accepting suggestions (FR-011, FR-012)

- **Decision**:
  - An accepted suggestion becomes a `SpaceDto`:
    - Standard, in service;
    - the zone whose rotated rectangle contains its centre (first by drawing order if zones overlap);
    - the zone's next free code (002 B7, the codes from `ParkingDetails.spaceCodes` and the level), or
      the next loose code P01, P02…
  - "Accept all" builds every space first, then pushes **one** entry on the builder's undo stack.
  - The normal autosave saves the level (002 B3).
- **Rationale**: the same rules as hand-drawn spaces (002). One undo entry meets FR-012.
- **Alternatives**: a server endpoint to accept. Rejected: it would bypass the editor's undo and
  autosave.

## R7. Slow detection and cancelling (FR-015, FR-016, Q5)

- **Decision**:
  - The client calls `POST …/image/detect` with a cancellation token:
    - at **10 s** it shows the "taking longer than usual" line with "Annuler";
    - at **60 s** it cancels and shows « La détection a pris trop de temps ».
  - The server gives the detector **55 s**, then returns `detection_timeout` (504), so a server-side
    timeout reaches the client before its own limit.
  - Cancelling aborts the request. ASP.NET's `RequestAborted` cancels the outgoing call.
  - At most one detection per Owner runs at a time: a second one while one runs is `409
    detection_running`.
  - Drawing stays usable because the call is asynchronous (FR-016).
- **Rationale**: Med's Q5 answer, with a server margin so the message is the right one.
- **Alternatives**: background jobs with polling. Rejected: more moving parts for one call of under a
  minute.

## R8. Evaluation on 5 Tunisian parkings

See [validation.md](validation.md). In short:
- 5 real aerial images of parkings in Tunisia, chosen for variety;
- spaces counted by hand before running any detector;
- every option that can run is evaluated on them: B and C with the same provider, and A only if it
  is trained.
- Measures:
  - spaces found correctly (true positives, judged by eye with a fixed rule);
  - wrong suggestions;
  - missed spaces;
  - precision and recall;
  - count error;
  - time to an answer;
  - Owner time to a finished level (SC-001: under 2 minutes for about 20 spaces).
- No result is written before it is measured.

## R9. What the client shows and when

- **Decision**:
  - The left panel's "ASSISTANT" card (mockup 5) opens the image controls: upload, "Ajuster l'image"
    (move, scale and rotate handles), show/hide, replace, remove, and "Détecter".
  - The FR-023 notice line sits above "Détecter" when `GET /api/builder/detection` says
    `sendsImageOutside`.
  - The image is not hit-testable outside "Ajuster l'image" (FR-002).
  - Suggestions are an SVG layer above the layout, in the AI colours. The header shows the counts and
    "Accepter" / "Ignorer". Selecting one suggestion shows its own accept/ignore and the
    move/resize/rotate handles (FR-010).
  - The warnings of FR-021 use `ConfirmDialog` (design.md "Confirmations"). The browser prompt of
    FR-022 is a `beforeunload` handler, set only while suggestions wait.
  - Leaving the builder through the app is caught with `NavigationManager.RegisterLocationChangingHandler`.
- **Rationale**: it reuses 002's canvas, handles, dialog and JS module. No new client library.
