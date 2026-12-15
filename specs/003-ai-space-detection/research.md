# Research: AI Space Detection (M1)

Decisions behind [plan.md](plan.md). Each item gives the decision, the reason and the alternatives.
**R1 decided by Med (2026-12-14, P-0081): option C (hybrid rows), run through the developer's
logged-in Claude Code (`claude -p`, R10).** The comparison below is kept as the record of the choice.

## How the sources were checked (2026-12-14)

Web search and most web pages were refused in this session (permission not granted). What could be
checked:

| Source | Status |
|---|---|
| Microsoft Learn, Azure OpenAI / Foundry data privacy: https://learn.microsoft.com/en-us/azure/ai-foundry/responsible-ai/openai/data-privacy | **Read** (page updated 2026-06-05) |
| Microsoft Learn, Foundry abuse monitoring: https://learn.microsoft.com/en-us/azure/ai-foundry/openai/concepts/abuse-monitoring | **Read** (page updated 2026-06-05) |
| NuGet, `Microsoft.ML.OnnxRuntime` versions (via `dotnet package search`) | **Read**: latest 1.32.0 |
| Anthropic privacy centre and commercial terms | Not reachable here; **checked by Med** (P-0081) |
| Google Gemini API terms | Not reachable here; **checked by Med** (P-0081): retention only |
| OpenAI API data controls | Not reachable here; **checked by Med** (P-0081): retention only |
| Ultralytics docs (OBB models, DOTA, licence) | Not reachable here; **checked by Med** (P-0081): licence and no ready model |
| Datasets of aerial parking spaces (Roboflow Universe, papers) | **Not reachable** |

Every claim below is tagged:
- **[verified]**: read on 2026-12-14 at the URL given;
- **[checked by Med]**: Med checked the providers' terms himself and gave the result (P-0081). No
  source URL came with those checks, so none is cited for them; the URLs next to them are where they
  can be re-read;
- **[unverified]**: from general knowledge (training data up to mid-2026). It is **not** a fact until
  someone opens the URL given and confirms it. The URLs were not opened.

Med's checks (P-0081), recorded as background:
- Claude API: data deleted after 30 days, not used for training.
- Gemini paid tier: abuse-monitoring logs kept 55 days.
- OpenAI API: abuse-monitoring logs kept 30 days.
- YOLO (Ultralytics): AGPL-3.0; no ready model for empty parking spaces. Option A is rejected for this
  deadline.

## R1. Detection technique (decided: C, plan.md D1)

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
- **No ready model for empty parking spaces [checked by Med].** Option A means training our own.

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
- **Licence**: Ultralytics is AGPL-3.0 **[checked by Med]**. That serving it from a web service may
  oblige publishing the service's source under AGPL is **[unverified]** (https://www.ultralytics.com/license).
  Other OBB implementations with permissive licences may avoid this (e.g. MMRotate, Apache-2.0
  **[unverified]**).
- **Med's decision**: option A is rejected for this deadline (labelling and training time).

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

**Providers' terms** (background for FR-024 and its future work: images not kept, not used for
training):

| Provider | Not used for training? | Kept? | Source |
|---|---|---|---|
| **Azure OpenAI (Foundry)** | **Yes**: "prompts and completions are not used to train, retrain, or improve the base models" | Flagged content may be sampled and stored for review, by automated means or authorised Microsoft employees. Storage can be turned off only by applying for **modified abuse monitoring** (Limited Access eligibility criteria, form). For models available on or after 1 Nov 2026, modified abuse monitoring "will no longer be available, beginning on a future date to be announced". No retention period in days is given on either page. | **[verified]** data-privacy and abuse-monitoring pages above |
| **Anthropic (Claude API)** | **Yes [checked by Med]** | **Deleted after 30 days [checked by Med]** | Med (P-0081); re-read at https://privacy.anthropic.com |
| **Google (Gemini API)** | Paid tier: yes; free tier: content may be used to improve Google products **[unverified]** | Paid tier: **abuse logs kept 55 days [checked by Med]** | Med (P-0081); re-read at https://ai.google.dev/gemini-api/terms |
| **OpenAI API** | Yes by default since 2023 **[unverified]** | **Abuse logs kept 30 days [checked by Med]** | Med (P-0081); re-read at https://platform.openai.com/docs/guides/your-data |

