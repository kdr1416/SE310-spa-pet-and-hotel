# Stage 5 Report: Initial Zoom Out Review

**Target Document:** `docs/superpowers/specs/2026-12-03-sprint3-enterprise-readiness-design.md`  
**Reviewer:** `egm-zoom-out` (Skeptical Architect)  
**Standard:** `resources/document_standards/zoom-out-standard.md`  
**Scope:** Full document (lines 1–225)  
**Date:** 2026-12-10

---

## Context Sufficiency & Alignment Summary
- **Context Sufficiency:** Pass. Sections 1–2 clearly establish the 6 lecturer demo feedbacks (G1–G6), current codebase gaps, Wave 1–3 goals, and explicit non-goals.
- **D21 replacing M2-14:** Aligned. `scope-and-decisions.md` (D21) explicitly supersedes M2-14's sync-SMTP/`no QUEUED` rule. The spec correctly flags updating `api-contract.md` lines 197, 238, and 282, and `plan.md` (`S3-N2`) accounts for updating existing tests that assert `SENT/FAILED`.
- **Schema changes vs Schema Amendment Protocol:** Justified. `email_outbox` and the 4 risk columns on `khach_hang` cannot be satisfied by existing columns. Placing risk flags on `khach_hang` + `audit_log` avoids an unnecessary table/join. (See Nit #6 on protocol sign-off.)

---

## Findings

### 1. [Major] Missing Acceptance Criteria (`AC*`) for 12+ Requirements (`R*`)
- **Affected Scope:** Section 4 (`M1`–`M6`, lines 63–170)
- **Simplicity Rationale:** Multiple Wave 1 requirements lack any verifiable `AC*` in the spec, which breaks the TDD workflow in `plan.md`:
  - **M1:** `R1.3`/`R1.4` (reaching `DEAD` after 5 retries, `DonDatLich.EmailDelivery = FAILED`), `R1.5` (HTML + plain-text fallback, `Asia/Ho_Chi_Minh`, tracking link), `R1.1` (verifying `EmailSnapshot` vs `KhachHang.Email` and remaining events like `BOOKING_CONFIRMED`/`BOOKING_CANCELLED`).
  - **M2:** `R2.1` (`audit_log` `CUSTOMER_RISK_SET` entry), `R2.4` (`canhBao` returned on E06/E10a/E10b/care tasks), `R2.5` (IP rate limiter).
  - **M3:** `R3.3` (frontend assignment dropdown load bar, badge, quick-assign button).
  - **M4:** `R4.1` (Staff week/month view, cell contents, "Ca sắp tới" card), `R4.2` (Admin roster filter, E29 quick approve/reject, understaffed warning), `R4.3` (`E27` `soPetDuocGan`).
  - **M5:** `R5.1`/`R5.2`/`R5.4` (Kanban list mode/filters, card fields, `BookingPet` additive DTO fields).
  - **M6:** `R6.2`/`R6.4` (shared `StatusBadge`/`EmptyState`/`LoadingState`/`ErrorState` usage, confirmation + reason dialogs for destructive actions).

### 2. [Major] YAGNI / Speculative Scope: E65/E66 Admin Outbox Endpoints & UI
- **Affected Scope:** Section 4 `M1` Contract (line 91), Section 5 (line 178); `plan.md` (`S3-N3`, `S3-U3`)
- **Simplicity Rationale:** D21 requires outbox + background retry + `QUEUED -> SENT/FAILED`, not an Admin outbox management console. E65 (`GET /api/admin/email-outbox`), E66 (`POST /api/admin/email-outbox/{id}/retry`), and the Admin outbox UI are marked `*Đề xuất*`. For a 30–50 booking/day spa (`DepositExpiryBackgroundService` has no admin management UI either), building 2 new API endpoints + an Admin UI view to manually retry `DEAD` emails is speculative—and `plan.md` already lists E65/E66 as the first item to cut. Defer E65/E66 and the outbox UI out of Wave 1.

### 3. [Major] Assignment Scoring Formula: Division-by-Zero & YAGNI Configurability
- **Affected Scope:** Section 4 `M3` R3.2 (lines 124–126), Section 5 (line 177)
- **Simplicity Rationale:**
  - **Edge case bug:** In `diem = 100 − 60·min(1, phutTrongCa / TranPhut_ca) − 25·min(1, soPetDangXuLy / 4) − 15·min(1, soPet7Ngay / max7Ngay_nhom)`, when `max7Ngay_nhom == 0` (fresh DB, start of period, or quiet week), `soPet7Ngay / max7Ngay_nhom` divides by zero (`NaN`/exception). Must explicitly guard `max7Ngay_nhom == 0` (treat term as `0`).
  - **YAGNI:** Storing scoring weights (`60/25/15/4`) in `cau_hinh_he_thong` (`hệ số gợi ý`) for a 3–4 staff spa with no Admin weight-tuning UI or D23 requirement adds seed/migration/parsing overhead for no current need. Keep weights as simple constants in `AssignmentScoring`.

### 4. [Major] Reinventing the Wheel: `labels.js` Duplicates `frontend/src/utils/formatters.js`
- **Affected Scope:** Section 4 `M6` R6.1 (line 162)
- **Simplicity Rationale:** `frontend/src/utils/formatters.js` (lines 75–154) already implements `getCareStatusBadge()` and `getBookingStatusBadge()` with Vietnamese labels and Tailwind classes. Adding a new `frontend/src/utils/labels.js` without consolidating or removing the existing badge mappers in `formatters.js` creates two competing enum-label sources. Consolidate into one shared module.

### 5. [Major] Race Condition in `SERVICES_CHANGED` `dedupe_key` Debounce
- **Affected Scope:** Section 4 `M1` Data (line 86)
- **Simplicity Rationale:** Specifying that `dedupe_key = SERVICES_CHANGED:{bookingId}:PENDING` is only renamed *"khi gửi xong"* creates a drop-email race: if the worker claims the row (`SENDING`) and renders the email, any new service change committed during the SMTP send window will collide on the unique `dedupe_key` and be silently dropped without being included in the sent email. Use a partial unique index `WHERE trang_thai = 'PENDING'` (or rename `dedupe_key` upon transitioning to `SENDING`).

### 6. [Nit] Schema Amendment Protocol Governance & Doc Sync
- **Affected Scope:** Section 4 `M1`/`M2` (lines 82, 103), Section 5 (line 182), Section 7 (line 209)
- **Simplicity Rationale:** `sprint-1-core-plan.md` §5.1 requires a Tech Lead `schema/amend-*` branch and 2 member approvals before merging schema changes, and `system-design.md` currently locks 33 tables. Explicitly note the 2-approver gate and updating `system-design.md` (33 → 34 tables) alongside `api-contract.md`.

### 7. [Nit] Wave 3 Endpoint (`E39`) Included in Wave 1 Rate-Limiting Requirement
- **Affected Scope:** Section 4 `M2` R2.5 (line 110)
- **Simplicity Rationale:** R2.5 applies IP rate limiting to `E04/E50/E39`, even though `E39` (OTP) is Wave 3. Remove `E39` from Wave 1 R2.5 to keep Wave 1 scope clean.

### 8. [Nit] Altitude Drops (Weeds) in Architecture Spec
- **Affected Scope:** Section 4 `M1` (lines 86–87), `M5` AC5.1 (line 156)
- **Simplicity Rationale:** Low-level details like `LIMIT 20`, exact `dedupe_key` string templates, and exact Vitest regexes (`/#\d+/`, `/\bma[A-Z]\w*\b/`) belong in the implementation plan or test files rather than the high-level design spec.
