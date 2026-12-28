const grants = {
  ADMIN: [
    "BOOKING_READ",
    "BOOKING_MANAGE",
    "CARE_UPDATE",
    "SCHEDULE_SELF",
    "FINANCE_MANAGE",
    "STAFF_MANAGE",
    "SYSTEM_MANAGE",
    "EMAIL_OUTBOX_MANAGE",
  ],
  RECEPTION: ["BOOKING_READ", "BOOKING_MANAGE", "SCHEDULE_SELF"],
  SPA: ["BOOKING_READ", "CARE_UPDATE", "SCHEDULE_SELF"],
  BASE_STAFF: ["BOOKING_READ", "SCHEDULE_SELF"],
};
// UI visibility capabilities can correspond to several backend permissions.
const liveUiPermissions = new Map([
  ["BOOKING_READ", ["BOOKING_APPROVE", "BOOKING_CREATE", "CUSTOMER_LOOKUP"]],
  ["BOOKING_MANAGE", ["BOOKING_APPROVE", "BOOKING_CREATE", "BOOKING_RESCHEDULE"]],
  ["CARE_UPDATE", ["CARE_UPDATE"]],
  ["SCHEDULE_SELF", ["SCHEDULE_REGISTER"]],
  ["FINANCE_MANAGE", ["INVOICE_CREATE", "INVOICE_COLLECT", "INVOICE_REVOKE", "DEPOSIT_CONFIRM", "DEPOSIT_REFUND"]],
  ["STAFF_MANAGE", ["SCHEDULE_APPROVE", "PERMISSION_MANAGE"]],
  ["SYSTEM_MANAGE", ["SYSTEM_CONFIG"]],
  ["REPORT_VIEW", ["REPORT_READ"]],
]);

const knownBackendPermissions = new Set([
  "BOOKING_CREATE",
  "BOOKING_APPROVE",
  "BOOKING_RESCHEDULE",
  "CUSTOMER_LOOKUP",
  "CHECKIN_PERFORM",
  "CARE_UPDATE",
  "PHOTO_UPLOAD",
  "PET_HANDOVER",
  "INVOICE_CREATE",
  "INVOICE_COLLECT",
  "INVOICE_REVOKE",
  "DEPOSIT_CONFIRM",
  "DEPOSIT_REFUND",
  "PET_CANCEL_LINE",
  "EARLY_HANDOVER_APPROVE",
  "SCHEDULE_REGISTER",
  "SCHEDULE_APPROVE",
  "PERMISSION_MANAGE",
  "SYSTEM_CONFIG",
  "REVIEW_READ",
  "TRACKING_UNLOCK",
  "PHOTO_EXCEPTION_APPROVE",
  "REPORT_READ",
]);

export function canAccess(user, capability) {
  if (!["ADMIN", "STAFF"].includes(user?.vaiTro)) return false;

  // Seed actors retain their workGroup grants even when the API runs live.
  if (user.maNhanVien != null) {
    if ((user.dangHoatDong ?? user.isActive) === false) return false;
    const permissions = Array.isArray(user.quyen) ? user.quyen : [];
    // Mirrors backend E65/E66: Admin role AND an explicit SYSTEM_CONFIG grant. No Admin override, no implicit grant.
    if (capability === "EMAIL_OUTBOX_MANAGE")
      return user.vaiTro === "ADMIN" && permissions.includes("SYSTEM_CONFIG");
    if (capability === "EMPLOYEE_PERMISSIONS_MANAGE")
      return (user.dangHoatDong ?? user.isActive) === true && user.vaiTro === "ADMIN" && permissions.includes("PERMISSION_MANAGE");
    const required = liveUiPermissions.get(capability);
    if (capability === "REPORT_READ" || required?.includes("REPORT_READ"))
      return permissions.includes("REPORT_READ");
    if (capability === "CUSTOMER_RISK_MANAGE")
      return user.vaiTro === "ADMIN" && permissions.includes("CUSTOMER_RISK_MANAGE");
    if (!required) {
      return (
        (user.vaiTro === "ADMIN" && knownBackendPermissions.has(capability)) ||
        permissions.includes(capability)
      );
    }
    return (
      user.vaiTro === "ADMIN" ||
      required.some((permission) => permissions.includes(permission))
    );
  }

  if (user.isActive === false) return false;
  if (capability === "EMPLOYEE_PERMISSIONS_MANAGE") return user.vaiTro === "ADMIN";
  const group =
    user.vaiTro === "ADMIN"
      ? "ADMIN"
      : user.workGroup || "BASE_STAFF";
  return !!grants[group]?.includes(capability);
}
export function hasExplicitGrant(user, grant) {
  if (!["ADMIN", "STAFF"].includes(user?.vaiTro)) return false;
  if (user.maNhanVien != null) {
    if ((user.dangHoatDong ?? user.isActive) === false) return false;
    return Array.isArray(user.quyen) && user.quyen.includes(grant);
  }
  return canAccess(user, grant);
}

export function resolveHomeRoute(user) {
  if (user?.vaiTro === "ADMIN") return "/admin/overview";
  if (canAccess(user, "BOOKING_READ")) return "/staff/overview";
  if (canAccess(user, "CARE_UPDATE")) return "/staff/care-tasks";
  if (canAccess(user, "SCHEDULE_SELF")) return "/staff/dashboard";
  if (canAccess(user, "REPORT_VIEW")) return "/staff/reports";
  return "/staff/settings";
}

export function requireAccess(user, capability) {
  if (!canAccess(user, capability))
    throw new Error("Bạn không có quyền thực hiện thao tác này.");
}
