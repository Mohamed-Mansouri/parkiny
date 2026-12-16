# Feature Specification: M2 AI search assistant (natural language, voice, recommendation)

**Feature Branch**: `007-reservation-ai`

**Created**: 2026-12-16

**Status**: Draft

**Owner**: Baha Eddine Trabelsi (M2, see [OWNER.md](OWNER.md))

**Input**: User description (Med, P-0108): "Natural-language search on « Trouver une place »: a search box
above the form where the Driver types a sentence in FR or EN (e.g. « près de Tunis City demain à 9h pour 2
heures, place PMR »). The API sends only the sentence to claude -p (no tools, text only, same lock-down,
timeouts and one request at a time per user as 003's detector) and gets back JSON fields: place (a parking
name/address, or "my position"), date, start time, end time, PMR wanted, vehicle (by type, e.g. "moto"). The
place is matched only against published parkings' names and addresses (no outside geocoding); "my position"
uses the browser location like the existing button. The search form is filled with those fields and stays
visible; the Driver checks or edits them, then runs the search. Fields Claude couldn't understand stay empty
with a short hint (« Précisez l'heure de fin »). Relative dates (« demain », « samedi », « ce soir ») are
resolved with Tunisia local time from the server clock; all 004 booking limits still apply (30 days ahead,
24 h max, opening hours). Fallback: if Claude is unavailable, slow (show « Analyse… » then a calm line after
5 s, stop at 20 s) or returns nothing usable, show a message and keep the normal form working. Voice input: a
microphone button in the search box using the browser's Web Speech API (SpeechRecognition), language from
the FR/EN toggle (fr-FR / en-US). The transcript appears in the box while listening; the Driver can edit it,
then it goes through the same natural-language search. Hide the button where the API isn't supported (e.g.
Firefox) or the microphone is refused. One line under the button: « La voix est transcrite par le service
vocal de votre navigateur (Google ou Microsoft). » No audio is sent to Parkiny's server. Recommendation: on
the results, the best option gets a « Recommandé » badge with a one-line reason built from data (distance,
free spaces for the slot, PMR match), no AI call. Text sent to Claude contains no personal data (no names,
emails, plates); only the Driver's sentence and today's date."

## Context

- This is M2's AI feature (constitution IV), after 004 like 003 after 002. It replaces the backlog idea of
  PARK-128 (« recommend the best parking and slot from predicted availability »): Med's scope (P-0108) is
  a natural-language and voice search assistant plus a data-based recommendation; nothing is predicted.
- The AI only **suggests field values**. They go into 004's search form, which stays the same and stays
  visible; the Driver checks them and runs the search; booking still needs the parking page and the
  Driver's confirmation. 004's form is the non-AI fallback (constitution IV).
- The AI runs as in 003: the developer's own signed-in Claude Code CLI (`claude -p`), no tools, no MCP
  servers, no saved session, run by the API process with a time limit (003 contracts/detector.md). It is
  off by default (`Assistant:Provider` = `None`); the box then says the assistant is not available and the
  form works as before.
- Voice is transcribed by the browser's own speech service (Chrome: Google; Edge: Microsoft). Parkiny's
  server receives only the text the Driver chooses to analyse.
- UI follows `specs/design/design.md`, FR (default) and EN from the resource files; the API returns codes.

## Clarifications

### Session 2026-12-16

Answered by Claude with the recommended option (autopilot run, P-0108); Baha reviews them.

- Q: What does a weekday name (« samedi ») mean when today is that weekday? → A: Option B (recommended):
  the next such day **after** today; « aujourd'hui », « ce soir », « tonight » mean today. A weekday never
  means a past day, and « samedi prochain » means the same as « samedi ».
- Q: Which parking does a place phrase pick when several names or addresses match? → A: Option A
  (recommended): the best word match on the parking's name, then its address (accents, case and
  punctuation ignored); a tie keeps the first by name. Its position becomes the search's place (the radius
  selector is kept). With no match the place stays empty with « Lieu non reconnu : choisissez-le sur la
  carte ».
- Q: What does the box do when the assistant is turned off on the server? → A: Option A (recommended): the
  box is shown read-only with one grey line « L'assistant n'est pas activé sur ce serveur : remplissez le
  formulaire. »; voice is hidden; the form works as in 004.
- Q: Which result is « Recommandé »? → A: Option A (recommended): only when at least two parkings have
  free spaces. Among those (and, when the Driver wants a PMR space, among those with a free PMR space if
  any): the nearest when a place was chosen, the one with the most free spaces otherwise; ties go to more
  free spaces, then the list order. The reason line names the facts used: distance, free spaces, PMR.
