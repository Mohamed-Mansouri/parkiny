# Data Model: M3 Paiement & Tarification

**Feature**: `005-payment-pricing` | **Date**: 2026-12-17 (P-0122)

M3's tables live in schema `payments`, mapped only by `PaymentsDbContext` (its own migrations and
`payments.__EFMigrationsHistory`). No foreign key to another schema: ids of parkings, bookings and users are
plain columns, read through their owners' services (constitution I). Amounts are integer **millimes**
(research.md R2). Times are UTC (`datetime2` / `datetimeoffset`), shown in Tunisia time.

## payments.Rates

One hourly rate per parking and space type (FR-001–FR-006, clarification Q1).

| Column | Type | Rules |
|---|---|---|
| `ParkingId` | `uniqueidentifier` | PK part 1; an M1 parking the Owner owns (checked on save) |
| `SpaceType` | `nvarchar(10)` | PK part 2; `Standard`, `Pmr`, `Electric` (M1's `SpaceType`) |
| `HourlyMillimes` | `int` | 100–100 000 (FR-002) |
| `UpdatedAt` | `datetimeoffset` | last save |
| `UpdatedBy` | `uniqueidentifier` | the Owner who saved |

- Saving the « Tarifs » form upserts the given types and deletes the types sent empty (a cleared rate makes
  that type unbookable, FR-005). Existing bookings are not touched (FR-006).

## payments.BookingCharges

The price of a booking, fixed when it is created (FR-010; decision D1).

| Column | Type | Rules |
|---|---|---|
| `BookingId` | `uniqueidentifier` | PK; an M2 booking |
| `DriverId` | `uniqueidentifier` | the booking's Driver (ownership checks without calling M2) |
| `ParkingId` | `uniqueidentifier` | for earnings per parking |
| `SpaceType` | `nvarchar(10)` | the space's type at booking time |
| `HourlyMillimes` | `int` | the rate used |
| `Quarters` | `int` | 1–96 |
| `AmountMillimes` | `int` | `(HourlyMillimes × Quarters + 2) / 4` (R2) |
| `CreatedAt` | `datetimeoffset` | |

Index: `IX_BookingCharges_Driver` (`DriverId`).

## payments.Payments

One row per payment attempt of a booking (a refused attempt stays as « Refusé »; a new try is a new row).

| Column | Type | Rules |
|---|---|---|
| `Id` | `uniqueidentifier` | PK; also the gateway `orderNumber` (32 hex chars) |
| `Reference` | `char(12)` | unique, shown to the Driver (`PK-` + 9 random base-32 characters) (FR-026) |
| `BookingId` | `uniqueidentifier` | the booking (one `BookingCharges` row) |
| `DriverId`, `ParkingId` | `uniqueidentifier` | copies for lists and earnings |
| `AmountMillimes` | `int` | = the charge's amount |
| `Provider` | `nvarchar(12)` | `ClicToPay` or `Simulator` |
| `GatewayOrderId` | `nvarchar(64)` | null until registered; unique when set |
| `State` | `nvarchar(10)` | `Started`, `Succeeded`, `Declined` (below) |
| `StartedAt` | `datetimeoffset` | |
| `SettledAt` | `datetimeoffset?` | when it became `Succeeded` or `Declined`; **the earnings day of the payment** (Q4) |
| `RefundState` | `nvarchar(10)` | `None`, `Requested`, `Refunded` |
| `RefundReason` | `nvarchar(12)?` | `Driver`, `Owner`, `Late` (booking expired), `Cancelled` (booking cancelled while this payment was open), `Duplicate` |
| `RefundRequestedAt` | `datetimeoffset?` | first request; the 24-hour limit of FR-033a counts from here |
| `RefundedAt` | `datetimeoffset?` | gateway success; **the earnings day of the refund** (Q4) |
| `RefundTries` | `int` | 0 at first |
| `RefundNextTryAt` | `datetimeoffset?` | back-off (R9) |
| `RefundLastError` | `nvarchar(40)?` | last gateway error code, no message text with personal data |
| `SimulatedOutcome` | `nvarchar(10)?` | simulator only: `Paid`, `Declined`, null = not yet |

Indexes: `IX_Payments_Reference` (unique), `IX_Payments_GatewayOrderId` (unique, filtered not null),
`IX_Payments_Booking` (`BookingId`), `IX_Payments_Driver_Started` (`DriverId`, `StartedAt`),
`IX_Payments_Parking_Settled` (`ParkingId`, `SettledAt`), `IX_Payments_Refund_Due` (`RefundState`,
`RefundNextTryAt`) filtered `RefundState = 'Requested'`. A filtered unique index on `BookingId` where
`State = 'Succeeded' AND RefundState = 'None'` keeps one live successful payment per booking. A late,
cancelled or duplicate success is written with `State = 'Succeeded'` and `RefundState = 'Requested'` in one
update, so it is outside the filter and can be stored next to the live one, then refunded (spec edge case,
FR-021).

### Payment states and what the Driver sees

```text
Started ──gateway paid──▶ Succeeded ──refund requested──▶ (Requested) ──gateway ok──▶ Refunded
   │                         « Réussi »                  « Remboursement en cours »    « Remboursé »
   └──gateway declined / abandoned──▶ Declined « Refusé »
 « En cours »
```

- `Started` shows « En cours » / "In progress" in « Mes paiements » (no receipt).
- "Abandoned" (research.md R5): the Driver came back and the gateway says not paid → `Declined` at once; the
  Driver never came back → the sweep keeps asking, and the payment stays `Started` until `StartedAt +
  HoldMinutes + 10 min` (hold plus the gateway page lifetime), then `Declined`. A `Paid` answer after the hold
  is a late payment (refunded, reason `Late`).

- `Succeeded` with `RefundState = Requested` shows « Remboursement en cours »; with `Refunded`, « Remboursé ».
- No card data in any column (FR-025).

## M2 changes (schema `bookings`, owned by M2; decision D4)

| Change | Detail |
|---|---|
| `BookingState` | + `Pending`, + `Expired` |
| `Booking.PaymentDueUtc` | `datetime2?`; set to creation + 15 min for `Pending` bookings; null otherwise |
| "Active" | `Confirmed`, `CheckedIn`, `Pending`; the three filtered indexes become `[Status] <> 'Cancelled' AND [Status] <> 'Expired'` (SQL Server's filtered indexes don't accept `NOT IN`) |
| Index | `IX_Bookings_Pending_Due` (`PaymentDueUtc`) filtered `[Status] = 'Pending'`, for the sweep |
| `BookingStatus` (derived) | + `AwaitingPayment` (group upcoming), + `Expired` (group past) |
| `CheckInState` | + `Unpaid`, + `Expired` |

State changes of a booking:

```text
POST /api/bookings ─▶ Pending ──paid (M3, before PaymentDueUtc)──▶ Confirmed ──▶ CheckedIn
                        │  ├──PaymentDueUtc passed (sweep)──▶ Expired
                        │  └──cancel (Driver/Owner)──▶ Cancelled (nothing to refund)
                        Confirmed ──cancel before start──▶ Cancelled (+ refund rule, M3)
```

A `Pending` booking whose start passes during its hold stays `Pending` (shown « En attente de paiement »,
check-in refused as `Unpaid`) until it is paid (then `Confirmed`, current as in 004) or expires.

## Derived values

- **Price quote** (search, parking page): from `Rates` and the slot, never stored.
- **Earnings** (FR-035; bucketing in the pure helper `EarningsDays`): per parking and Tunisia day/month: paid = Σ `AmountMillimes` of `Succeeded` payments by
  `SettledAt`; refunded = Σ of `Refunded` by `RefundedAt`; net = paid − refunded.
- **Refund rule** (FR-030–FR-032): Driver cancel with `start − now > 2 h` → full; ≤ 2 h → none; Owner cancel →
  full; no-show → none; late, cancelled-while-open or duplicate payment → full.
