# Data Model: Shared Core

**Feature**: [spec.md](spec.md) · **Plan**: [plan.md](plan.md)

All tables live in the SQL Server schema `core` and are mapped only by `CoreDbContext`
(see [research.md](research.md) R7). Other modules use the core services, not these tables.

## User (`core.Users`)

| Field | Type | Rules |
|---|---|---|
| Id | guid | Primary key |
| GoogleSubject | string(255) | Required, **unique**. Google `sub` claim; the identity link (FR-002) |
| Email | string(320) | Required. Copied from Google at each sign-in; read-only for the user (FR-019) |
| DisplayName | string(100) | Required, 2–100 chars after trim (FR-018). Pre-filled from Google once |
| Phone | string(16) | Optional, E.164 (`+` and 8–15 digits) |
| Status | enum `Active`, `Suspended` | Default `Active` |
| CreatedAt | datetimeoffset | Sign-up date shown to Administrators (FR-025) |
| UpdatedAt | datetimeoffset | Last profile/role/status change |

Indexes: unique `GoogleSubject`; non-unique `Email`, `DisplayName` (admin search).

## UserRole (`core.UserRoles`)

| Field | Type | Rules |
|---|---|---|
| UserId | guid | FK → User, part of primary key |
| Role | enum `Driver`, `ParkingOwner`, `Administrator` | Part of primary key |
| GrantedAt | datetimeoffset | |

Rules:
- A user has **at least one** role (FR-004). Enforced by the services: removing the last role is refused.
- At least one **active** user holds `Administrator` at all times (FR-029, R6).
- A user may add `Driver` or `ParkingOwner` to themselves; never `Administrator` (FR-019).
- An Administrator may add or remove their own `Driver` / `ParkingOwner` roles from the admin
  endpoints, but never remove their own `Administrator` role (FR-028).
- An account whose email is in `Parkiny:BootstrapAdmins` and verified by Google (`email_verified`
  true) gets `Administrator` at sign-in if it lacks it, logged as `RoleAdded` with System as actor
  (FR-031, R3). An unverified email gets no promotion.

## Vehicle (`core.Vehicles`)

| Field | Type | Rules |
|---|---|---|
| Id | guid | Primary key |
| UserId | guid | FK → User (the Driver) |
| Plate | string(15) | Normalised: upper-case, no spaces/dashes, `^[A-Z0-9]{2,15}$` (FR-021, FR-022). Tunisian `123 TU 4567` and `123 تونس 4567` → `123TU4567` (with the Arabic word تونس the plate must be 1–3 digits, تونس, 1–4 digits, else refused; no other Arabic text accepted); other formats accepted too |
| Type | enum `Car`, `Motorcycle`, `Van` | Required |
| CreatedAt | datetimeoffset | |

Indexes: **unique (`UserId`, `Plate`)** – same plate allowed for two different Drivers.

Vehicles are kept when the Driver role is removed and hidden by authorization (edge case in spec).

## AccountAction (`core.AccountActions`)

Append-only log (FR-030).

| Field | Type | Rules |
|---|---|---|
| Id | long | Primary key, identity |
| ActorUserId | guid, nullable | Who did it: an Administrator, the user adding a role to themselves, or `null` = System (bootstrap promotion, R3) |
| TargetUserId | guid | Affected user |
| Action | enum `RoleAdded`, `RoleRemoved`, `Suspended`, `Reactivated` | |
| Detail | string(50) | Role name for role actions, empty otherwise |
| At | datetimeoffset | |

## State transitions

```text
User account
  (no account) --first sign-in, roles chosen--> Active
  (no account) --first sign-in, verified email in BootstrapAdmins--> Active [Administrator]
  Active, no Administrator --sign-in, verified email in BootstrapAdmins--> Active [+Administrator]
  Active --admin suspends (not self, not last admin)--> Suspended
  Suspended --admin reactivates--> Active   (roles and data unchanged)

Sign-in session
  Anonymous --Google OK, user unknown--> Onboarding --roles submitted--> SignedIn
  Anonymous --Google cancelled or failed--> Anonymous   (no account created)
  Anonymous --Google OK, user known--> SignedIn
  any --logout--> Anonymous
```

## Relationships

```text
User 1 ── * UserRole
User 1 ── * Vehicle        (only meaningful while the user holds Driver)
User 1 ── * AccountAction  (as target, and as actor)
```