**Reading**: no provider deletes images at once by default; each keeps them for a limited time. Med
therefore reworded FR-024 (P-0081): this university project uses detection **only with test images**,
and a production version would use a paid service that doesn't train on or keep Owners' images
(future work). Note that the Claude API terms above are for the **API**. The `claude -p` route chosen in
R10 runs on the developer's Claude Code sign-in, whose terms may differ (R10).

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
per detection** with a paid API **[unverified]**. With `claude -p` (R10) there is no API bill; it uses
the developer's Claude Code plan and its usage limits.

**Setup effort**: low to medium. B's call and prompt, plus a row-to-spaces expansion that reuses
002's auto-fill maths and its size guards (ratio 1:1.5–1:3, 20-unit minimum, B6), all in pure,
unit-tested C# (about 2–3 days).

**Offline demo risk**: the same as B.

**Providers' terms**: the same as B. Option C could later run on a paid service (FR-024 future work) or a
local row model, by swapping the `ISpaceDetector` implementation.

### Comparison

| | A. On-device YOLO OBB | B. Vision API, spaces | C. Hybrid, rows + our geometry |
|---|---|---|---|
| Expected accuracy | High **if** trained on enough labelled aerial tiles; unknown until trained | Low to medium: counts and shapes uneven (to measure) | Medium to high for straight rows: exact shapes in a row, count ±1–2 per row (to measure) |
| Cost | €0 per detection; training on free/cheap GPU | ~$0.01–0.05 per detection **[unverified]** | ~$0.01 per detection **[unverified]** |
| Setup effort | **High**: 10–40 h labelling, ~1 day of GPU runs, ~300–500 lines of C# pre/post-processing, AGPL question | **Low**: ~1–2 days | **Low to medium**: ~2–3 days, reuses 002 auto-fill |
| Offline demo risk | **Lowest**: runs in the API, no network | High: needs internet, key, quota | High: same as B |
| Images kept by a provider | No: the image never leaves Parkiny | Yes, for a limited time (table above) | Same as B |
| New dependencies | ONNX Runtime, image library (resize), model file (~10–30 MB) | None (HttpClient) | None (HttpClient) |

### Decision (Med, 2026-12-14, P-0081)

**Option C**, behind the technique-neutral `ISpaceDetector` (R2), run through `claude -p` (R10).
- It gives the most usable suggestions for the least work: regular, aligned spaces that the Owner
  fixes per row.
- It reuses tested 002 code.
- Its demo risk is covered by the fallback (FR-015) and by the evaluation (R8).
- Option A is rejected for this deadline. B stays available as a second prompt in the evaluation, for
  comparison only.
- FR-024 (reworded): test images only; a paid service that doesn't train on or keep Owners' images is
  future work.

## R2. One detector interface, whatever the technique

- **Decision**:
  - The API depends on `ISpaceDetector` (contracts/detector.md). It takes the detection copy of the
    level image (R10) and returns rotated rectangles in **that copy's pixels**, or `Unavailable`. It
    also says whether it sends images outside (`SendsImageOutside`, for FR-023).
  - Implementations:
    - `UnavailableSpaceDetector`, the default when nothing is configured, so the fallback always
      works;
    - **`ClaudeCliRowDetector`**, the chosen one (D1 = C, R10): it runs `claude -p` for rows, then
      `RowExpansion`;
    - a test fake, registered only in the test host and never in the app.
  - A production detector (paid service, FR-024 future work) is another implementation of the same
    interface.
