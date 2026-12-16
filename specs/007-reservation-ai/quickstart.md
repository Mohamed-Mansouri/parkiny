# Quickstart: M2 AI search assistant

## Prerequisites

- The app runs as for 004 (`specs/004-reservations/quickstart.md`): SQL Server Express, Google sign-in,
  a Driver with at least one vehicle, a few published parkings (e.g. « Parking Tunis City »).
- For the real assistant: the Claude Code CLI signed in on the machine running the API (as 003), and in
  `src/Parkiny.Api/appsettings.Development.json` (not committed with secrets; there are none here):

  ```json
  "Assistant": { "Provider": "ClaudeCli", "ClaudePath": "claude", "TimeoutSeconds": 18, "MaxConcurrent": 2 }
  ```

  Without it the box is read-only and says the assistant is not on (scenario 6).
- Voice: Chrome or Edge, microphone allowed for `https://localhost:…`.

## Tests

```powershell
dotnet test Parkiny.sln -c Release                        # everything (fake assistant, no CLI needed)
dotnet test Parkiny.sln -c Release --filter "FullyQualifiedName~Assist|FullyQualifiedName~Recommendation"
```

## Evaluation with the real CLI (Med, SC-001)

```powershell
pwsh -ExecutionPolicy Bypass -File tools/assistant-eval.ps1
```

It runs the 16 sentences of `eval/sentences.json` with the app's prompt file and flags (prompt on stdin, fixed
day Monday 2026-12-14) and writes `specs/007-reservation-ai/eval/runs/<stamp>/`. Give Claude the folder name:
the `.out` files replace the hand-written fixtures in `tests/Parkiny.Tests/Unit/Bookings/Fixtures/assistant/` and the fixture
test reports SC-001.

## Browser scenarios (Med)

Sign in as a Driver, open « Trouver une place ».

1. **Sentence → form (US1)**: type « près de Tunis City demain à 9h pour 2 heures, place PMR », press
   « Analyser ». « Analyse… » shows; then the place line names Parking Tunis City, the date is tomorrow,
   09:00–11:00, « Place PMR » is ticked. No results until « Rechercher ».
2. **Hint**: « samedi soir à 20h » → Saturday 20:00, the end select is empty with « Précisez l'heure de fin »;
   « Rechercher » asks to complete the marked fields; pick an end → search works.
3. **My position (EN)**: switch to EN, type "near me tonight from 9 pm to 11 pm" → the browser asks for the
   position (as « Ma position »), today 21:00–23:00.
4. **Limits**: « le 30 janvier à 10h » → date empty with the 30-day hint; « pendant 30 heures demain à 8h » →
   end empty with the 24 h hint.
5. **Vehicle**: « avec ma moto » with no motorcycle → « Aucun véhicule de ce type dans vos véhicules »; with
   one → it is chosen. Open a parking: the booking page has that vehicle and « Place PMR » as on the form.
6. **Fallback**: with `Provider` `None` the box is read-only with its grey line and no microphone; with a wrong
   `ClaudePath` → « L'assistant n'est pas disponible… »; the form still searches.
7. **Slow**: (optional) a slow CLI shows the calm line after 5 s and stops at 20 s with its message.
8. **Voice (US2)**: in Chrome, press the microphone, speak; words appear while speaking; edit one; « Analyser ».
   EN toggle → English recognition. Refuse the microphone → the button disappears with one line. In Firefox
   the button is absent. The privacy line is under the box.
9. **Recommandé (US3)**: search with a place → the nearest parking with free spaces has « Recommandé » and
   « Le plus proche (x km) · n places libres »; tick « Place PMR » → a parking with a free PMR space wins and
   the line adds « places PMR libres »; without a place → most free spaces.
10. **Responsive**: at 1536 × 730 the box sits above the form and map without pushing the map out of view;
    at 360 px the box, its buttons, the hints, the new form fields and the badge wrap without horizontal
    scrolling.
