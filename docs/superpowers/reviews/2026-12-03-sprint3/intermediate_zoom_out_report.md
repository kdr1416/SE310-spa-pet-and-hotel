# Stage 8 Report: Intermediate Zoom Out Review

**Target Document:** `docs/superpowers/specs/2026-12-03-sprint3-enterprise-readiness-design.md`  
**Reviewer:** `egm-zoom-out` (Skeptical Architect)  
**Standard:** `resources/document_standards/zoom-out-standard.md`  
**Scope:** Full document (lines 1–225)  
**Date:** 2026-12-10

---

## Findings (Mitigations & Simplification Priorities)

### 1. [Major] E16 Audit Log for KPI (`soLanChuyenNguoi`) Introduces Brittle Complexity / YAGNI
- **Affected Scope:** Section 4 `M3` R3.4 (line 128)
- **Simplicity Rationale:** `E69` includes `soLanChuyenNguoi`, and Stage 7 (Finding #6) notes this relies on `E16` audit logging. Inspecting `CheckinService.ReassignAsync` (`CheckinService.cs:68–145`) and `CareOperation.ExecuteAsync` (`CareOperation.cs:115–129`) shows `AuditLog` only writes `Sau = { MaNhanVienPhuTrach, HanhDongChamSoc }` and `KetQua` — `Truoc` is `null`. Computing reassignments per employee requires either querying/parsing untyped JSON in `audit_log` (which cannot even identify who lost the pet without `Truoc`) or modifying `CareOperation.cs` to record `Truoc`. Neither D23 nor G3 requires reassignment counts in KPI. **Recommendation:** Drop `soLanChuyenNguoi` from Wave 1 `E69` rather than expanding `CareOperation` audit serialization and adding JSON-parsing aggregate queries.

### 2. [Major] Prioritize Deferring E65/E66 Outbox Endpoints & Admin UI
- **Affected Scope:** Section 4 `M1` Contract (line 91), Section 5 (line 178); `plan.md` (`S3-N3`, `S3-U3`, line 74)
- **Simplicity Rationale:** D21 requires outbox + background retry + `QUEUED -> SENT/FAILED`, not an Admin outbox console. Building `E65`, `E66`, a new controller/permission, and an Admin outbox UI for a 30–50 booking/day spa (`DepositExpiryBackgroundService` has no admin UI either) is speculative bloat. Defer `E65`/`E66` and the outbox UI out of Wave 1 (matching `plan.md`'s first cut item).

### 3. [Major] Prioritize Constants Over DB Config for Assignment Scoring Weights (`60/25/15/4`)
- **Affected Scope:** Section 4 `M3` R3.2 (lines 124–126), Section 5 (line 177)
- **Simplicity Rationale:** Stage 6 & 7 flagged missing config keys and `sum == 100` validation because R3.2 says *"cấu hình được hệ số"*. Adding `cau_hinh_he_thong` seed rows, runtime config parsing, and weight-sum validation for a 3–4 staff spa with no Admin weight-tuning UI is YAGNI. **Recommendation:** Remove *"cấu hình được hệ số"* from R3.2/Section 5 and keep `60/25/15/4` as constants in `AssignmentScoring` (while still fixing the `max7Ngay_nhom == 0` / `TranPhut_ca == 0` division-by-zero guards).

### 4. [Major] Consolidate `labels.js` into Existing `frontend/src/utils/formatters.js`
- **Affected Scope:** Section 4 `M6` R6.1 (line 162)
- **Simplicity Rationale:** `frontend/src/utils/formatters.js` (lines 71–154) already implements `getCareStatusBadge()` and `getBookingStatusBadge()` with Vietnamese labels and Tailwind classes. Creating a separate `labels.js` without consolidating `formatters.js` duplicates enum mapping. Extend/consolidate in `formatters.js` instead of introducing a second utility file.

### 5. [Major] Guard Against Spec Bloat (Anti-Weeds) When Addressing Stage 6/7 Gaps
- **Affected Scope:** Section 4 `M1` (lines 83, 86–87), `M5` AC5.1 (line 156), Section 5 (line 182)
- **Simplicity Rationale:**
  - **Partial unique index is simpler, not bloat:** Replacing *"rename `dedupe_key` khi gửi xong"* with a partial unique index `UNIQUE (don_dat_lich_id, loai) WHERE trang_thai = 'PENDING'` fixes the race condition and *removes* post-send key-mutation code.
  - **Schema Amendment Protocol:** Do not inline the full protocol or full SQL DDL into the spec. A 1-line link to `sprint-1-core-plan.md` §5.1 (noting the 2-approver gate and `system-design.md` 33 → 34 table count update, plus fixing the `(bảng 34 + cột)` typo) is sufficient.
  - **Altitude control:** While missing behavioral `AC*` coverage should be added for Wave 1 `R*` requirements, low-level details like `LIMIT 20`, exact `dedupe_key` template strings, and exact Vitest regexes (`/#\d+/`, `/\bma[A-Z]\w*\b/`) belong in `plan.md` or test files, not the architecture spec.

### 6. [Nit] Remove Wave 3 `E39` from Wave 1 Rate-Limiting (`R2.5`)
- **Affected Scope:** Section 4 `M2` R2.5 (line 110)
- **Simplicity Rationale:** `E39` (OTP) is deferred to Wave 3 per D24. Remove `E39` from Wave 1 `R2.5` so Wave 1 scope stays focused on `E04` and `E50`.

---

## Top Simplifications Prioritized
1. **Defer `E65`/`E66` + Admin Outbox UI** out of Wave 1.
2. **Drop `soLanChuyenNguoi`** from Wave 1 `E69` KPI (avoids `CareOperation` `Truoc` audit changes and JSON parsing over `audit_log`).
3. **Replace configurable scoring weights in `cau_hinh_he_thong` with code constants** in `AssignmentScoring` (keep division-by-zero guards).
4. **Consolidate enum labels into `formatters.js`** instead of creating a parallel `labels.js`.
5. **Use a partial unique index (`WHERE trang_thai = 'PENDING'`)** for `SERVICES_CHANGED` coalescing instead of `dedupe_key` mutation, and keep `Schema Amendment Protocol` as a concise link rather than inlining DDL/process boilerplate.
