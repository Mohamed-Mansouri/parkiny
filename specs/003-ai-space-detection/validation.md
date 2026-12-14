# Validation: AI Space Detection (M1)

Two parts:
1. **Evaluation of the detection technique** on 5 real Tunisian parkings (research.md R8). Run it
   before D1 is final if possible, and again on the built feature.
2. **Feature validation** (browser checks and quickstart scenarios). Filled in when the feature is
   built, like 002's validation.md.

No result below is filled in until it is measured.

## 1. Evaluation on 5 Tunisian parkings

### Images

5 aerial images of real parkings in Tunisia, chosen to differ:

| # | Kind (planned) | Why |
|---|---|---|
| 1 | Large open surface lot, clear paint, 90° rows (e.g. a shopping centre) | The easy case |
| 2 | Lot with angled spaces (45° or 60°) | Angles other than 90° |
| 3 | Busy lot, most spaces under cars | Occupied spaces must still be found |
| 4 | Faded or partly missing paint, or shadows from trees | A hard case |
| 5 | A drone photo or a plan (not a satellite view), if one is available | The other image kinds of the spec |

- **Source**: own drone photos, Owner-supplied images, or imagery whose terms allow this use.
  Screenshots of map services may forbid it **[unverified]**: check the provider's terms first, or
  avoid them.
- **Storage**: the images are **not committed** to the repo unless their licence allows it. This file
  records each image's place, source and date, and its size in pixels.
- **Size**: each image is resized to a common long side (e.g. 2000 px) before any run, so the options
  see the same input.

### Ground truth (by hand, before any detector runs)

- One person counts every marked space on each image, **occupied ones included**, and marks each one
  on a copy of the image (a dot per space). The count and the marked copy are the ground truth.
- A second person recounts. When the counts differ, they settle it together, and the rule used is
  written down here, e.g. "a motorbike bay is not a space" or "a space cut by the image edge counts if
  more than half is visible".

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

**Reading the results**: Med has chosen C. The numbers show how well it does and how it compares with
B's prompt. If C's mean recall is under B's, or its precision is under 0.8, that is reported to Med
for a decision (e.g. tuning the instruction). The numbers are reported in any case.

### Results

*Not measured yet.*

| Image | Hand count | Option | Run | S | TP | FP | FN | Precision | Recall | Count error | Accepted unchanged | Time (s) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| | | | | | | | | | | | | |

| Option | Mean precision | Mean recall | Mean \|count error\| | Slowest answer (s) | Owner time vs by hand |
|---|---|---|---|---|---|
| | | | | | |

## 2. Feature validation

*Filled in when the feature is built:* quickstart scenarios 1–18 (FR and EN), the automated test run,
and Med's browser checks, with the prompt where each was checked (as in 002).
