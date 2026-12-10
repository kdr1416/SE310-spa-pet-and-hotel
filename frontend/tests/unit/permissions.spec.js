import { describe, expect, it } from "vitest";
import { canAccess } from "@/utils/permissions";

const sprint2Permissions = [
  "DEPOSIT_CONFIRM",
  "DEPOSIT_REFUND",
  "PET_CANCEL_LINE",
  "EARLY_HANDOVER_APPROVE",
  "INVOICE_REVOKE",
  "SCHEDULE_APPROVE",
  "SCHEDULE_REGISTER",
];

describe("permissions (Cụm 6 — Sprint 2 live guards)", () => {
  it("grants ADMIN access to all Sprint 2 permission codes even when not listed explicitly", () => {
    const admin = { maNhanVien: 1, vaiTro: "ADMIN", dangHoatDong: true, quyen: [] };
    for (const permission of sprint2Permissions) {
      expect(canAccess(admin, permission)).toBe(true);
    }
    expect(canAccess(admin, "BOOKING_CREATE")).toBe(true);
    expect(canAccess(admin, "BOOKING_RESCHEDULE")).toBe(true);
    expect(canAccess(admin, "CUSTOMER_LOOKUP")).toBe(true);
  });

  it("checks exact user.quyen grants for STAFF and maps UI capabilities", () => {
    const staff = {
      maNhanVien: 2,
      vaiTro: "STAFF",
      dangHoatDong: true,
      quyen: ["BOOKING_APPROVE", "SCHEDULE_REGISTER", "DEPOSIT_CONFIRM"],
    };

    expect(canAccess(staff, "BOOKING_READ")).toBe(true);
    expect(canAccess(staff, "BOOKING_MANAGE")).toBe(true);
    expect(canAccess(staff, "FINANCE_MANAGE")).toBe(true);
    expect(canAccess(staff, "SCHEDULE_SELF")).toBe(true);
    expect(canAccess(staff, "SCHEDULE_REGISTER")).toBe(true);
    expect(canAccess(staff, "DEPOSIT_CONFIRM")).toBe(true);

    expect(canAccess(staff, "DEPOSIT_REFUND")).toBe(false);
    expect(canAccess(staff, "PET_CANCEL_LINE")).toBe(false);
    expect(canAccess(staff, "EARLY_HANDOVER_APPROVE")).toBe(false);
    expect(canAccess(staff, "INVOICE_REVOKE")).toBe(false);
    expect(canAccess(staff, "SCHEDULE_APPROVE")).toBe(false);
  });

  it("denies all access for inactive STAFF", () => {
    const inactive = {
      maNhanVien: 3,
      vaiTro: "STAFF",
      dangHoatDong: false,
      quyen: ["BOOKING_APPROVE", "DEPOSIT_CONFIRM", "SCHEDULE_REGISTER"],
    };
    expect(canAccess(inactive, "BOOKING_READ")).toBe(false);
    expect(canAccess(inactive, "DEPOSIT_CONFIRM")).toBe(false);
    expect(canAccess(inactive, "SCHEDULE_REGISTER")).toBe(false);
  });
});
