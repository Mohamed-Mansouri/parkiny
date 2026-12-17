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
  1. « Out-of-range » AI output: a rate beyond ±30 % or outside 0.100–100.000 TND is **clamped**; only a rate
     that is not a positive number, or is more than 3× / less than ⅓ of the current rate, rejects the whole
     answer (FR-005, FR-006).
  2. ~~Who may write the demo bookings~~ Resolved in clarify Q1 (P-0142): `IBookingStatistics` and
     `IDemoBookingSeeder` in M2's `Contracts`, added by 008, reviewed by Baha.
  3. A type with no current rate gets no suggestion (nothing to clamp against).
  4. Occupancy definition and which booking states count (Assumptions), and whether hour/weekday occupancy is
     per parking or per type.
  5. History keeps only decided suggestions; undecided ones are replaced by the next request.
- The scope's FR/EN, 360 px and badge requirements are covered by FR-014, FR-016 and SC-006.
