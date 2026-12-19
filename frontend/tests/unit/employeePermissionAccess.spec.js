import { expect,it } from "vitest";
import {canAccess} from "@/utils/permissions";
it.each([["ADMIN",[],false],["ADMIN",["PERMISSION_MANAGE"],true],["STAFF",["PERMISSION_MANAGE"],false],["STAFF",["SCHEDULE_APPROVE"],false]])("P1 role %s grants %j permits %s",(vaiTro,quyen,expected)=>{expect(canAccess({maNhanVien:1,vaiTro,quyen,dangHoatDong:true},"EMPLOYEE_PERMISSIONS_MANAGE")).toBe(expected);});
it("rejects inactive live managers but retains mock Admin staff access",()=>{expect(canAccess({maNhanVien:1,vaiTro:"ADMIN",quyen:["PERMISSION_MANAGE"],dangHoatDong:false},"EMPLOYEE_PERMISSIONS_MANAGE")).toBe(false);expect(canAccess({id:1,vaiTro:"ADMIN",isActive:true},"EMPLOYEE_PERMISSIONS_MANAGE")).toBe(true);});
it("preserves existing Admin overrides outside P1",()=>{const user={maNhanVien:1,vaiTro:"ADMIN",quyen:[],dangHoatDong:true};for(const cap of ["SYSTEM_MANAGE","BOOKING_MANAGE","STAFF_MANAGE","CUSTOMER_LOOKUP"])expect(canAccess(user,cap)).toBe(true);expect(canAccess(user,"REPORT_READ")).toBe(false);});

// QA-W3-07: Email Outbox UI capability mirrors backend E65/E66 = Admin + explicit SYSTEM_CONFIG (no Admin override).
const live = (vaiTro, quyen, extra = {}) => ({ maNhanVien: 3, tenNhanVien: "NV", vaiTro, quyen, dangHoatDong: true, ...extra });
it.each([
  ["ADMIN with SYSTEM_CONFIG", live("ADMIN", ["SYSTEM_CONFIG"]), true],
  ["ADMIN without SYSTEM_CONFIG (no Admin override)", live("ADMIN", []), false],
  ["ADMIN with unrelated grants only", live("ADMIN", ["PERMISSION_MANAGE", "REPORT_READ"]), false],
  ["STAFF with legacy SYSTEM_CONFIG", live("STAFF", ["SYSTEM_CONFIG"]), false],
  ["STAFF without SYSTEM_CONFIG", live("STAFF", []), false],
  ["inactive ADMIN with SYSTEM_CONFIG", live("ADMIN", ["SYSTEM_CONFIG"], { dangHoatDong: false }), false],
  ["missing user", null, false],
  ["malformed grants", live("ADMIN", null), false],
])("EMAIL_OUTBOX_MANAGE: %s -> %s", (_label, user, expected) => {
  expect(canAccess(user, "EMAIL_OUTBOX_MANAGE")).toBe(expected);
});
it("EMAIL_OUTBOX_MANAGE follows a grant/revoke of SYSTEM_CONFIG without changing other capabilities", () => {
  const before = live("ADMIN", []);
  const granted = live("ADMIN", ["SYSTEM_CONFIG"]);
  expect(canAccess(before, "EMAIL_OUTBOX_MANAGE")).toBe(false);
  expect(canAccess(granted, "EMAIL_OUTBOX_MANAGE")).toBe(true);
  expect(canAccess(live("ADMIN", []), "EMAIL_OUTBOX_MANAGE")).toBe(false);
  // SYSTEM_MANAGE keeps its existing Admin override regardless of the grant.
  expect(canAccess(before, "SYSTEM_MANAGE")).toBe(true);
  expect(canAccess(granted, "SYSTEM_MANAGE")).toBe(true);
  // The explicit grant does not leak into unrelated capabilities.
  expect(canAccess(live("STAFF", ["SYSTEM_CONFIG"]), "SYSTEM_MANAGE")).toBe(true); // pre-existing liveUiPermissions mapping, unchanged
  expect(canAccess(granted, "EMPLOYEE_PERMISSIONS_MANAGE")).toBe(false);
});
it("EMAIL_OUTBOX_MANAGE stays compatible with the mock (no maNhanVien) Admin convention", () => {
  expect(canAccess({ id: 1, vaiTro: "ADMIN", isActive: true }, "EMAIL_OUTBOX_MANAGE")).toBe(true);
  expect(canAccess({ id: 2, vaiTro: "STAFF", workGroup: "RECEPTION", isActive: true }, "EMAIL_OUTBOX_MANAGE")).toBe(false);
});