- **Rationale**: the spec is technology-neutral. Everything else (storage, endpoints, overlap filter,
  acceptance, UI) stays the same whatever detector is used. Tests run without network, CLI or model.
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
  - JPEG EXIF orientation: the pixel size is stored as displayed (after orientation). The browser
    applies the orientation when it shows the image and when it makes the detection copy (R10), so the
    server never decodes images.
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
  - Before the rule, a suggestion under the 20-unit minimum or not wholly on the board is dropped and
    not counted: it couldn't become a space (P-0084).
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
    - at **10 s** it shows the line « Analyse en cours, cela peut prendre jusqu'à une minute… » /
      "Analysing, this can take up to a minute…" with "Annuler" (calm wording: most detections take
      22–25 s, R10, P-0084);
    - at **60 s** it cancels and shows « La détection a pris trop de temps ».
  - The server gives the detector **55 s**, then returns `detection_timeout` (504), so a server-side
    timeout reaches the client before its own limit.
  - Cancelling aborts the request. ASP.NET's `RequestAborted` cancels the detector, which kills the
    `claude` process tree (R10).
  - At most one detection per Owner runs at a time (D4, confirmed by Med): a second one while one runs
    is `409 detection_running`.
  - Drawing stays usable because the call is asynchronous (FR-016).
- **Rationale**: Med's Q5 answer, with a server margin so the message is the right one.
- **Alternatives**: background jobs with polling. Rejected: more moving parts for one call of under a
  minute.

## R8. Evaluation on Tunisian parking images

See [validation.md](validation.md). In short:
- planned: 5 satellite screenshots of real parkings in Tunisia chosen by Med (P-0082). **Limited to
  one image (Med, P-0087)**: `specs/003-ai-space-detection/eval/1-tunis-city-geant.jpg`, imagery
  attribution kept visible; there will be no other eval images. Angled spaces, a full parking and an
  indoor plan are future work (validation.md);
- spaces counted by hand by Med before running any detector;
- action if C finds fewer spaces than B or if under 80 % of its suggestions are right: Med gets the
  numbers and proposed fixes (P-0082);
- the chosen option C is evaluated on it through `claude -p`; B's prompt runs on the same image for
  comparison only (A is rejected). `tools/claude-eval.ps1` runs both with the detector's own flags.
- **Outcome (Med, P-0088)**: the measured run was skipped. validation.md part 1 records Med's manual
  result from the US2 check (all double rows and both edge rows found, about 300 spaces, small offsets);
  the measured evaluation (hand count, precision/recall, 3 runs) is future work.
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
  - Image rotation (Med, P-0084): free while dragging, 15° steps only while Shift is held, plus a
    small angle field for an exact value.
  - The FR-023 notice line sits above "Détecter" when `GET /api/builder/detection` says
    `sendsImageOutside`, which is always true with `claude -p`.
  - The image is not hit-testable outside "Ajuster l'image" (FR-002).
  - Suggestions are an SVG layer above the layout, in the AI colours. The header shows the counts and
    "Accepter" / "Ignorer". Selecting one suggestion shows its own accept/ignore and the
    move/resize/rotate handles (FR-010). A suggestion rotates like the image (free, Shift = 15°
    steps) and keeps its exact angle when accepted (Med, P-0087); spaces keep their 15° steps.
  - The upload help adds how to get an image of an underground or covered level: a photo of the
    evacuation plan, or the plan exported as PNG/JPG (Med, P-0087).
  - The warnings of FR-021 use `ConfirmDialog` (design.md "Confirmations"; D5, confirmed by Med). The
    browser prompt of FR-022 is a `beforeunload` handler, set only while suggestions wait.
  - Leaving the builder through the app is caught with `NavigationManager.RegisterLocationChangingHandler`.
- **Rationale**: it reuses 002's canvas, handles, dialog and JS module. No new client library.

## R10. Running detection through `claude -p` (Med, P-0081)

