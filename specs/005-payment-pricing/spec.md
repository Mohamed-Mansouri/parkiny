# Feature Specification: M3 Paiement & Tarification (rates, booking payment, receipts, refunds)

**Feature Branch**: `005-payment-pricing`

**Created**: 2026-12-17

**Status**: Draft

**Owner**: Mohamed Chaouachi (M3, see [OWNER.md](OWNER.md))

**Input**: User description (Med, P-0115): "Base rates (Owner): per parking and per space type (Standard /
PMR / Électrique), one price per hour in TND, set on a new « Tarifs » page of the Owner's parking. No
day/night, weekend or daily-cap rules in this MVP. M3 owns rates; M1 and M2 only read them through an M3
service. A parking can be published without rates, but can't be booked until it has them (M2 shows « Tarifs
non définis »). Changing a rate never changes the price of existing bookings. Price of a booking: hourly rate
× duration, by 15-minute steps, shown in M2's search results, parking page, booking confirmation, Mes
réservations and the booking detail. Payment happens at booking: confirming creates the booking « En attente
de paiement » with the space held; the Driver pays within 15 minutes; paid → « À venir » with the QR code;
unpaid after 15 minutes → « Expirée » automatically and the space is free again. Only paid bookings can be
checked in; pending ones count as future bookings for M1 while the hold lasts. Payment gateway,
ClicToPay-ready: a real ClicToPay (SMT Tunisia) gateway and a local simulator (default), chosen by
configuration, same flow for both; each payment has a reference and a status (Réussi / Refusé / Remboursé);
refunds go through the gateway. Receipt page that prints cleanly, FR/EN. Refunds: Driver cancels more than 2 h
before the start → full refund; less than 2 h → none; Owner cancels → always full refund; no-shows are not
refunded. « Mes paiements » for the Driver and a simple earnings view for the Owner (per parking, per day, per
month, paid minus refunded). Own data, amounts in TND with 3 decimals computed on the server only. AI part is
a separate later feature (008)."

## Context

- M3 owns rates, booking prices, payments, refunds and receipts (constitution I). It reads parkings, space
  types and Owners **through M1's services**, and bookings **through M2's services**; it never writes to their
  data. M1 and M2 read rates and prices **only through M3's services**. M3 keeps its data apart from M1 and
  M2 (its own storage area, like theirs), so the three modules merge without conflicts.
- This feature **changes M2's booking flow** (004): a confirmed booking is no longer final until it is paid.
  M2 keeps owning the booking and its status; M3 owns the payment and tells M2 when a booking is paid or
  refunded, through M2's services.
- The placeholder « Prix : fixé par M3 » / "Price: set by M3" shown by M2 (004) is replaced everywhere by the
  real price (or « Tarifs non définis » / "Rates not set").
- The UI follows `specs/design/design.md` (colors, fonts, `ConfirmDialog`, layout, 1536 × 730 target,
  usable down to 360 px) and is in French (default) and English, with all text from the resource files; the
  API returns codes, never UI text (constitution III). design.md already moved the « Tarif horaire (TND) »
  field out of the M1 builder: rates live on M3's « Tarifs » page.
- **Payment gateway**: Med chose ClicToPay (SMT, Tunisia) as the real provider. Its flow is: register an order
  (amount in millimes, order number, return and failure addresses) → send the Driver to the payment page
  ClicToPay returns → when the Driver comes back, ask ClicToPay for the order's status to confirm it. The
  real gateway can't be tried without merchant credentials and an allowed server address, so a **local
  simulator** with the same steps is the default; which one is used is a configuration setting. Merchant
  credentials are never stored in the repository.
- **No card data** ever passes through or is stored by Parkiny: card details are typed only on the gateway's
  page (ClicToPay) or, on the simulator's test page, in fields that are checked for their format in the browser
  and never sent, stored, logged or put in a URL (only the outcome, paid or refused, reaches the server).
- M3's AI feature (constitution IV) is a **separate later feature** (008, owner Mohamed Chaouachi). This spec
  is its non-AI fallback.

## Clarifications

### Session 2026-12-17

