# Consolidated EGM Review Report — Sprint 3 Enterprise Readiness Spec

**Target Document:** `docs/superpowers/specs/2026-12-03-sprint3-enterprise-readiness-design.md` (lines 1–225)  
**Goldfish Context:**
- `docs/requirements/scope-and-decisions.md` (Section 8: D21–D24, plus M2-14)
- `docs/design/api-contract.md`
- `docs/superpowers/plans/2026-12-03-sprint3-enterprise-readiness-plan.md`
- Schema Amendment Protocol (`docs/plans/sprint-1-core-plan.md` §5.1, `docs/plans/sprint-2/sprint-2-plan.md`)

**Execution Mode:** Consolidated (Uninterrupted Full Flow)  
**Semantic Split:** `FeatureRange = 1..225`, `DetailedRange = N/A` (TargetFile is a feature specification; Stage 9 Implementation Readiness Test is N/A because the implementation plan is in a separate document).  
**Date:** 2026-12-10

---

## 1. Executive Summary & Focus Area Assessment

The Sprint 3 specification is well-structured against `feature-spec-standard.md` (all required sections—Problem Statement, Goals & Non-Goals, Architecture, Alternatives Considered, Risks & Mitigations—are present) and aligns with user decisions D21–D24. However, **3 Blockers** and **12 Major issues** must be resolved before implementation.

### Assessment of User Focus Areas

1. **Schema Changes vs Schema Amendment Protocol (`email_outbox`, `khach_hang` risk columns):**
   - **Design justification:** Justified. Neither `email_outbox` nor customer warning flags can reuse existing columns without violating data integrity or adding unnecessary joins.
   - **Protocol & doc gaps:** The spec cites "Schema Amendment Protocol" without linking to `docs/plans/sprint-1-core-plan.md` §5.1 (which requires a `schema/amend-*` branch from `develop` by Tech Lead, justification, and ≥2 PR approvals), omits updating `system-design.md` (33 → 34 tables), has a typo `(bảng 34 + cột)` at line 182 (should be `1 bảng + 4 cột`), and omits column types/nullability/`ON DELETE` constraints.

2. **D21 Replacing M2-14:**
   - **Alignment:** Properly reflects D21 (`emailDelivery` transitions `QUEUED` → `SENT`/`FAILED`) and identifies `api-contract.md` lines 197, 238, 282.
   - **Gaps:** The spec never mentions `M2-14` explicitly (comprehension gap for fresh readers), omits `api-contract.md` line 278 (71-operation count) and §1 error codes (`BOOKING_NOT_ALLOWED`, `TOO_MANY_PENDING`), and leaves `DonDatLich.EmailDelivery` ordering/lifecycle edge cases undefined (out-of-order worker updates, `FAILED` on retry 1 vs `DEAD`, and multi-booking `TRACKING_RESEND`).

3. **Assignment Scoring Formula (`diem` / `diemGoiY`):**
   - **Critical bugs:** `max7Ngay_nhom == 0` (fresh DB/quiet week) and `TranPhut_ca == 0` (`tranPhut >= 0` in `api-contract.md`) cause **division by zero** (`DivideByZeroException` / `NaN`).
   - **Undefined terms & YAGNI:** `soPetDangXuLy` and `soPet7Ngay` lack query state/window definitions; `diemGoiY` type (`int` vs `decimal`) and tie-break rounding are unspecified; configurable DB weights (`60/25/15/4`) are YAGNI for a 3–4 staff spa (Stage 8 recommends constants in `AssignmentScoring`).

4. **Every Requirement `R*` Having Verifiable `AC*`:**
   - **Failed.** Over 12 Wave 1 requirements (`R1.1` non-reschedule events & `EmailSnapshot`, `R1.3` `DEAD`, `R1.4` `FAILED`, `R1.5`, `R1.6` boundaries, `R1.7` >10m, `R2.1` `audit_log`, `R2.3` `<24h`, `R2.4` `canhBao`, `R2.5` rate limit, `R3.1` tie-break, `R3.3`, `R4.1`–`R4.3`, `R5.1`–`R5.2`, `R5.4`, `R6.2`–`R6.4`, plus `E65`/`E66`) lack verifiable `AC*` criteria, and `AC4.2` (`< 300ms`) lacks measurement conditions.

