# Specification Quality Checklist: M3 AI price suggestion (Tarification IA)

**Purpose**: Validate specification completeness and quality before proceeding to planning
**Created**: 2026-12-17
**Feature**: [spec.md](../spec.md)

## Content Quality

- [x] No implementation details (languages, frameworks, APIs) beyond the project's own constraints named in Med's scope (`claude -p`, the shared runner, the payments schema)
- [x] Focused on user value and business needs
- [x] Written for non-technical stakeholders
- [x] All mandatory sections completed

## Requirement Completeness

- [x] No [NEEDS CLARIFICATION] markers remain
- [x] Requirements are testable and unambiguous
- [x] Success criteria are measurable
- [x] Success criteria are technology-agnostic (no implementation details)
- [x] All acceptance scenarios are defined
- [x] Edge cases are identified
- [x] Scope is clearly bounded
- [x] Dependencies and assumptions identified

## Feature Readiness

- [x] All functional requirements have clear acceptance criteria
- [x] User scenarios cover primary flows
- [x] Feature meets measurable outcomes defined in Success Criteria
- [x] No implementation details leak into specification

## Notes

- Defaults chosen without a marker, to confirm in `/speckit-clarify`:
  1. ~~« Out-of-range » AI output~~ Resolved in clarify Q2 (P-0143): clamp and keep the AI badge; reject the
     whole answer only for a non-positive rate or one beyond 3× / ⅓ of the current rate (FR-005, FR-006).
  2. ~~Who may write the demo bookings~~ Resolved in clarify Q1 (P-0142): `IBookingStatistics` and
     `IDemoBookingSeeder` in M2's `Contracts`, added by 008, reviewed by Baha.
  3. ~~A type with no current rate~~ Resolved in clarify Q4 (P-0145): no suggestion, hint « Définissez d'abord un tarif ».
  4. ~~Occupancy definition~~ Resolved in clarify Q3 (P-0144): FR-002a; hour/weekday occupancy per parking.
  5. History keeps only decided suggestions; undecided ones are replaced by the next request (not asked: low impact).
  6. ~~A rate changed by hand after a suggestion~~ Resolved in clarify Q5 (P-0146): `409 rate_changed`, Appliquer disabled.
- Clarify closed after 5 questions (P-0141 to P-0146); the coverage summary is in the P-0146 answer.
- Analysis fixes A1–A16 (P-0150) applied in P-0151: window clipping and spaces in service in FR-002/FR-002a, the gate
  only before the AI call, unpublished parking = insufficient data, `503 stats_unavailable`, suspended Owner `403`,
  `ai_busy` instead of `503 pricing_busy`, history size, entity fields, demo driver id.
- The scope's FR/EN, 360 px and badge requirements are covered by FR-014, FR-016 and SC-006.