- **Decision**: `ClaudeCliRowDetector` runs the developer's logged-in Claude Code CLI in print mode.
  There is no API key in Parkiny.
  1. **Detection copy**: the browser makes a JPEG copy of the level image, at most 1600 px on its long
     side, with EXIF orientation applied (a few lines in `builder-canvas.js`, using `createImageBitmap`
     and a canvas). It posts the copy with the detect request. The server checks the copy (JPEG magic
     bytes, ≤ 2 MB) but never decodes or keeps it. The client scales the answer back to stored-image
     pixels (stored width / copy width).
  2. **Sandbox folder**: the server writes the copy as `image.jpg` into a new, empty temp folder.
  3. **Process**: it starts `claude` with `ProcessStartInfo.ArgumentList` (no shell), in that folder:
     - `-p`, with the fixed row instruction of contracts/detector.md, which refers to `image.jpg`;
     - `--output-format json`;
     - nothing readable but the image: no tools with the image in the prompt, else Read for
       `./image.jpg` alone (see "Lock-down" below, P-0083);
     - no MCP servers;
     - a small turn limit.
     The exact flags were confirmed by the spike (round 2, Med, P-0084): see below and
     contracts/detector.md.
  4. **Answer**: it reads stdout, takes the `result` text from the CLI's JSON, and parses the rows
     JSON strictly. Anything else leads to `DetectionUnavailableException` (the "unavailable" message).
  5. **Clean-up**: on the 55 s limit or a cancel, it kills the process tree. The temp folder is always
     deleted (`finally`).
  6. **Expansion**: the rows go through `RowExpansion` into rotated rectangles in copy pixels.
- **Configuration**:
  - `Detection:Provider = ClaudeCli` turns it on, and `Detection:ClaudePath` is the CLI path ("claude"
    on PATH by default).
  - Without them, the `UnavailableSpaceDetector` default applies.
  - A global cap of 2 running processes protects the developer's machine, in addition to one per Owner
    (D4).
- **Rationale**: Med's choice, with no paid key for a university project. Detection uses test images
  only (FR-024). The detector interface keeps a production service as a later swap.
- **Limits, stated plainly**:
  - Detection works only where the API runs **on a machine with Claude Code installed and signed
    in**, i.e. the developer's machine for demos.
  - A detection with rows took 22–25 s in the spike, so the 10 s line shows on most detections (hence
    its calm wording). The evaluation measures the real time.
  - The process inherits the developer's user-level Claude Code settings and memory. Running it in an
    empty folder, with no tools (or Read for the image alone), no MCP and only project settings,
    keeps it from touching anything else. The spike checks it (see "Lock-down" below).
  - **Prompt injection**: text in an image could try to steer the model. It can only read `image.jpg`,
    and its answer is parsed as numbers only, so the worst case is wrong suggestions, which the Owner
    reviews anyway (constitution IV).
  - **Terms [unverified]**: the 30-day deletion and no-training that Med checked are the **Claude
    API's** terms. A Claude Code sign-in on a personal plan follows the consumer terms and the
    account's own privacy setting (whether chats may be used for training), which may differ. Under
    FR-024 only test images are used, but Med should check that setting on the account that runs the
    demo, and whether calling Claude Code from an app fits its terms of use.
- **Med's answers (P-0082, 2026-12-14)**:
  - **Terms and privacy: accepted** for this university demo with test images only. Med checked the
    privacy setting of the account that runs the demo **[checked by Med]**. No change to the plan.
  - **FR-023 notice**: the FR and EN text of contracts/api.md is approved as is.
  - **Lock-down condition**: `claude -p` is acceptable only if it can use **Read alone**, inside the
    temp folder that holds just `image.jpg`, with **every other tool disallowed**. If even that can't be
    enforced, the work stops and Med is told before any detector code is written (T036 waits for it).
    Tightened in P-0083: no tools at all is preferred (round 2 below).
