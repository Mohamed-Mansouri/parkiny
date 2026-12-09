# Specification Quality Checklist: Parking Builder (M1)

**Purpose**: Validate specification completeness and quality before proceeding to planning
**Created**: 2026-12-09
**Feature**: [spec.md](../spec.md)

## Content Quality

- [x] No implementation details (languages, frameworks, APIs)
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

- No [NEEDS CLARIFICATION] markers were written. Med answers the questions himself, one at a time, in
  `/speckit-clarify`. Open points are listed under Assumptions instead, as defaults or as "not in this
  feature unless clarified":
  - opening hours format (settled by Q4);
  - auto-fill angles and space codes;
  - tablet width;
  - "Aperçu conducteur" (settled by Med on 2026-12-09, alongside Q4).
- The codes A01…, the "enregistré automatiquement" status line and the 100vh fit come from mockup 5 and
  design.md, the UI reference Med named.
- Clarification Q1 (2026-12-09) set the publishing conditions (FR-015) and removed prices from M1: rates
  belong to M3 (FR-021). Mockup 5's "Tarif horaire" field is dropped in design.md.
- Clarification Q2 (2026-12-09) added unpublishing and deleting (user story 8, FR-022–FR-024): a parking
  that was ever published is archived, never physically deleted. Med then confirmed the unpublish
  `ConfirmDialog` and that restoring an archived parking is out of scope.
- Clarification Q3 (2026-12-09): regenerating a zone replaces all its spaces after a `ConfirmDialog`
  (FR-014).
- Clarification Q4 (2026-12-09): opening hours, one period per weekday or "closed", or "open 24/7";
  periods may cross midnight; close = open is invalid (FR-025). "Aperçu conducteur" opens the read-only
  view at desktop size (user story 7, FR-026).
- Clarification Q5 (2026-12-09): auto-fill shares the zone evenly with no metre scale and refuses
  width:length ratios outside 1:1.5–1:3 as well as spaces too small to select (FR-012). Clarify is
  closed after 5 questions.
- Constitution IV requires one AI feature per module; M1's is feature 003 (photo detection), which is
  out of scope here by Med's description.