- Q: When a parking has an hourly rate for only some of its space types, which of its spaces can Drivers
  book? → A: Option A (P-0117): each space type stands on its own. Only spaces whose type has a rate can be
  booked; spaces of a type with no rate show « Tarifs non définis » / "Rates not set"; a parking with no rate
  at all shows « Tarifs non définis » in search and can't be booked.
- Q: The gateway confirms a payment after the booking's 15-minute hold has already expired. What should
  Parkiny do with that payment and booking? → A: Option A (P-0118): the late payment is always refunded in
  full, automatically; the booking stays « Expirée » (it is never revived, even if its space is still free),
  and the Driver sees a message saying the hold ran out and they were refunded.
- Q: When Parkiny has to refund a payment and the gateway's refund fails, what should happen to the
  cancellation and the refund? → A: Option A (P-0119): the cancellation always stands; the refund is retried
  automatically in the background and the Driver sees « Remboursement en cours » until it succeeds; a refund
  still failing 24 hours after the first try is listed for an Administrator.
- Q: On which day should payments and refunds count in the Owner's earnings view? → A: Option A (P-0120):
  payments count on the day they succeeded and refunds on the day they were made (Tunisia days), like a bank
  statement; past totals never change.
- Q: Do bookings awaiting payment count toward the Driver's limit of 3 upcoming or current bookings (004)?
  → A: Option A (P-0121): yes, a booking awaiting payment counts while its 15-minute hold lasts; expired and
  cancelled ones don't. There is no separate limit on pending bookings.

### Coverage summary (clarify done, P-0121)

| Category | Status |
|---|---|
| Functional scope and behavior | Resolved (Q1 partial rates, Q2 late payment, Q5 pending in the limit) |
| Domain and data model | Resolved (Q3 refund tries and last error, Q4 payment and refund days) |
| Interaction and UX flow | Clear (pending booking with time left and « Payer », receipt, « Remboursement en cours ») |
| Non-functional: performance | Clear (SC-001, SC-003) |
| Non-functional: security and privacy | Clear (gateway confirmation only, no card data, secret credentials, FR-037) |
| Integration and dependencies | Resolved (Q3 refund retries; ClicToPay and simulator behind one contract, FR-022–FR-024) |
| Edge cases and failure handling | Resolved (Q2 late payment, Q3 failed refund; duplicate payment, gateway down) |
| Constraints and tradeoffs | Clear (one hourly rate per type, full refunds only, no commission) |
| Terminology | Clear (« En attente de paiement », « Expirée », Réussi / Refusé / Remboursé) |
| Completion signals | Clear (SC-001–SC-010) |
| Misc / placeholders | Clear (no marker left) |

Outstanding (low impact, kept as documented defaults in Assumptions): the rate range 0,100–100,000 TND per
hour, and the « à partir de » price in search (lowest rated type with free spaces). Deferred to the plan: the
gateway contract and configuration key, M3's storage area, how the 15-minute expiry and refund retries run in
the background, and how M2's booking states are extended.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Owner sets the hourly rates of a parking (Priority: P1)

On their parking, the Owner opens a new « Tarifs » page and sets one price per hour in TND for each space
type the parking has (Standard, PMR, Électrique). Rates can be changed at any time; a change applies to new
bookings only.

**Why this priority**: without rates there is no price, so nothing can be paid or booked once this feature is
on. It is the base of every other story.

**Independent Test**: An Owner opens « Tarifs » for their parking, enters 2,500 TND for Standard and saves;
the page shows the saved rate; another Owner can't open or change it.

**Acceptance Scenarios**:

1. **Given** an Owner's parking with Standard and PMR spaces, **When** they open « Tarifs », **Then** they see
   one field per space type present in the parking (Standard, PMR; Électrique only if it has such spaces),
   each empty or with its current rate, in TND per hour with 3 decimals.
2. **Given** the « Tarifs » page, **When** the Owner enters a valid rate and saves, **Then** it is saved and
   shown; a message confirms the save.
3. **Given** a rate that is not a number, zero, negative, has more than 3 decimals or is above the maximum,
   **When** the Owner saves, **Then** it is refused with a message next to the field and nothing is changed.
   A field left empty clears that type's rate (data-model.md `Rates`; the type then shows « Tarifs non
   définis »).
