# Validation: AI Space Detection (M1)

Two parts:
1. **Evaluation of the detection technique** on a real Tunisian parking (research.md R8), **limited to
   one image** (Med, P-0087).
2. **Feature validation** (browser checks and quickstart scenarios). Filled in when the feature is
   built, like 002's validation.md.

No result below is filled in until it is measured.

## 1. Evaluation on one Tunisian parking

### Images

**The evaluation is limited to one image** (Med, P-0087): there will be no other eval images. The plan
was 5 satellite screenshots of Tunisian parkings (P-0082); the one Med provided, in
`specs/003-ai-space-detection/eval/`, is:

| # | Parking | File | Size (px) | Imagery source and date | Hand count |
|---|---|---|---|---|---|
| 1 | Géant, Tunis City | `1-tunis-city-geant.jpg` | 955 × 575 | Google Maps satellite view, screenshot taken 2026-12-14, imagery © Google (attribution visible in the image) | not counted (measured evaluation is future work, P-0088) |

**What one image covers**: an open-air car park seen from above, mostly 90° spaces in long double rows
with two edge rows (Med's US2 check, P-0085). **Future work**, not evaluated (no image):
- angled spaces (60° or 45° rows);
- a full parking, most spaces under cars;
- an indoor plan (an underground or covered level: a photo of the evacuation plan, or the plan exported
  as an image);
- also faded paint and tree shadows, which this image doesn't test either.

So the numbers below say how option C does on this one kind of parking, not on Tunisian parkings in
general.

- **Attribution**: the imagery attribution stays **visible in each screenshot** (Med, P-0082). The
  screenshots are not cropped or edited in a way that removes it.
- **Use**: test images only (FR-024): they are used for this evaluation and the demo, nothing else.
- **Size**: each image is resized to a common long side (1600 px, the detection copy's size, R10)
  before any run, so the runs see the same input. The table records the original size.
- The image was chosen by Med; the hard cases it doesn't cover are listed above.

### Ground truth (by hand, before any detector runs)

- **Med counts the spaces by hand** on the image (P-0082), **occupied ones included**, and writes the
  count in the table above ("Hand count"). He marks each counted space on a copy of the image (a dot per
  space), so suggestions can be matched to spaces.
- Any rule used while counting is written down here, e.g. "a motorbike bay is not a space" or "a
  space cut by the image edge counts if more than half is visible".

### Runs

- Option C (chosen by Med) is run on the image 3 times through `claude -p` with the row instruction of
  contracts/detector.md: vision models vary between calls, and the spread is reported.
- B's "every space" prompt runs once through `claude -p`, for comparison only. A is rejected
  (Med, P-0081).
- **How**: `pwsh -ExecutionPolicy Bypass -File tools/claude-eval.ps1` on the demo machine, signed in to
  Claude Code (P-0087). It uses the detector's own prompt and lock-down flags (a test keeps them in
  step), times each run and writes the outputs and a `summary.txt` to `eval/runs/<time>/` in the repo.
  The build session can't run `claude` itself, so Med runs it.
- Only test images are used (FR-024).
- Each run is on an empty level with the image placed at a fixed placement, so the overlap filter
  hides nothing.

### Measures per image and run

| Measure | How |
|---|---|
| Suggestions (S) | Number returned |
| Correct (TP) | A suggestion is correct when its centre lies on a hand-marked space **and** no other suggestion was already matched to that space. Judged on an overlay of suggestions and the marked copy |
| Wrong (FP) | S − TP |
| Missed (FN) | Hand count − TP |
| Precision | TP / S |
| Recall | TP / hand count |
| Count error | (S − hand count) / hand count, signed |
| Shape quality (C, and A/B on correct ones) | Share of correct suggestions an Owner would accept unchanged; judged by eye with one rule: "the rectangle covers the painted space with no side off by more than about a quarter of the space width" |
| Time to answer | From the click to the suggestions (s); max over the runs |
| Owner time to a finished level | One run per image in the app: detect → review → accept → fix by hand until the level matches the ground truth. Compare with drawing the same level by hand (or with 002 auto-fill) |

Each option gets its **precision, recall, |count error|** (C: the mean over its 3 runs) and its
**slowest answer**. SC-001 (under 2 minutes for about 20 spaces) is checked on the image closest to 20
spaces.

**Reading the results** (threshold confirmed by Med, P-0082): Med has chosen C. The numbers show how
well it does and how it compares with B's prompt. **Action is needed if C finds fewer spaces than B
(C's mean recall under B's), or if under 80 % of its suggestions are right (C's mean precision under
0.8).** If either is missed, Med gets the numbers and proposed fixes (e.g. tuning the row instruction,
a smaller detection copy, or B's prompt for some images) before anything changes. The numbers are
reported in any case.

### Results

**The measured evaluation was not run (Med, P-0088).** What there is, on `1-tunis-city-geant.jpg`, is
**Med's manual result from the US2 browser check** (P-0085), judged by eye, with no hand count:
- **all the double rows and both edge rows were found**, and the spaces sit on the painted lines;
- **about 300 spaces were suggested** (Med's run accepted 308, codes P1–P308; the T001 spike's answer on
  the same image held 28 rows of 294 spaces);
- **small offsets**: in some double rows the two halves are slightly offset; at the top left a few rows
  overlap their neighbours.

So option C works on this kind of parking (open air, 90° double rows), well enough for the demo. It is
not a measured result: precision and recall are unknown.

**Future work** (with the image cases listed under "Images"): the measured evaluation, i.e. Med's hand
count, C × 3 runs and B × 1 through `tools/claude-eval.ps1` (kept for it; `EvaluationScriptTests` keeps
its prompt and flags in step with the detector), and the tables below (precision, recall, count error,
time, Owner time to a finished level).

| Image | Hand count | Option | Run | S | TP | FP | FN | Precision | Recall | Count error | Accepted unchanged | Time (s) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| | | | | | | | | | | | | |

| Option | Mean precision | Mean recall | Mean \|count error\| | Slowest answer (s) | Owner time vs by hand |
|---|---|---|---|---|---|
| | | | | | |

## 2. Feature validation

*Filled in as the feature is built:* quickstart scenarios 1–18 (FR and EN), the automated test run,
and Med's browser checks, with the prompt where each was checked (as in 002).

| Step | Prompt | Automated tests | Browser check |
|---|---|---|---|
| Setup & Foundation + US1 (PARK-113, PARK-114) | P-0082 | 844 passed, 0 failed (Release and Debug) | **OK** (Med, P-0085) |
| T001 spike round 2 (PARK-113) | P-0084 | – | Med ran it: all 3 variants see the image, read and Bash lock-down PASS; notools-at chosen (research.md R10) |
| US1 change: free rotation, Shift = 15°, angle field (PARK-114) | P-0084 | in the US2 run below | **OK** (Med, P-0085) |
| US2 (PARK-115) | P-0084 | 936 passed, 0 failed, 1 skipped (opt-in real `claude -p` test), Release | **OK** on `eval/1-tunis-city-geant.jpg` (Med, P-0085; screenshot saved by Med, see below) |
| US3 + US4 (PARK-116, PARK-117) | P-0085 | 968 passed, 0 failed, 1 skipped (opt-in real `claude -p` test), Release | **OK** (Med, P-0087) |
| Changes after the US3 + US4 check: free rotation of suggestions (Shift = 15°), exact angle kept; upload help for covered levels | P-0087 | in the Polish run below | **OK** (Med, P-0088): help line, free rotation with Shift snap, accepted angle kept, hand-drawn spaces in 15° steps |
| Polish (PARK-118): matrix (T059), security pass (T060), performance (T061), evaluation script (T062), design.md + README (T063) | P-0087 | 995 passed, 0 failed, 1 skipped (opt-in real `claude -p` test), Release | **OK** (Med, P-0088): T064 at 1536 × 730, 1024 and 768 px, quickstart 1–18 in FR and EN; design.md and README reviewed. T062: manual result only (part 1) |

### US2 browser check on `eval/1-tunis-city-geant.jpg` (Med, P-0085)

- Detection works: **all the double rows and both edge rows are found**, and the spaces sit on the
  painted lines.
- Med saved a screenshot of the result for this file; it is kept by Med (not in the repo).
- The 2 rules decided in P-0084 stay (Med, P-0085): at most 2 detections at once, all Owners together
  (a full cap gives `503 detection_unavailable`), and a suggestion not wholly on the board is dropped and
  not counted.

**Observations for the evaluation** (part 1; recorded, not fixed now):
- in some double rows the two halves are slightly offset from each other;
- at the top left, a few rows overlap their neighbours;
- all the spaces are loose (codes P1–P308): no zone was drawn, so none gets a zone letter.

The spike's real answer on this image (T001 round 2, 28 rows, 294 spaces, 955 × 575 px) is the parser
test fixture `tests/Parkiny.Tests/Unit/ParkingBuilder/Fixtures/claude/spike-rows.json` (P-0085).
