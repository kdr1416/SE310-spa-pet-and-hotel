# Stage 6 Report: Comprehension Test

**Target Document:** `docs/superpowers/specs/2026-12-03-sprint3-enterprise-readiness-design.md`  
**Reviewer:** `egm-comprehension` (Naive Reader)  
**Scope:** Full document (`FeatureRange` 1..225, `DetailedRange` N/A)  
**Date:** 2026-12-10

---

### What this proposes
This document proposes Sprint 3 ("Enterprise readiness") changes across six modules (M1–M6) in Wave 1 to address six demo feedback items (G1–G6), while deferring ~24 remaining Sprint 3 operations to Waves 2 and 3. Specifically, it introduces: (M1) an `email_outbox` table and `BackgroundService` worker (`EmailOutboxWorker`) with `SKIP LOCKED` batching, exponential backoff retries, 24-hour reminders (`ReminderScheduler`), and 10-minute debouncing for service changes, switching `Booking.emailDelivery` to `QUEUED|SENT|FAILED`; (M2) two-level customer risk flags (`WARNING`/`BLOCKED`) on `khach_hang` with audit logging, a query-time `SUGGESTED` list, `403 BOOKING_NOT_ALLOWED` blocking on public booking E04, and IP/phone anti-spam limits; (M3) additive load metrics (`taiViec`), a configurable heuristic scoring formula (`diemGoiY`), and reasons (`lyDo`) on E14 plus an aggregate staff KPI endpoint (E69); and (M4–M6) a custom CSS-grid week/month staff calendar and admin roster, a Kanban care board that removes all numeric IDs, and shared Vietnamese enum labels (`labels.js`) and UI state components.

### How the existing system works, per this document
Per this document, the existing backend sends 4 plain-text email templates synchronously inside the request via `IEmailSender` / `SmtpEmailSender` (8s timeout) with no history or retry, and does not send emails on reschedule, cancellation, extra services/fees, or pet cancellation. `KhachHang` has no warning/blacklist flags or no-show history query, and only `login` has a rate limiter (public `POST /api/bookings` has none). `CheckinService.GetAssignmentCandidatesAsync` returns all `APPROVED` staff with `CARE_UPDATE` permission ordered by `Id`, with no workload or KPI data. On the frontend, `LiveScheduleWorkspace.vue` only shows a registration list (E27 ≤ 90 days) without calendar/roster views, `LiveSpaCareTasks.vue` renders a flat list with raw IDs (e.g. `Phòng #{{ maLoaiPhong }}`), and multiple screens expose raw enum labels/IDs without consistent loading/empty/error states or accessibility standards.

---

### Findings

1. **Severity:** Blocker  
   **Affected Scope:** `Schema Amendment Protocol` — Section 4 M1 (line 82), Section 5 (line 182), Section 7 (line 209)  
   **Discrepancy Description & Rationale:** The document states that `email_outbox` and the `khach_hang` risk columns are added via a single migration (`Sprint3EnterpriseReadiness`) through the "Schema Amendment Protocol" (lines 82, 209), and `scope-and-decisions.md` repeats this requirement. However, "Schema Amendment Protocol" is never defined inline or linked to any document. A new team member cannot tell what steps, approvals, or artifact updates this protocol requires before creating or merging the migration. Additionally, line 182 mentions `(bảng 34 + cột)` without explaining that the M2-15 baseline locked 33 tables, assuming prior historical knowledge.

2. **Severity:** Blocker  
   **Affected Scope:** Assignment scoring formula (`diem` / `diemGoiY`) — Section 4 M3, R3.1–R3.2 (lines 123–126)  
   **Discrepancy Description & Rationale:** The scoring formula `diem = 100 − 60·min(1, phutTrongCa / TranPhut_ca) − 25·min(1, soPetDangXuLy / 4) − 15·min(1, soPet7Ngay / max7Ngay_nhom)` leaves key terms and edge cases undefined:
   - `TranPhut_ca` is undefined (is it `ca_lam_viec.tran_phut` or `khung_gio.tran_phut`?) and can be `0` per `api-contract.md` (`tranPhut:int>=0`), causing division by zero if unguarded.
   - `max7Ngay_nhom` is undefined (max across returned E14 candidates or all staff?) and will be `0` when all staff have 0 pets in 7 days, causing division by zero.
   - `soPetTrongCa`, `soPetDangXuLy`, and `soPet7Ngay` are never defined (only `phutTrongCa` is defined). A reader cannot tell how `soPetTrongCa` differs from `soPetDangXuLy` (e.g., which `PetState` values are included, or whether `soPetDangXuLy` spans all shifts) or what window `soPet7Ngay` uses.
   - R3.2 says weights are configurable (`cấu hình được hệ số`), but unlike `CUSTOMER_RISK_THRESHOLD`, no config key names or defaults for the denominator `4` are specified, nor is whether `diemGoiY` is integer-rounded before tie-breaking.
   - "Lý do sinh từ thành phần chiếm ưu thế" is too vague to implement deterministically.

