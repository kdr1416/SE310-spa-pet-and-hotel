// Presentation-only labels for the employee permission screens. No authorization policy lives here:
// who may hold or grant a permission always comes from the API catalog (chiAdmin) and the backend.
const ROLE_LABELS = { ADMIN: "Quản trị viên", STAFF: "Nhân viên" };
export const roleLabel = (role) => ROLE_LABELS[role] ?? role ?? "—";

// Business domains of permission codes, derived from the code prefix. Unknown prefixes fall into "Khác".
const GROUPS = [
  { key: "booking", label: "Đặt lịch & khách hàng", prefixes: ["BOOKING_", "CUSTOMER_", "CHECKIN_", "CATALOG_"] },
  { key: "care", label: "Chăm sóc & thú cưng", prefixes: ["CARE_", "PHOTO_", "PET_", "EARLY_", "TRACKING_"] },
  { key: "finance", label: "Hóa đơn & tiền cọc", prefixes: ["INVOICE_", "DEPOSIT_"] },
  { key: "schedule", label: "Lịch làm việc", prefixes: ["SCHEDULE_"] },
  { key: "report", label: "Báo cáo & đánh giá", prefixes: ["REPORT_", "REVIEW_"] },
  { key: "system", label: "Quản trị hệ thống", prefixes: ["PERMISSION_", "SYSTEM_"] },
];
const OTHER = { key: "other", label: "Khác" };
export function permissionGroup(code) {
  const index = GROUPS.findIndex((g) => g.prefixes.some((p) => String(code).startsWith(p)));
  return index < 0 ? { ...OTHER, order: GROUPS.length } : { key: GROUPS[index].key, label: GROUPS[index].label, order: index };
}

// Vietnamese-insensitive search: "cham soc" finds "Chăm sóc", "dat" finds "Đặt".
export const normalizeSearch = (value) => String(value ?? "").normalize("NFD").replace(/[\u0300-\u036f]/g, "").replace(/đ/gi, "d").toLowerCase();

// The API catalog currently returns the code as the display name (tenQuyen === maQuyen), so the UI falls back to this
// Vietnamese display table. Display text only: it never decides who may hold or grant a permission.
const PERMISSION_LABELS = {
  BOOKING_APPROVE: "Duyệt booking", BOOKING_CREATE: "Tạo booking", BOOKING_RESCHEDULE: "Đổi lịch booking",
  CARE_UPDATE: "Cập nhật chăm sóc", CATALOG_VIEW: "Xem danh mục dịch vụ", CHECKIN_PERFORM: "Check-in thú cưng",
  CUSTOMER_LOOKUP: "Tra cứu khách hàng", CUSTOMER_RISK_MANAGE: "Quản lý khách cần lưu ý",
  DEPOSIT_CONFIRM: "Xác nhận tiền cọc", DEPOSIT_REFUND: "Hoàn tiền cọc", EARLY_HANDOVER_APPROVE: "Duyệt bàn giao sớm",
  INVOICE_COLLECT: "Thu tiền hóa đơn", INVOICE_CREATE: "Tạo hóa đơn", INVOICE_REVOKE: "Thu hồi hóa đơn",
  PERMISSION_MANAGE: "Quản lý vai trò và quyền", PET_CANCEL_LINE: "Hủy dòng dịch vụ thú cưng", PET_HANDOVER: "Bàn giao thú cưng",
  PHOTO_EXCEPTION_APPROVE: "Duyệt ngoại lệ ảnh chăm sóc", PHOTO_UPLOAD: "Tải ảnh chăm sóc",
  REPORT_READ: "Xem báo cáo", REVIEW_READ: "Xem đánh giá", SCHEDULE_APPROVE: "Duyệt lịch làm việc",
  SCHEDULE_REGISTER: "Đăng ký lịch làm việc", SYSTEM_CONFIG: "Cấu hình hệ thống",
  TRACKING_UNLOCK: "Mở khóa theo dõi", TRACKING_VIEW: "Xem theo dõi thú cưng",
};
export function permissionLabel(code, catalogName) {
  if (catalogName && catalogName !== code) return catalogName;
  return PERMISSION_LABELS[code] ?? catalogName ?? code;
}