4. **Given** a parking with existing bookings, **When** the Owner changes a rate, **Then** the prices of the
   existing bookings (pending, paid or past) don't change; only bookings created after the change use the
   new rate.
5. **Given** another Owner's parking, a Driver or a suspended Owner, **Then** the « Tarifs » page and its
   changes are refused by the server.
6. **Given** a published parking with no rate, **Then** it stays published and visible in search, but shows
   « Tarifs non définis » and can't be booked (US2).
7. **Given** a parking with Standard and PMR spaces and only a Standard rate, **Then** its Standard spaces can
   be booked and its PMR spaces show « Tarifs non définis » and can't be booked, until the PMR rate is set
   (clarification Q1).

---

### User Story 2 - Driver sees the price of a slot (Priority: P1)

Wherever M2 showed « Prix : fixé par M3 », the Driver now sees the price for the chosen slot: in the search
results, on the parking page, in the booking confirmation dialog, in « Mes réservations » and in the booking
detail.

**Why this priority**: the Driver must know what they will pay before confirming; it is the first visible
change of M3 for Drivers.

**Independent Test**: With a Standard rate of 2,000 TND/h, search 09:00–10:30: the parking shows 3,000 TND;
open it and choose a Standard space: the confirmation shows 3,000 TND.

**Acceptance Scenarios**:

1. **Given** a parking with rates, **When** the Driver searches a slot, **Then** each result shows the price
   of that slot (« à partir de 3,000 TND » when its free space types have different rates: the lowest of the
   types that have a rate and free spaces for the slot).
2. **Given** the parking page, **When** the Driver picks a space, **Then** the price of the slot for that
   space's type is shown before confirming, and the confirmation dialog repeats it.
3. **Given** a slot of 1 h 45 at 2,000 TND/h, **Then** the price is 3,500 TND (7 quarter-hours × 0,500 TND);
   a slot over midnight (22:00–01:30) is priced on its whole duration (3 h 30).
4. **Given** a parking without any rate, **Then** its search result shows « Tarifs non définis » instead of a
   price and it can't be booked. **Given** a parking where only some space types have a rate, **Then** its
   search result shows the price of the rated types, and on its page the spaces of an unrated type show
   « Tarifs non définis » and can't be chosen (clarification Q1).
5. **Given** a booking made earlier, **When** the Owner changes the rate, **Then** « Mes réservations » and
   the booking detail still show the price fixed when the booking was made.
6. **Given** French or English, **Then** amounts show 3 decimals and « TND » in the language's number format.

---

### User Story 3 - Driver pays for a booking within 15 minutes (Priority: P1)

The Driver confirms a booking as in 004; it is created « En attente de paiement » with the space held, and
the Driver goes to the payment page right away. Paid → the booking is « À venir » with its QR code and the
Driver sees the receipt. Payment refused → the Driver can try again while the hold lasts. Not paid within
15 minutes → the booking becomes « Expirée » by itself and the space is free again.

**Why this priority**: payment at booking is the core of M3 and changes M2's flow; without it a booking can't
reach « À venir ».

**Independent Test**: With the simulator, book a space, pay with a test card number and the code 0000: the booking is
« À venir » with a QR code and a receipt. Book another and enter another code (or « Annuler »): it stays pending with a
retry; wait 15 minutes (test clock): it is « Expirée » and its space is free.

**Acceptance Scenarios**:

1. **Given** a Driver confirming a booking on a parking with rates, **Then** the booking is created
   « En attente de paiement » with its price fixed, the space is held for that slot, and the Driver is sent to
   the payment page with the amount and the time left (15 minutes from the confirmation).
2. **Given** a pending booking, **When** the payment succeeds and Parkiny has confirmed it with the gateway,
   **Then** the booking becomes « À venir » with its QR code, the payment is « Réussi » with a reference, and
   the Driver lands on the receipt.
3. **Given** a pending booking, **When** the payment is refused (or the Driver comes back without paying),
   **Then** the payment is « Refusé », the booking stays pending, and the Driver sees a message and
   « Réessayer le paiement » while time is left.