---

## 2. Prioritized Action Items

### 🔴 Blockers (Must Fix Before Implementation)

| ID | Action Item | Scope | Rationale & Fix |
|---|---|---|---|
| **B1** | **Fix `SERVICES_CHANGED` outbox coalescing race & missing 10m delay** | M1 (R1.7, lines 70, 86–88) | Keeping `dedupe_key = SERVICES_CHANGED:{bookingId}:PENDING` until after SMTP send drops updates made during `SENDING`/`FAILED` and permanently deadlocks on `DEAD`. Also, `gui_luc_som_nhat` is never set to `now() + 10 minutes`. **Fix:** Replace `dedupe_key` mutation with a partial unique index `UNIQUE (don_dat_lich_id, loai) WHERE trang_thai = 'PENDING'`, and explicitly set `gui_luc_som_nhat = now() + 10m` on insert. |
| **B2** | **Fix division-by-zero & undefined semantics in `AssignmentScoring`** | M3 (R3.1–R3.2, lines 123–126) | Guard `max7Ngay_nhom == 0` (term = `0`) and `TranPhut_ca <= 0` (term = `0` or `1`); clamp `diemGoiY` to `[0, 100]`; specify `int` vs `decimal` and tie-break on exact returned value; define `soPetTrongCa`, `soPetDangXuLy`, `soPet7Ngay`, `TranPhut_ca` source, and deterministic `lyDo` threshold rules. |
| **B3** | **Add verifiable `AC*` for all Wave 1 `R*` requirements** | Section 4 (M1–M6, lines 64–169) | Add explicit `R*` traceability and ACs covering `R1.1`–`R1.7`, `R2.1`–`R2.5`, `R3.1`–`R3.4`, `R4.1`–`R4.3`, `R5.1`–`R5.4`, and `R6.1`–`R6.4` (after deferring out-of-scope items like `E65`/`E66`). |

### 🟡 Majors (Design, Contract & Scope Fixes)

| ID | Action Item | Scope | Rationale & Fix |
|---|---|---|---|
| **M1** | **Link Schema Amendment Protocol & specify DDL constraints** | M1, M2, §5, §7 (lines 82–84, 103, 175–182, 209) | Link `docs/plans/sprint-1-core-plan.md` §5.1 (noting the `schema/amend-*` branch & 2-approver gate); note `system-design.md` update (33 → 34 tables); fix `(bảng 34 + cột)` typo to `(1 bảng + 4 cột)`; specify `email_outbox` and `khach_hang` column types, defaults, and `ON DELETE` rules. |
| **M2** | **Clarify D21 vs M2-14 & `EmailDelivery` lifecycle/contracts** | M1 (lines 67, 79–80, 91, 180) | State explicitly that D21 supersedes M2-14; update `api-contract.md` §7 operation count (line 278) and §1 error codes (`BOOKING_NOT_ALLOWED`, `TOO_MANY_PENDING`); prevent out-of-order worker overwrites (`last_email_outbox_id`); clarify `FAILED` vs `DEAD` mapping and `TRACKING_RESEND` multi-booking `don_dat_lich_id = null`; specify `ReminderScheduler` interval. |
| **M3** | **Defer `E65`/`E66` + Admin Outbox UI out of Wave 1 (YAGNI)** | M1 (line 91), §5 (line 178) | D21 requires outbox + background retry, not an Admin outbox console. Deferring `E65`/`E66` removes speculative endpoints/UI and permission gaps (`plan.md` already lists this as first cut). |
| **M4** | **Drop `soLanChuyenNguoi` from Wave 1 `E69` KPI (YAGNI)** | M3 (R3.4, line 128) | `CareOperation.cs` currently writes `Truoc = null` in `audit_log`; computing reassignments requires modifying `CareOperation` audit serialization or brittle JSON parsing. Drop from Wave 1 `E69`; also bind `E69` explicitly to `STAFF_KPI_READ` and define its DTO/error handling. |
| **M5** | **Replace DB scoring weights with code constants** | M3 (R3.2, line 124), §5 (line 177) | Storing `60/25/15/4` in `cau_hinh_he_thong` for a 3–4 staff spa with no Admin tuning UI is YAGNI. Keep as constants in `AssignmentScoring` (remove `hệ số gợi ý` seed). |
| **M6** | **Consolidate `labels.js` into existing `formatters.js`** | M6 (R6.1, line 162) | `frontend/src/utils/formatters.js` already has `getCareStatusBadge()` and `getBookingStatusBadge()`. Extend/consolidate there instead of creating a competing `labels.js`. |
| **M7** | **Fix PII risk in email tracking link & rate-limit/mutation contracts** | M1 (R1.5, line 68), M2 (R2.5, line 110; E68, line 112) | Specify `/tracking?code={trackingCode}` (no `?phone=` in URL); specify IP rate limit for `E50` (and remove Wave 3 `E39` from Wave 1 `R2.5`); state `requestId:uuid` requirement on `E68`. |
| **M8** | **Define project-specific terms & align cross-references** | §1, §4, §6, §7, §8 | Define `MocCuoiCa` (Spa vs Hotel); remove fabricated quote `giữ mục 1 "không phân hệ analytics riêng"` (cite `scope-and-decisions.md` §1); replace subjective phrases (`tối ưu công việc`, `gợi ý người phù hợp nhất`, `chưa đủ cho vận hành doanh nghiệp`, `các màn live`, `adapter mới`); specify `AC4.2` `< 300ms` measurement boundary. |