3. **Severity:** Blocker  
   **Affected Scope:** `SERVICES_CHANGED` 10-minute debounce — Section 4 M1, R1.7 & `dedupe_key` (lines 70, 86)  
   **Discrepancy Description & Rationale:** R1.7 requires service changes to be coalesced within a 10-minute window into one email, and line 86 explains that `dedupe_key` is `SERVICES_CHANGED:{bookingId}:PENDING` so no second row is inserted while a `PENDING` row exists. However, the spec never states that `gui_luc_som_nhat` must be set to `now() + 10 minutes` on insert (or whether subsequent changes reset that timestamp). Without this, the worker polling every 15s (`gui_luc_som_nhat <= now()`) would send the email immediately instead of waiting 10 minutes.

4. **Severity:** Major  
   **Affected Scope:** D21 replacing M2-14 & `api-contract.md` alignment — Section 4 M1 Contract (line 91), Section 5 (line 180)  
   **Discrepancy Description & Rationale:**
   - The spec does not mention `M2-14` anywhere, so a naive reader reading only this spec does not know that D21 explicitly supersedes M2-14's prohibition on async SMTP and `emailDelivery=QUEUED`.
   - Line 91 instructs to update `api-contract.md` lines 197, 238, and 282, but omits updating `api-contract.md` Section 7 line 278 (the locked operation count of 71 operations) for the 5 new routes proposed here (E65–E69), as well as Section 1's error code table (which lacks `403 BOOKING_NOT_ALLOWED` and `429 TOO_MANY_PENDING` from M2).
   - R1.4 states `DonDatLich.EmailDelivery` reflects the *latest* email of the booking (`QUEUED` → `SENT/FAILED`), but does not clarify lifecycle transitions (e.g., if `BOOKING_CREATED` was `SENT` and a later `BOOKING_RESCHEDULED` is queued, does `EmailDelivery` revert to `QUEUED`? If `REMINDER_24H` hits `DEAD`, does it overwrite `SENT` with `FAILED`?).

5. **Severity:** Major  
   **Affected Scope:** Missing verifiable `AC*` for `R*` requirements — Section 4 M1–M6  
   **Discrepancy Description & Rationale:** Several `R*` requirements and proposed endpoints lack corresponding `AC*` criteria in the spec (M1: `BOOKING_CREATED`/`CONFIRMED`/`CANCELLED`/`TRACKING_RESEND`/`REFUND_CONFIRMED`, `EmailSnapshot`, `DEAD` after 5 retries, `EmailDelivery=FAILED`, R1.5 formatting, R1.6 window, R1.7 >10m boundary, E65/E66; M2: R2.1 `audit_log`, R2.2 missing-reason 400 on set, R2.3 late-cancel `<24h`, R2.4 `canhBao` projection, R2.5 IP rate limit; M3: R3.1 tie-breaking/empty, R3.2 configurable weights, R3.3 UI, R3.4 `STAFF_KPI_READ`; M4: R4.1, R4.2, R4.3; M5: R5.1 list/filters, R5.2 card fields, R5.3 tracking copy, R5.4 `BookingPet` fields; M6: R6.2, R6.3 768px, R6.4).

6. **Severity:** Major  
   **Affected Scope:** Incomplete schemas & contracts — Section 4 M1 (lines 83, 91), M2 (lines 110, 112), M3 (line 128)  
   **Discrepancy Description & Rationale:**
   - `email_outbox` (line 83) omits column types/nullability for `id`, `nguoi_nhan`, `sent_at`, `created_at` and `ON DELETE` behavior for `don_dat_lich_id`.
   - New mutation endpoints `E66` and `E68` do not specify whether they require `requestId:uuid` as mandated by `api-contract.md` line 27.
   - `R2.5` (line 110) specifies `10 req/giờ/IP` only for E04, leaving the rate limits for E50 and E39 unspecified.
   - `E69` (line 128) does not specify its response DTO schema name or error handling for missing/inverted `tuNgay`/`denNgay`.
   - `ReminderScheduler` (line 79) does not specify its polling interval or whether it runs as a separate `BackgroundService`.

7. **Severity:** Major  
   **Affected Scope:** Undefined or unlinked project-specific concepts — Section 1, Section 4, Section 6, Section 7  
   **Discrepancy Description & Rationale:** `MocCuoiCa` (lines 128, 151, 153) is never defined; operation IDs (`E04`–`E63`) lack links to `api-contract.md`; decisions `D10`, `D17`, `M2-11` lack links to `scope-and-decisions.md`; `DepositExpiryBackgroundService`, `ActionFeedback`, `LiveScheduleWorkspace.vue`, and `LiveSpaCareTasks.vue` lack file paths or brief explanations.

8. **Severity:** Nit  
   **Affected Scope:** Section 4 M3 R3.1–R3.2 (lines 123, 125)  
   **Discrepancy Description & Rationale:** R3.1 names the DTO field `diemGoiY`, whereas R3.2 names the formula output `diem`. Aligning both to `diemGoiY` avoids minor confusion.

9. **Severity:** Nit  
   **Affected Scope:** Section 4 M2 R2.4 (line 107)  
   **Discrepancy Description & Rationale:** R2.4 specifies that `BLOCKED` customers are rejected at E04 (`403 BOOKING_NOT_ALLOWED`), but does not explicitly state that `WARNING` customers are still allowed to book at E04 (only implied by D22).
