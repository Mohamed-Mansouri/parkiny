# Validation: AI Space Detection (M1)

Two parts:
1. **Evaluation of the detection technique** on 5 real Tunisian parkings (research.md R8). Run it
   before D1 is final if possible, and again on the built feature.
2. **Feature validation** (browser checks and quickstart scenarios). Filled in when the feature is
   built, like 002's validation.md.

No result below is filled in until it is measured.

## 1. Evaluation on 5 Tunisian parkings

### Images

5 satellite screenshots of real parkings in Tunisia, **provided by Med** (P-0082) in
`specs/003-ai-space-detection/eval/`:

| # | Parking | File | Size (px) | Imagery source and date | Hand count |
|---|---|---|---|---|---|
| 1 | Tunisia Mall, Les Berges du Lac 2 (Tunis) | *to come* | | | |
| 2 | Carrefour La Marsa | *to come* | | | |
| 3 | Tunis-Carthage airport parking | *to come* | | | |
| 4 | ESPRIT, Ghazela campus (Ariana) | *to come* | | | |
| 5 | Mall of Sousse | *to come* | | | |

- **Attribution**: the imagery attribution stays **visible in each screenshot** (Med, P-0082). The
  screenshots are not cropped or edited in a way that removes it.
- **Use**: test images only (FR-024): they are used for this evaluation and the demo, nothing else.
- **Size**: each image is resized to a common long side (1600 px, the detection copy's size, R10)
  before any run, so the runs see the same input. The table records the original size.
- The 5 places were chosen by Med. With the results, note which hard cases they cover (angled spaces,
  most spaces under cars, faded paint or tree shadows) and which none of them covers.

### Ground truth (by hand, before any detector runs)

- **Med counts the spaces by hand** on each image (P-0082), **occupied ones included**, and writes the
  count in the table above ("Hand count"). He marks each counted space on a copy of the image (a dot per
  space), so suggestions can be matched to spaces.
- Any rule used while counting is written down here, e.g. "a motorbike bay is not a space" or "a
  space cut by the image edge counts if more than half is visible".

### Runs

- Option C (chosen by Med) is run on all 5 images, at least 3 times each, through `claude -p` with
  the row instruction of contracts/detector.md: vision models vary between calls, and the spread is
  reported.
- B's "every space" prompt runs once per image through `claude -p`, for comparison only. A is rejected
  (Med, P-0081).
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

Each option gets its **mean precision, mean recall, mean |count error|** over the 5 images and its
**slowest answer**. SC-001 (under 2 minutes for about 20 spaces) is checked on the image closest to 20
spaces.

**Reading the results** (threshold confirmed by Med, P-0082): Med has chosen C. The numbers show how
well it does and how it compares with B's prompt. **Action is needed if C finds fewer spaces than B
(C's mean recall under B's), or if under 80 % of its suggestions are right (C's mean precision under
0.8).** If either is missed, Med gets the numbers and proposed fixes (e.g. tuning the row instruction,
a smaller detection copy, or B's prompt for some images) before anything changes. The numbers are
reported in any case.

### Results

*Not measured yet.*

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
| US3 + US4 (PARK-116, PARK-117) | P-0085 | 968 passed, 0 failed, 1 skipped (opt-in real `claude -p` test), Release | Waiting for Med: quickstart 9–12 |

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