### 🟢 Nits (Cleanup & Formatting)

| ID | Action Item | Scope | Fix |
|---|---|---|---|
| **N1** | Align `diem` vs `diemGoiY` and `TranPhut_ca`/`max7Ngay_nhom` casing | M3 (lines 123–126) | Use `diemGoiY` consistently and standardize identifier casing. |
| **N2** | Clarify `WARNING` customers allowed on `E04` | M2 (line 107) | State explicitly that `WARNING` is not blocked on `E04`. |
| **N3** | Standardize module subheadings & links | §4, §6, §8 | Use `####` subheadings (`Yêu cầu`, `Dữ liệu & Contract`, `Acceptance`), restart Wave 2/3 ordered list at `1.`, and convert plain-text paths (`docs/design/design-system/petspa`, `sprint2-demo-scenarios.md`, `E04`–`E63`, `D10`/`D17`/`M2-11`) to links. |
| **N4** | Clarify `AC6.1` Lighthouse preset & `CUSTOMER_RISK_THRESHOLD` schema | §4, §5 (lines 168, 177) | Specify mobile/tablet + desktop presets for `AC6.1` and exact `cau_hinh_he_thong` key/default (`2`). |
| **N5** | Keep low-level weeds out of architecture spec | M1 (lines 86–87), M5 (line 156) | Move `LIMIT 20` and exact Vitest regexes to `plan.md`/test files; polish informal phrasing (`thấy ngay`, `Outbox phình`, `kỳ vọng thầy`, `email/ SĐT`). |

---

## 3. Traceability Matrix

| Consolidated ID | Stage 5 (`zoom_out_report.md`) | Stage 6 (`comprehension_report.md`) | Stage 7 (`critic_report.md`) | Stage 8 (`intermediate_zoom_out_report.md`) |
|---|---|---|---|---|
| **B1** | #5 | #3 | #1 | #5 |
| **B2** | #3 | #2, #8 | #2 | #3 |
| **B3** | #1 | #5 | #3, #8 | #5 |
| **M1** | #6 | #1, #6 | #4, #9 | #5 |
| **M2** | Alignment summary | #4, #6 | #5, #6 | — |
| **M3** | #2 | #5, #6 | #6 | #2 |
| **M4** | — | #6 | #6 | #1 |
| **M5** | #3 | #2 | #2 | #3 |
| **M6** | #4 | — | — | #4 |
| **M7** | #7 | #6 | #6, #7 | #6 |
| **M8** | — | #7 | #10, #11, #12, #13, #14 | — |
| **N1–N5** | #8 | #8, #9 | Nits | #5, #6 |