4. **Given** a pending booking not paid 15 minutes after its confirmation, **Then** it becomes « Expirée »
   without any action, its space is free again for that slot, and it no longer counts in the Driver's 3
   bookings or as a future booking for M1.
5. **Given** a pending booking, **Then** « Mes réservations » shows it as « En attente de paiement » with the
   time left and « Payer », and no QR code.
6. **Given** a pending booking, **When** the Driver cancels it, **Then** it is cancelled at once and its space
   is free; nothing was paid, so nothing is refunded.
7. **Given** a pending, expired or cancelled booking, **When** the Owner tries to check it in (scan or
   typed code), **Then** it is refused with a message (« Réservation non payée » for pending ones).
8. **Given** the real gateway or the simulator (configuration), **Then** the Driver's steps, the 15-minute
   hold, the receipt and refunds behave the same way.
9. **Given** the Driver comes back from the payment page claiming success, **Then** Parkiny marks the booking
   paid only after the gateway itself confirms the payment; a forged or replayed return changes nothing.
10. **Given** a booking that became « Expirée », **When** the gateway then confirms a payment for it, **Then**
    the payment is refunded in full automatically, the booking stays « Expirée » (even if its space is still
    free), and the Driver sees « Le délai de 15 minutes était dépassé : votre paiement a été remboursé » /
    "The 15-minute hold had run out: your payment was refunded" (clarification Q2).
11. **Given** a Driver with 2 paid upcoming bookings and 1 awaiting payment, **When** they try to book again,
    **Then** it is refused with 004's 3-booking message; once the pending one expires or is cancelled they can
    book again (clarification Q5).

---

### User Story 4 - Receipt and « Mes paiements » (Priority: P2)

After paying, the Driver sees a receipt they can print: parking, space, slot, vehicle plate, amount,
payment reference and date. « Mes paiements » lists all their payments with links to the receipts.

**Why this priority**: proof of payment matters to the Driver, but the booking works without it.

**Independent Test**: Pay a booking; the receipt shows all its fields; printing it shows only the receipt;
« Mes paiements » lists it with its status and opens the same receipt.

**Acceptance Scenarios**:

1. **Given** a paid booking, **Then** its receipt shows the parking name and address, level and space code,
   date and times, vehicle plate, amount, payment reference, payment date and status « Réussi ».
2. **Given** the receipt, **When** the Driver prints it, **Then** only the receipt is printed (no menu, no
   buttons), on one page, in the chosen language.
