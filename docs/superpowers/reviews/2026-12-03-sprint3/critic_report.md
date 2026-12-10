# Stage 7 Report: Critic Review

**Target Document:** `docs/superpowers/specs/2026-12-03-sprint3-enterprise-readiness-design.md`  
**Active Scope:** Lines 1–225 (`FeatureRange`)  
**Reviewers:** `egm-design`, `egm-structural`, `egm-style`  
**Target Standard:** `resources/document_standards/feature-spec-standard.md`  
**Date:** 2026-12-10

---

## 1. Executive Summary

- **Design Critic (`egm-design`):** Found **3 Blockers** (race condition & permanent-block bug in `SERVICES_CHANGED` `dedupe_key`; division-by-zero & undefined bounds/types in `AssignmentScoring`; missing `AC*` coverage for 10+ `R*` requirements), **4 Majors** (Schema Amendment Protocol & DDL gaps; D21 vs M2-14 & `EmailDelivery` ordering/multi-booking ambiguities; `E65–E69` permission/contract gaps; PII risk in email tracking links), and **2 Nits**.
- **Structural Validator (`egm-structural`):** 0 Blockers on `feature-spec-standard.md` template compliance (all required sections present with valid H1→H2→H3 hierarchy). Found **1 Major** (incomplete `R* -> AC*` traceability and uncovered endpoints/requirements) and **3 Nits** (bold labels vs `####` subheadings, ambiguous cross-references/unlinked paths, continuous ordered list numbering across `###`).
- **Style Editor (`egm-style`):** Found **6 Majors** (typo `(bảng 34 + cột)`; inaccurate quote `giữ mục 1 "không phân hệ analytics riêng"`; overstated `"người phù hợp nhất"`/`"tối ưu công việc"`; vague problem framing; unverifiable `AC4.2` `< 300ms`; undefined `"các màn live"`/`"adapter mới"`) and **5 Nits**.

---

## 2. Consolidated Findings

### 🔴 Blocker Findings

1. **[Design] Race condition & permanent-block bug in `SERVICES_CHANGED` outbox coalescing (`M1`, lines 70, 86–88)**
   - Keeping `dedupe_key = SERVICES_CHANGED:{bookingId}:PENDING` until after SMTP send causes lost updates during `SENDING` or `FAILED` states, and permanent blocking if a row becomes `DEAD`.
   - *Fix:* Use a partial unique index `UNIQUE (don_dat_lich_id, loai) WHERE trang_thai = 'PENDING'` or rename `dedupe_key` upon transitioning to `SENDING` inside the claim transaction. Also clarify `gui_luc_som_nhat = now + 10m` for the debounce window.

2. **[Design] Division-by-zero & undefined bounds/types in Assignment Scoring Formula (`M3`, R3.1–R3.2, lines 123–126)**
   - `max7Ngay_nhom == 0` (fresh DB/quiet week) and `TranPhut_ca == 0` (`tranPhut >= 0` in `api-contract.md`) cause `DivideByZeroException` / `NaN`.
   - Configurable weights lack `sum == 100` or `Clamp(0, 100)` bounds; `diemGoiY` type (`int` vs `decimal`) and tie-breaking precision are unspecified; `soPetDangXuLy` and `soPet7Ngay` query windows/states are undefined.

3. **[Design] Missing verifiable Acceptance Criteria (`AC*`) for 10+ Requirements (`M1–M6`, lines 64–169)**
   - Uncovered requirements include `R1.1` (other events & `EmailSnapshot`), `R1.3` (`DEAD`), `R1.4` (`FAILED`), `R1.5` (formatting/timezone/link), `R1.6` (window/status filter), `R1.7` (>10m), `R2.1` (`audit_log`), `R2.3` (`<24h` cancel), `R2.4` (`canhBao` & `WARNING` at E04), `R2.5` (IP rate limit), `R3.1` (tie-break/empty), `R3.3`, `R4.1`–`R4.3`, `R5.1`–`R5.2`, `R5.4`, `R6.2`–`R6.4`, and `E65`/`E66`.

---

### 🟡 Major Findings