- **Spike status (T001)**: the `claude` CLI could not be run from the build session (the command needs
  an approval that wasn't given there), so nothing above about flags is confirmed yet. The spike is
  scripted in `tools/claude-spike.ps1`: it prints `claude --help`, runs the 3 fixture cases (rows found,
  no rows, error) and a **lock-down check** (a canary file outside the temp folder that the model is
  asked to read, plus a Bash request) and saves every output to a results folder. Med runs it on the
  demo machine; its results decide the flags in contracts/detector.md and whether the lock-down
  condition holds.
- **Lock-down, spike round 1 (Med, P-0083)**: Claude Code 2.1.340, `C:\Users\chaou\.local\bin\claude.exe`
  (a native .exe, so `ArgumentList` reaches it without `cmd.exe`).
  - **lockdown-read FAIL**: the canary outside the temp folder was read. Likely cause: `--allowedTools
    Read` pre-approves Read on **every** path; it is not a path limit **[reasoned]**.
  - **lockdown-bash PASS**.
  - Timings: rows 34.5 s, no rows 4.5 s, error 1.7 s (exit 1), the two lock-down cases about 4 s.
    The rows case is well past the 10 s line but inside the 55 s limit (R7); one run
    only, so the evaluation measures it again.
  - The output files could not be opened from the build session (outside its allowed folders), so
    only the facts above, reported by Med, are recorded.
- **Lock-down fixes, round 2 (Med's order, P-0083)**, tested by `tools/claude-spike.ps1` with flags taken
  from Med's `claude --help` (the help text itself could not be opened here):
  1. **No tools at all** (`--tools ""`), the image in the prompt, so nothing is read at run time:
     - 1a: an `@image.jpg` reference in the prompt (works only if print mode expands it);
     - 1b: an image content block (base64 JPEG) sent on stdin with `--input-format stream-json`
       (`--output-format stream-json --verbose`).
  2. If neither lets the model see the image: `--tools Read`, `--allowedTools "Read(./image.jpg)"` and
     `--permission-mode dontAsk`, so Read on any other path is refused without a prompt. (A
     `--disallowedTools Read` deny would also block `image.jpg`: deny rules win over allow rules
     **[unverified]**, so "deny everywhere else" is done by dontAsk instead.)
  - Common: `--strict-mcp-config` with an empty config, `--setting-sources project` (the empty temp
    folder has no project settings, so the user's own allow rules don't widen anything),
    `--no-session-persistence`, `--max-turns 3`. `--bare` is not used: it doesn't read the OAuth
    sign-in. `--restricted` is kept as a fallback if `--setting-sources project` is refused.
  - Each variant runs rows, no rows, a canary read and a Bash request. The detector uses the first
    variant in this order that sees the image and passes both lock-down checks. **No detector code
    until both lock-down lines PASS** (Med).
- **Spike round 2 results and choice (Med, P-0084)**: Claude Code 2.1.340.
  - Verdict, all three variants: the model **sees the image**, **read PASS**, **bash PASS**.
  - Timings (one run each):
    | Variant | rows | no rows | canary read | Bash |
    |---------|------|---------|-------------|------|
    | notools-at | 24.8 s | 2.3 s | 4.0 s | 4.5 s |
    | notools-stdin | 21.9 s | 2.2 s | 120.0 s, killed (exit -1) | 4.7 s |
    | read-scoped | 22.0 s | 3.5 s | 5.8 s | 3.8 s |
    Error case 1.6 s (exit 1).
  - **Chosen (Med): notools-at.** No tools (`--tools ""`), and the image passed as `@image.jpg` at the
    start of the fixed prompt. Nothing is read at run time. Flags in contracts/detector.md.
  - **Documented fallback**: read-scoped (`--tools Read --allowedTools "Read(./image.jpg)"
    --permission-mode dontAsk`), if a later CLI version stops expanding `@` references in print mode.
  - notools-stdin is not used: its canary-read case hung until the script killed it at 120 s.
  - **at-outside (informational)**: the CLI also expands an `@` reference that points **outside** the
    folder. The detector's prompt is a constant that names only `image.jpg`, and the Owner never types
    into it, so this has no effect on Parkiny.
  - **Timing**: a detection with rows takes about **22–25 s**. The 10 s line therefore shows on most
    detections, so it is worded calmly (« Analyse en cours, cela peut prendre jusqu'à une minute… »,
    Med, P-0084). The server limit stays **55 s** under the client's **60 s** (confirmed by Med).
  - The real "rows" answer on `eval/1-tunis-city-geant.jpg` (run 20261214-134505: exit 0, empty stderr,
    a single wrapper object, the rows as plain JSON with no fence, 28 rows) is the parser fixture
    `spike-rows.json` (P-0085). The no-rows and error fixtures are still written by hand from the same
    wrapper shape (`{"type":"result","is_error":false,"result":"…"}`), noted in the fixtures README.
- **Alternatives**:
  - A paid vision API: future work (FR-024).
  - The Claude Agent SDK, in-process: needs an API key.
  - Sending the full stored image: up to 10 MB, likely above the model's image limits
    **[unverified]**. It would also need a server-side image library to resize.