- Q: How do "PMR wanted" and "vehicle" reach the booking? → A: Option A (recommended): the search form
  gets a « Place PMR » checkbox and a « Véhicule » select (the Driver's vehicles). Both are kept in the URL
  and the booking page opens with « Place PMR » on and that vehicle chosen. A vehicle type the Driver has
  no vehicle of leaves the select empty with « Aucun véhicule de ce type dans vos véhicules ».

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Describe the search in a sentence (Priority: P1)

A Driver types « près de Tunis City demain à 9h pour 2 heures, place PMR » in the box above the search form
and presses « Analyser ». The form below fills in: place Tunis City (its parking), date tomorrow, 09:00 to
11:00, « Place PMR » ticked. The Driver checks the fields, changes the end to 11:30 and presses
« Rechercher ».

**Why this priority**: it is the feature's core; voice (US2) uses it.

**Independent Test**: with a fake assistant, type a sentence, see each field filled or hinted, then search.

**Acceptance Scenarios**:

1. **Given** a published parking « Tunis City » and today Monday 14 December, **When** the Driver analyses
   « près de Tunis City demain à 9h pour 2 heures, place PMR », **Then** the form shows that parking as
   the place, 15 December, 09:00–11:00 and « Place PMR » ticked, and no search runs until the Driver
   presses « Rechercher ».
2. **Given** « samedi soir à 20h » (no end), **When** analysed, **Then** date and start are filled and the
   end stays empty with « Précisez l'heure de fin ».
3. **Given** « near me tonight from 9 pm to 11 pm » in English, **When** analysed, **Then** the browser
   position is asked as with « Ma position », and today 21:00–23:00 is filled.
4. **Given** a sentence 40 days ahead or longer than 24 h, **When** analysed, **Then** the field that
   breaks the 004 limit stays empty with its hint; nothing else changes.
5. **Given** « avec ma moto », **When** the Driver has a motorcycle, **Then** the « Véhicule » select
   shows it; without one it stays empty with its hint.
6. **Given** the assistant is off, unavailable, slower than 20 s or answers nothing usable, **When** the
   Driver analyses, **Then** a short message says so and the form keeps working as in 004.
7. **Given** a sentence with an email address, a phone number or a plate, **When** analysed, **Then**
   those parts are replaced by « … » before the text leaves the server.

---

### User Story 2 - Say it instead of typing (Priority: P2)

In Chrome or Edge, the Driver presses the microphone in the box, says the sentence, sees the words appear
while speaking, fixes one word, then presses « Analyser ».

**Independent Test**: in a supported browser, dictate, edit, analyse; in Firefox the button is absent.

**Acceptance Scenarios**:

1. **Given** the language toggle on FR, **When** the Driver dictates, **Then** recognition uses fr-FR
   (en-US in English) and the transcript appears in the box while listening.
2. **Given** a browser without the Web Speech API, or a refused microphone, **Then** the microphone button
   is hidden (after a refusal, with a short line saying voice is off).
3. **Given** the box, **Then** a line under the button says « La voix est transcrite par le service vocal
   de votre navigateur (Google ou Microsoft). »; Parkiny's server never receives audio.

---

### User Story 3 - See which result is recommended (Priority: P2)

After a search, the best result carries a « Recommandé » badge and a one-line reason, e.g. « Le plus proche
(0,8 km) · 12 places libres · places PMR libres ».

**Independent Test**: seed parkings at known distances and free counts, search, check the badge and reason.

**Acceptance Scenarios**:

1. **Given** a place and three parkings with free spaces, **Then** the nearest is recommended with its
   distance and free spaces in the reason.
2. **Given** « Place PMR » ticked, **Then** a parking with a free PMR space wins over a nearer one without,
   and the reason says « places PMR libres ».
3. **Given** no place, **Then** the parking with the most free spaces is recommended.
4. **Given** fewer than two parkings with free spaces, **Then** no badge is shown.

### Edge Cases

- The answer is not JSON, has unknown fields' values or impossible dates (« 31 février »): those fields
  stay empty; if none is usable the Driver sees « Je n'ai pas compris : précisez ou remplissez le
  formulaire. ».
- A second « Analyser » while one runs: the button is disabled; the server also refuses a second request
  from the same Driver (`409 assist_running`).
- The Driver changes the form while the analysis runs: when the answer arrives it fills the fields it
  understood and leaves the others as they are (predictable: the answer always wins for its own fields);
  the Driver can edit again.
- Opening hours are not checked by the assistant: the search already lists only parkings open for the
  whole slot (004 FR-003).
- A sentence in another language or with no search meaning: nothing usable, message above.
- The recommendation uses only data already shown (distance, free counts); it is not a prediction.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: « Trouver une place » MUST show, above the search form, a box where the Driver types a
  sentence (1–300 characters) in French or English and presses « Analyser ».
- **FR-002**: The API MUST send to the assistant only the sentence and today's Tunisia date and weekday.
  Before sending, it MUST replace email addresses, phone numbers and Tunisian plates in the sentence by
  « … ». The Driver's name, email, vehicles and plates are never sent.
- **FR-003**: The assistant MUST run like 003's detector: `claude -p` with no tools, no MCP servers,
  project settings only, no saved session, a fixed prompt, in an empty temp folder, killed at the server
  limit (18 s); one analysis at a time per Driver (`409 assist_running`) and a global cap
  (`503 assist_unavailable`).
- **FR-004**: The answer MUST be read strictly as JSON with fields place, myPosition, day, start, end,
  durationMinutes, pmr, vehicle. A field with a value of the wrong kind or out of range is dropped (left
  empty), never guessed.
- **FR-005**: Days MUST be resolved by the server from its clock in Tunisia time: today (« aujourd'hui »,
  « ce soir », "tonight"), tomorrow, the day after tomorrow, a weekday (the next such day after today) or
  an explicit date (this year, or next year when already past).
- **FR-006**: Times MUST be rounded to the nearest 15 minutes. The end comes from the end time or from
  the duration; an end time earlier than the start ends the next day (as the form does).
- **FR-007**: The 004 limits MUST hold: start in the future, at most 30 days ahead, at most 24 h. A field
  that breaks one stays empty with its hint.
- **FR-008**: A place phrase MUST be matched only against the names and addresses of published parkings
  (clarification 2); "my position" MUST use the browser location like « Ma position ». No outside
  geocoding.
- **FR-009**: The form MUST be filled with the understood fields and stay visible; each field not
  understood shows a short hint. Nothing is searched or booked until the Driver presses « Rechercher » and,
  later, confirms a booking on the parking page.
- **FR-010**: The page MUST show « Analyse… » while waiting, a calm line after 5 s, and stop at 20 s with a
  message. When the assistant is off, unavailable, too slow or answers nothing usable, a message MUST say
  so and the form MUST work as in 004.
- **FR-011**: The box MUST have a microphone button using the browser's Web Speech API, language fr-FR or
  en-US from the language toggle, showing the transcript while listening; the Driver can edit it and then
  analyses it as typed text.
- **FR-012**: The microphone button MUST be hidden where the API is not supported or the microphone is
  refused, and the box MUST show « La voix est transcrite par le service vocal de votre navigateur (Google
  ou Microsoft). ». No audio is sent to Parkiny's server.
- **FR-013**: The search form MUST have a « Place PMR » checkbox and a « Véhicule » select (the Driver's
  vehicles); both are kept in the URL and carried to the parking page (PMR toggle on, vehicle chosen).
- **FR-014**: The search results MUST mark at most one parking « Recommandé » with a one-line reason built
  from the data (clarification 4); no AI call.
- **FR-015**: No assistant answer MUST ever create, change or cancel a booking: the analysis endpoint only
  returns suggestions.
- **FR-016**: Access: the analysis endpoint needs an active Driver (policy `Driver`) and the CSRF header.
- **FR-017**: All text in FR and EN from the resource files; the API returns codes.

### Key Entities

- **Search suggestion** (not stored): place (parking id, name, position, or "my position"), dates and
  times, PMR wanted, vehicle type, and the list of fields left empty with their reason.
- **Recommendation** (not stored): the recommended parking of a search and the facts behind it.

## Success Criteria *(mandatory)*

- **SC-001**: On the evaluation sentences (10 FR, 6 EN, [eval/sentences.json](eval/sentences.json)), at
  least 80 % of the fields are filled correctly or left empty with a hint, and no field is filled wrongly
  more than twice (measured by Med's run of `tools/assistant-eval.ps1`).
- **SC-002**: When the assistant is off, unavailable or slow, the Driver sees a message within 20 s and can
  search with the form.
- **SC-003**: No booking is ever created without the Driver's confirmation on the parking page (tested).
- **SC-004**: The box, the form and the badge are usable at 360 px and at 1536 × 730.

## Assumptions

- The developer's machine has the Claude Code CLI signed in, as for 003; the assistant is a university
  demo with test sentences.
- Speech recognition quality is the browser's; Parkiny only shows the text.
- No new table: nothing of the assistant is stored.