4. **[Design] Schema Amendment Protocol & DDL Specification Gaps (`M1`, `M2`, Section 5, lines 82–84, 103, 175–182, 209)**
   - `sprint-1-core-plan.md` §5.1 requires a `schema/amend-*` branch from `develop` by Tech Lead with justification and ≥2 PR approvals; spec merges schema + seed into `feat/sprint3-enterprise-readiness` without documenting the approval gate or full DDL types/constraints/FK `ON DELETE` behaviors.

5. **[Design] D21 vs M2-14 & `EmailDelivery` State/Ordering Ambiguities (`M1`, lines 67, 79–80, 88–91)**
   - Unclear out-of-order worker update protection, `FAILED` vs `DEAD` mapping on `DonDatLich.EmailDelivery`, and `TRACKING_RESEND` (`E50`) multi-booking `don_dat_lich_id` behavior.

6. **[Design] Contract & Permission Gaps for `E65–E69` & New Error Codes (`M1–M3`, lines 91, 112, 128, 177–178)**
   - `E65`/`E66` have no permission defined; `E69` is not explicitly bound to `STAFF_KPI_READ`; `403 BOOKING_NOT_ALLOWED` and `429 TOO_MANY_PENDING` are absent from `api-contract.md` §1; `soLanChuyenNguoi` relies on `E16` audit logging that must be verified.

7. **[Design] PII Risk in Email Tracking Link (`M1` R1.5, line 68 vs Section 7, line 210)**
   - Tracking link in email must not embed `?phone=...` in URLs; specify `/tracking?code={trackingCode}` (or `/tracking`).

8. **[Structural] Incomplete `R* -> AC*` Traceability (`Section 4`, lines 61–170)**
   - ACs lack explicit `R*` references and leave numerous `R*` and `E65`/`E66` unverified.

9. **[Style] Ambiguous Typo `(bảng 34 + cột)` (`Section 5`, line 182)**
   - Likely meant `(1 bảng + 4 cột)`.

10. **[Style] Inaccurate Cross-Reference (`Section 4`, line 128)**
    - `"giữ mục 1 'không phân hệ analytics riêng'"` does not exist in Section 1 of this spec (refers to `scope-and-decisions.md` §1).

11. **[Style] Overstated Assignment Claims (`Section 1` line 16, `Section 2` line 28)**
    - `"tối ưu công việc"` / `"gợi ý người phù hợp nhất"` overstates a workload-only heuristic that ignores skill matching.

12. **[Style] Vague Problem Framing (`Section 1`, lines 10, 17–19)**
    - `"chưa đủ cho vận hành doanh nghiệp"`, `"trực quan, dễ theo dõi"`, `"Cải thiện UI/UX"` should be concrete operational gaps.

13. **[Style] Unverifiable `AC4.2` `< 300ms` (`Section 4`, line 145)**
    - Missing measurement boundary (client render vs API round-trip) and environment.

14. **[Style] Undefined Shorthand (`Section 4` line 163, `Section 8` line 216)**
    - `"các màn live"` and `"adapter mới"` are undefined in the spec.

---

### 🟢 Nit Findings

- **[Design]** `AC4.2` & `AC6.1` (desktop vs mobile/tablet preset) measurement conditions.
- **[Design]** Config schema/keys for `CUSTOMER_RISK_THRESHOLD` and `ASSIGNMENT_SCORING_WEIGHTS`.
- **[Structural]** Use `####` subheadings (`Yêu cầu`, `Dữ liệu & Contract`, `Acceptance`) consistently across `M1`–`M6`.
- **[Structural]** Qualify cross-references (`scope-and-decisions mục 1`, `#6-alternatives-considered`) and convert plain-text paths to clickable links.
- **[Structural]** Restart ordered list numbering at `1.` under `### Goals (Wave 2/3)`.
- **[Style]** Replace informal phrasing (`thấy ngay`, `có nghĩa`, `nếu kịp`, `Màn nguy hiểm`, `Outbox phình`, `kỳ vọng thầy`), standardize `TranPhut_ca`/`max7Ngay_nhom` casing, standardize string terms (`câu chữ`/`message`/`text hiển thị`), and fix `email/ SĐT` spacing.