3. **Given** a refunded booking, **Then** its receipt shows the refund (« Remboursé », amount and date).
4. **Given** « Mes paiements », **Then** the Driver sees their payments, newest first, with date, parking,
   amount, status (Réussi / Refusé / Remboursé, or « En cours » while the gateway hasn't settled it) and
   reference, and opens each receipt.
5. **Given** another Driver's receipt or payment, **Then** it is refused by the server.

---

### User Story 5 - Refunds on cancellation (Priority: P2)

A paid booking cancelled by the Driver more than 2 hours before its start is refunded in full; less than
2 hours before, it is not refunded. A paid booking cancelled by the Owner (004's cancel with a reason) is
always refunded in full. No-shows are not refunded.

**Why this priority**: refunds follow from cancelling, which already exists in 004; they must be right before
real money is involved.

**Independent Test**: Pay two bookings starting in 3 h and 1 h; cancel both: the first is « Remboursé », the
second is cancelled with no refund. Owner cancels a third paid booking: it is refunded.

**Acceptance Scenarios**:

1. **Given** a paid booking whose start is more than 2 hours away, **When** the Driver cancels it, **Then** the
   confirmation dialog says it will be refunded in full, the booking is cancelled, the gateway refunds the
   full amount and the payment becomes « Remboursé ».
2. **Given** a paid booking whose start is 2 hours away or less, **When** the Driver cancels it, **Then** the
   dialog says there is no refund, and after confirming the booking is cancelled with no refund.
3. **Given** a paid upcoming booking, **When** the Owner cancels it with a reason, **Then** the Driver is
   refunded in full whatever the time left.
4. **Given** a booking that ended without check-in (no-show), **Then** it is not refunded.
5. **Given** a refund, **Then** it shows on the booking (« Mes réservations », detail), on the receipt and in
   « Mes paiements ».
6. **Given** the gateway fails to refund, **Then** the cancellation still stands, the refund is retried
   automatically in the background, and the Driver sees « Remboursement en cours » until it succeeds
   (clarification Q3).
7. **Given** a refund still failing 24 hours after its first try, **Then** it is listed for Administrators
   (booking, Driver, amount, reference, last error code, number of tries), and it keeps being retried.

---

### User Story 6 - Owner's earnings (Priority: P3)

The Owner sees a simple earnings view: for each of their parkings, the amounts paid minus refunded, per day
and per month.

**Why this priority**: useful to the Owner, but nothing else depends on it.

**Independent Test**: Two paid bookings (3,000 and 2,000 TND) on one day and one refund of 2,000 TND: the
view shows 3,000 TND net for that day and that month.

**Acceptance Scenarios**:

1. **Given** an Owner with paid bookings, **When** they open « Revenus », **Then** they see, per parking,
   totals per day (for a chosen month) and per month (for a chosen year): paid, refunded and net.
2. **Given** a booking paid on 30 November and refunded on 1 December, **Then** the payment counts on
   30 November and the refund is subtracted on 1 December (Tunisia days); the November totals don't change
   after the refund (clarification Q4).
3. **Given** a filter on one parking, **Then** only that parking's totals show.
4. **Given** another Owner's parking or a Driver, **Then** their earnings are refused by the server.

---

### Edge Cases

- **Payment confirmed after the hold expired** (the Driver paid at the last second and came back late): the
  booking is already « Expirée » and its space may be taken; the payment is always refunded in full
  automatically, the booking stays « Expirée » even if the space is still free, and the Driver sees a
  message that the hold ran out and they were refunded (clarification Q2).
- **Two payments for one booking** (two tabs): only one successful payment is kept; any second success is
  refunded automatically.
- **Rate changed while a booking is pending**: the pending booking keeps the price fixed at confirmation.
- **Rate removed** (a space type cleared) or the parking's space types changed in M1: existing bookings keep
  their price; new bookings of that type show « Tarifs non définis » until a rate is set.
- **Overnight and long slots**: priced on their whole duration (up to 24 h, 004's limit), by 15-minute steps.
- **Rounding**: a quarter-hour of a rate with 3 decimals may give more decimals; the price is rounded to the
  millime, half up.
- **Owner cancels a pending booking** (004's day-view cancel): it is cancelled; nothing was paid, nothing to
  refund.
- **Driver suspended** while a booking is pending: they can't pay (shared core rules); the booking expires
  after 15 minutes. Paid bookings of a suspended Driver follow 004's rules; refunds still go through.
- **Gateway unreachable** when registering the payment: the Driver sees « Paiement indisponible, réessayez »;
  the booking stays pending and expires if never paid.
- **Owner marks a space « Hors service »** or unpublishes the parking: pending bookings count as future
  bookings (FR-018), so M1 refuses as for paid ones until they expire or are cancelled.
- **3-booking limit** (004): pending bookings count while held; expired and cancelled ones don't
  (clarification Q5).
- **The real gateway is configured without credentials**: the server fails at startup with a clear message
  naming the missing settings; the credentials must be added or the simulator selected.
- **Slot starting within its hold** (booked at 10:00 for 10:00–11:00): until it is paid the booking stays
  « En attente de paiement » even after its start, and check-in is refused as unpaid; once paid within the
  hold it follows 004 (current, then ended or no-show); unpaid, it expires at the end of the hold like any
  other.

## Requirements *(mandatory)*

### Functional Requirements

**Rates (US1)**

- **FR-001**: Owners MUST be able to set, for each of their parkings, one hourly rate in TND per space type
  present in the parking (Standard, PMR, Électrique), on a « Tarifs » page reached from the parking.
- **FR-002**: A rate MUST be a positive amount with at most 3 decimals, from 0,100 to 100,000 TND per hour;
  other values MUST be refused with a code the UI shows next to the field.
- **FR-003**: Only the parking's Owner MUST be able to read or change its rates on the « Tarifs » page; the
  server MUST refuse anyone else, using authorization policies (so suspended users are refused).
- **FR-004**: M1 and M2 MUST read rates and prices only through an M3 service; M3 MUST read parkings and space
  types only through M1's services.
- **FR-005**: A parking MAY be published without rates. Each space type stands on its own (clarification
  Q1): a space MUST be bookable only if its type has a rate in that parking; spaces of an unrated type MUST
  show « Tarifs non définis » / "Rates not set" and MUST be refused by the server if booked. A parking with no
  rate at all MUST show « Tarifs non définis » in search instead of a price; a parking with at least one rated
  type shows the price of its rated types (FR-009).
- **FR-006**: Changing or clearing a rate MUST NOT change the price of any existing booking.

**Price (US2)**

- **FR-007**: The price of a slot MUST be the hourly rate of the space's type × the slot's duration, counted
  in 15-minute steps (each step costs a quarter of the hourly rate), rounded to the millime (half up). Slots
  over midnight are priced on their whole duration.
- **FR-008**: Prices MUST be computed on the server only; the amount the client sends is never trusted.
- **FR-009**: M2 MUST show the price in the search results (the lowest price among the rated space types with
  free spaces for the slot, as « à partir de … » when types differ), on the parking page for the chosen space, in
  the booking confirmation, in « Mes réservations » and in the booking detail, replacing « Prix : fixé par
  M3 ».
- **FR-010**: A booking's price MUST be fixed when the booking is confirmed and stored with it; later rate
  changes don't affect it.
- **FR-011**: Amounts MUST be in TND with exactly 3 decimals, shown in the language's number format.

**Booking and payment (US3)**

- **FR-012**: Confirming a booking MUST create it « En attente de paiement » / "Awaiting payment", with its
  price fixed and its space held for the slot as for any active booking (004's overlap rules apply).
- **FR-013**: The Driver MUST be able to pay a pending booking until 15 minutes after its confirmation
  (server time). After that, the booking MUST become « Expirée » / "Expired" automatically, without any user
  action, and its space MUST be free again for that slot.
- **FR-014**: A booking MUST become « À venir » (paid; then current, ended or no-show as in 004) only after the
  gateway has confirmed the payment to the server; what the browser reports on return is never enough.
- **FR-015**: A refused or abandoned payment MUST leave the booking pending; the Driver MAY try again while
  the hold lasts.
- **FR-016**: Only paid bookings MUST be checked in; pending bookings (including those whose payment was
  refused), expired and cancelled bookings MUST be refused at check-in with a matching message.
- **FR-017**: A pending booking MUST count toward the Driver's 3 upcoming or current bookings (004) while its
  15-minute hold lasts; expired and cancelled ones MUST NOT. There is no separate limit on pending bookings
  (clarification Q5).
- **FR-018**: A pending booking MUST count as a future booking for M1 (004's check) while it is held.
- **FR-019**: Pending bookings MUST show in « Mes réservations » with the time left and « Payer », without a
  QR code; expired ones show in past as « Expirée ». The Owner's day view MUST show pending bookings as
  « En attente de paiement ».
- **FR-020**: A Driver MAY cancel a pending booking; it is cancelled at once with nothing to refund.
- **FR-021**: A payment confirmed for a booking that is no longer pending (expired, cancelled or already paid)
  MUST be refunded in full automatically. An expired booking MUST stay « Expirée » (it is never revived, even
  if its space is still free), and the Driver MUST see a message that the hold ran out and they were
  refunded (clarification Q2).

**Gateway (US3)**

- **FR-022**: Payments MUST go through one gateway contract with two implementations chosen by configuration:
  the real ClicToPay gateway and a local simulator (the default). The Driver's steps, the hold, receipts and
  refunds MUST be the same with both.
- **FR-023**: The ClicToPay gateway MUST register an order (amount in millimes, a unique order number, return
  and failure addresses), send the Driver to the payment page ClicToPay returns, and on return confirm the
  order's status with ClicToPay before marking the booking paid; it MUST support refunds. Its address defaults
  to ClicToPay's test environment; its merchant user name and password MUST come from secret configuration,
  never from the repository.
- **FR-024**: The simulator MUST follow the same steps with its own test payment page, laid out like the real hosted
  page (a narrow white panel on a light grey page, without the app's menu), in two steps. It shows the Parkiny logo and
  name, « Numéro de la commande » with the order reference, and a live countdown of the time left in the 15-minute hold
  (at zero the page shows the expired state). Step 1: a card number of 16 digits (spaces allowed), « Mois » and « Année »
  drop-downs, a 3-digit « Code de sûreté », « Le nom du détenteur », an optional « Adresse e-mail » (ticked by default,
  format-checked only), a visible line that it is a test page where no real card must be entered, and a button
  « Paiement {amount} ». Step 2 « Code de confirmation » (same panel): a 4-digit code, where only 0000 pays, and
  « Valider » / « Annuler » (any other 4 digits or « Annuler » is a refusal). Under the panel: « Paiement sécurisé » and
  neutral generic card marks (no third-party logo or name). Any well-formed test number is accepted. Its refunds are simulated.
- **FR-025**: Parkiny MUST NOT receive, show or store card data. The simulator's card number, month, year, security code, name, e-mail and
  code are checked for their format in the browser only: they MUST NOT be sent to the server, stored, logged or put in a
  URL; only the outcome (paid or refused) goes through the normal return.
- **FR-026**: Each payment MUST have a unique reference and a status: « Réussi » / "Succeeded", « Refusé » /
  "Declined" or « Remboursé » / "Refunded", plus when it was made and its amount. A payment the gateway has
  not settled yet shows « En cours » / "In progress" in « Mes paiements » (no receipt yet).

**Receipt and « Mes paiements » (US4)**

- **FR-027**: After a successful payment the Driver MUST see a receipt with the parking name and address,
  level and space code, date and times, vehicle plate, amount, payment reference, payment date and status;
  a refund adds its amount and date.
- **FR-028**: The receipt MUST print cleanly on one page (only the receipt, no menu or buttons), in French or
  English.
- **FR-029**: Drivers MUST have « Mes paiements »: their payments, newest first, with date, parking, amount,
  status and reference, each opening its receipt. Drivers MUST see only their own payments and receipts.

**Refunds (US5)**

- **FR-030**: A paid booking cancelled by the Driver more than 2 hours before its start MUST be refunded in
  full; at 2 hours or less, it MUST NOT be refunded. The cancel dialog MUST say which applies before the
  Driver confirms.
- **FR-031**: A paid booking cancelled by its parking's Owner (004's cancel with a reason) MUST always be
  refunded in full.
- **FR-032**: No-shows MUST NOT be refunded.
- **FR-033**: Refunds MUST go through the gateway's refund operation. If it fails, the cancellation MUST
  stand, the refund MUST be retried automatically in the background, and the Driver sees « Remboursement en
  cours » / "Refund in progress" until it succeeds (clarification Q3). A payment MUST be refunded at most
  once, however many times it is retried.
- **FR-033a**: A refund still failing 24 hours after its first try MUST be listed for Administrators on a
  « Remboursements en échec » / "Failed refunds" page (booking, Driver, amount, reference, last error code,
  number of tries); it keeps being retried until it succeeds (clarification Q3).
- **FR-034**: A refund MUST show on the booking, its receipt and « Mes paiements ».

**Earnings (US6)**

- **FR-035**: Owners MUST see, for their own parkings, totals paid, refunded and net (paid minus refunded),
  per day for a chosen month and per month for a chosen year, with a filter by parking. Payments MUST count
  on the day they succeeded and refunds on the day they were made, in Tunisia local time, like a bank
  statement; a later refund never changes an earlier day's totals (clarification Q4).
- **FR-036**: Owners MUST see only their own parkings' earnings.

**Cross-cutting**

- **FR-037**: Every M3 action MUST be authorized on the server using authorization policies: rates and
  earnings for the parking's Owner, payment, receipts and « Mes paiements » for the booking's Driver, the
  failed-refunds list for Administrators.
- **FR-038**: M3's data MUST be kept in its own storage area, separate from M1's and M2's.
- **FR-039**: All M3 UI text MUST come from the French and English resource files; the API returns codes.
- **FR-040**: All M3 pages MUST be usable from 360 px wide and look right at 1536 × 730.
- **FR-041**: The menu MUST get « Mes paiements » in the Driver group, « Revenus » in the Parking Owner group
  and « Remboursements en échec » in the Administrator group; « Tarifs » opens from each of the Owner's
  parkings (design.md, Layout).

### Key Entities

- **Rate** (owned by M3): a parking, a space type, an hourly amount in TND (3 decimals), when it was last
  changed and by whom.
- **Booking price** (owned by M3, linked to an M2 booking): the booking, the amount fixed at confirmation, the
  hourly rate and number of quarter-hours used.
- **Payment** (owned by M3): the booking and its Driver, the amount, the gateway used, the order number and
  reference, the status (Réussi / Refusé / Remboursé), when it was made; for a refund, its amount, date,
  whether it is still in progress, when it was first tried, the number of tries and the last error code
  (clarification Q3). No card data.
- **Booking** (owned by M2, changed through M2's services): gains the « En attente de paiement » and
  « Expirée » states and the payment deadline (the end of the 15-minute hold) of a pending booking.
- **Parking, Space type, Owner** (owned by M1 / shared core, read only).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A Driver goes from confirming a booking to seeing its receipt in under 1 minute with the
  simulator, in at most 5 actions (Confirmer, Payer on the payment page, then on the simulator's page « Payer » with
  the card details and « Valider » with the code).
- **SC-002**: 100% of prices in the tests match rate × duration by 15-minute steps to the millime, including
  slots over midnight and slots up to 24 hours.
- **SC-003**: 100% of pending bookings not paid 15 minutes after confirmation are « Expirée » within 1 minute
  after the deadline, and their spaces can be booked again.
- **SC-004**: 0 bookings reach « À venir » or can be checked in without a payment confirmed by the gateway
  (including forged or replayed returns from the payment page).
- **SC-005**: 100% of cancellations follow the refund rules (more than 2 h before → full, 2 h or less → none,
  Owner → full, no-show → none) in the tests.
- **SC-006**: Changing a rate changes the price of 0 existing bookings.
- **SC-007**: No Driver or Owner can see or change another person's rates, payments, receipts or earnings
  (checked for every endpoint by the authorization tests).
- **SC-008**: The receipt prints on one page with no menu or buttons, in French and in English.
- **SC-009**: Every M3 page has the same text keys in French and English, and works at 360 px with no
  horizontal scroll.
- **SC-010**: All existing M1 and M2 tests still pass, updated only where this feature changes M2's flow
  (pending state, price instead of the placeholder, check-in of unpaid bookings).

## Assumptions

- Times are in Tunisia local time; the server's clock decides "now", the 15-minute hold and the 2-hour
  refund limit ("more than 2 hours" means strictly more).
- Slots are already in 15-minute steps (004), so the price never needs partial steps.
- Rate limits 0,100 to 100,000 TND per hour are a sanity range chosen here; there is no price per day, no
  day/night or weekend rate and no daily cap in this MVP.
- In search results, the price shown is the lowest among the rated space types that have free spaces for the
  slot; the exact price shows once a space is chosen.
- Refunds are always full (no partial refunds or fees). Parkiny takes no commission; the Owner's earnings are
  simply what Drivers paid for their parkings, minus refunds. Payouts to Owners are outside Parkiny.
- The receipt is a page to view and print; there is no PDF file and no email.
- The simulator is for development and demos only; the real ClicToPay gateway is built and tested against
  recorded request/response examples, but not tried live (no merchant account in this project).
- A Driver may pay a pending booking from « Mes réservations » or from the payment page right after
  confirming.
- M2's 007 assistant and « Recommandé » badge are unchanged except that parkings that can't be booked
  (« Tarifs non définis ») are not recommended.
- Out of scope: the M3 AI feature (008), pricing rules beyond one hourly rate per space type, promotions and
  coupons, invoices with tax details, partial refunds and fees, saved cards, payouts to Owners, and payment by
  anyone other than the booking's Driver.
- Depends on: M1's parkings, space types and Owners (read through M1's services); M2's bookings, cancel and
  check-in (changed through M2's services); the shared core's users, roles, `ConfirmDialog` and layout.
