/**
 * @file formatters.js
 * Tiện ích định dạng tiền tệ, ngày giờ và bảng ánh xạ nhãn duy nhất cho toàn bộ enum (R6.1)
 */

const UNKNOWN_BADGE = {
  label: "Không xác định",
  colorClass: "bg-slate-100 text-slate-700 border-slate-300",
  dotClass: "bg-slate-400",
};

export const ENUM_BADGES = {
  // BookingState
  BookingState: {
    PENDING: {
      label: "Chờ duyệt",
      colorClass: "bg-amber-50 text-amber-800 border-amber-200",
      dotClass: "bg-amber-500",
    },
    CONFIRMED: {
      label: "Đã xác nhận",
      colorClass: "bg-sky-50 text-sky-800 border-sky-200",
      dotClass: "bg-sky-500",
    },
    IN_PROGRESS: {
      label: "Đang thực hiện",
      colorClass: "bg-blue-50 text-blue-800 border-blue-200",
      dotClass: "bg-blue-500 animate-pulse",
    },
    READY: {
      label: "Chờ nhận pet",
      colorClass: "bg-emerald-50 text-emerald-800 border-emerald-200",
      dotClass: "bg-emerald-500",
    },
    COMPLETED: {
      label: "Hoàn thành",
      colorClass: "bg-teal-50 text-teal-800 border-teal-200",
      dotClass: "bg-teal-500",
    },
    CANCELLED: {
      label: "Đã hủy",
      colorClass: "bg-rose-50 text-rose-800 border-rose-200",
      dotClass: "bg-rose-500",
    },
  },

  // PetCareState
  PetCareState: {
    NOT_ARRIVED: {
      label: "Chưa tiếp nhận",
      colorClass: "bg-slate-100 text-slate-700 border-slate-200",
      dotClass: "bg-slate-400",
    },
    WAITING: {
      label: "Chờ chăm sóc",
      colorClass: "bg-amber-50 text-amber-800 border-amber-200",
      dotClass: "bg-amber-500",
    },
    IN_PROGRESS: {
      label: "Đang chăm sóc",
      colorClass: "bg-blue-50 text-blue-800 border-blue-200",
      dotClass: "bg-blue-500 animate-pulse",
    },
    PAUSED: {
      label: "Tạm dừng (Phát sinh)",
      colorClass: "bg-orange-50 text-orange-800 border-orange-200",
      dotClass: "bg-orange-500",
    },
    READY: {
      label: "Sẵn sàng đón bé",
      colorClass: "bg-emerald-50 text-emerald-800 border-emerald-200",
      dotClass: "bg-emerald-500",
    },
    DONE: {
      label: "Hoàn tất dịch vụ",
      colorClass: "bg-teal-50 text-teal-800 border-teal-200",
      dotClass: "bg-teal-500",
    },
    CANCELLED: {
      label: "Đã hủy bé",
      colorClass: "bg-rose-50 text-rose-800 border-rose-200",
      dotClass: "bg-rose-500",
    },
  },

  // InvoiceState
  InvoiceState: {
    UNPAID: {
      label: "Chờ thanh toán",
      colorClass: "bg-amber-50 text-amber-800 border-amber-200",
      dotClass: "bg-amber-500",
    },
    PAID: {
      label: "Đã thanh toán",
      colorClass: "bg-emerald-50 text-emerald-800 border-emerald-200",
      dotClass: "bg-emerald-500",
    },
    REVOKED: {
      label: "Đã thu hồi",
      colorClass: "bg-rose-50 text-rose-800 border-rose-200",
      dotClass: "bg-rose-500",
    },
  },

  // ShiftRegistrationState
  ShiftRegistrationState: {
    PENDING: {
      label: "Chờ duyệt ca",
      colorClass: "bg-amber-50 text-amber-800 border-amber-200",
      dotClass: "bg-amber-500",
    },
    APPROVED: {
      label: "Đã duyệt ca",
      colorClass: "bg-emerald-50 text-emerald-800 border-emerald-200",
      dotClass: "bg-emerald-500",
    },
    REJECTED: {
      label: "Từ chối ca",
      colorClass: "bg-rose-50 text-rose-800 border-rose-200",
      dotClass: "bg-rose-500",
    },
  },

  // OrderServiceState
  OrderServiceState: {
    CHO_THUC_HIEN: {
      label: "Chờ thực hiện",
      colorClass: "bg-amber-50 text-amber-800 border-amber-200",
      dotClass: "bg-amber-500",
    },
    HOAN_TAT: {
      label: "Hoàn tất",
      colorClass: "bg-emerald-50 text-emerald-800 border-emerald-200",
      dotClass: "bg-emerald-500",
    },
    HUY: {
      label: "Đã hủy",
      colorClass: "bg-rose-50 text-rose-800 border-rose-200",
      dotClass: "bg-rose-500",
    },
  },

  // DepositRequestState
  DepositRequestState: {
    CHO_THU: {
      label: "Chờ thu cọc",
      colorClass: "bg-amber-50 text-amber-800 border-amber-200",
      dotClass: "bg-amber-500",
    },
    DA_DAP_UNG: {
      label: "Đã nhận đủ cọc",
      colorClass: "bg-emerald-50 text-emerald-800 border-emerald-200",
      dotClass: "bg-emerald-500",
    },
    HET_HAN: {
      label: "Hết hạn cọc",
      colorClass: "bg-rose-50 text-rose-800 border-rose-200",
      dotClass: "bg-rose-500",
    },
    HUY: {
      label: "Hủy yêu cầu cọc",
      colorClass: "bg-slate-100 text-slate-700 border-slate-200",
      dotClass: "bg-slate-400",
    },
  },

  // RefundState
  RefundState: {
    CHO_HOAN: {
      label: "Chờ hoàn tiền",
      colorClass: "bg-amber-50 text-amber-800 border-amber-200",
      dotClass: "bg-amber-500",
    },
    DA_HOAN: {
      label: "Đã hoàn tiền",
      colorClass: "bg-emerald-50 text-emerald-800 border-emerald-200",
      dotClass: "bg-emerald-500",
    },
  },

  // CancellationType
  CancellationType: {
    CUSTOMER_CANCELLED: {
      label: "Khách tự hủy",
      colorClass: "bg-slate-100 text-slate-700 border-slate-200",
      dotClass: "bg-slate-500",
    },
    STAFF_REJECTED: {
      label: "Cửa hàng từ chối",
      colorClass: "bg-rose-50 text-rose-800 border-rose-200",
      dotClass: "bg-rose-500",
    },
    NO_SHOW: {
      label: "Khách không đến (No-show)",
      colorClass: "bg-amber-50 text-amber-800 border-amber-200",
      dotClass: "bg-amber-600",
    },
    STAFF_CANCELLED: {
      label: "Cửa hàng hủy",
      colorClass: "bg-rose-50 text-rose-800 border-rose-200",
      dotClass: "bg-rose-500",
    },
  },

  // EmailDelivery
  EmailDelivery: {
    QUEUED: {
      label: "Đang chờ gửi email",
      colorClass: "bg-sky-50 text-sky-800 border-sky-200",
      dotClass: "bg-sky-500",
    },
    SENT: {
      label: "Đã gửi email",
      colorClass: "bg-emerald-50 text-emerald-800 border-emerald-200",
      dotClass: "bg-emerald-500",
    },
    FAILED: {
      label: "Gửi email thất bại",
      colorClass: "bg-rose-50 text-rose-800 border-rose-200",
      dotClass: "bg-rose-500",
    },
  },

  // CustomerRiskLevel (M2)
  CustomerRiskLevel: {
    NONE: {
      label: "Bình thường",
      colorClass: "bg-slate-100 text-slate-700 border-slate-200",
      dotClass: "bg-slate-400",
    },
    WARNING: {
      label: "Khách cần lưu ý",
      colorClass: "bg-amber-50 text-amber-800 border-amber-200",
      dotClass: "bg-amber-500",
    },
    BLOCKED: {
      label: "Chặn đặt online",
      colorClass: "bg-rose-50 text-rose-800 border-rose-200",
      dotClass: "bg-rose-600",
    },
  },

  // PetType
  PetType: {
    CHO: {
      label: "Chó",
      colorClass: "bg-sky-50 text-sky-800 border-sky-200",
      dotClass: "bg-sky-500",
    },
    MEO: {
      label: "Mèo",
      colorClass: "bg-purple-50 text-purple-800 border-purple-200",
      dotClass: "bg-purple-500",
    },
  },

  // SizeBand
  ActiveState: {
    ACTIVE: { label: "Đang hoạt động", colorClass: "bg-emerald-50 text-emerald-800 border-emerald-200", dotClass: "bg-emerald-500" },
    INACTIVE: { label: "Đã tắt", colorClass: "bg-slate-100 text-slate-600 border-slate-200", dotClass: "bg-slate-400" },
  },

  SizeBand: {
    S: { label: "Size S", colorClass: "bg-slate-100 text-slate-700 border-slate-200", dotClass: "bg-slate-500" },
    M: { label: "Size M", colorClass: "bg-slate-100 text-slate-700 border-slate-200", dotClass: "bg-slate-500" },
    L: { label: "Size L", colorClass: "bg-slate-100 text-slate-700 border-slate-200", dotClass: "bg-slate-500" },
    XL: { label: "Size XL", colorClass: "bg-slate-100 text-slate-700 border-slate-200", dotClass: "bg-slate-500" },
  },

  // Role
  Role: {
    ADMIN: {
      label: "Quản trị viên",
      colorClass: "bg-indigo-50 text-indigo-800 border-indigo-200",
      dotClass: "bg-indigo-500",
    },
    STAFF: {
      label: "Nhân viên",
      colorClass: "bg-slate-100 text-slate-700 border-slate-200",
      dotClass: "bg-slate-500",
    },
  },

  // PaymentMethod
  PaymentMethod: {
    CASH: {
      label: "Tiền mặt",
      colorClass: "bg-emerald-50 text-emerald-800 border-emerald-200",
      dotClass: "bg-emerald-500",
    },
    BANK_TRANSFER: {
      label: "Chuyển khoản",
      colorClass: "bg-sky-50 text-sky-800 border-sky-200",
      dotClass: "bg-sky-500",
    },
  },

  // PriceDecision
  PriceDecision: {
    SIZE_THUC_TE: {
      label: "Tính theo size thực tế",
      colorClass: "bg-blue-50 text-blue-800 border-blue-200",
      dotClass: "bg-blue-500",
    },
    THU_GON: {
      label: "Thu gọn dịch vụ",
      colorClass: "bg-amber-50 text-amber-800 border-amber-200",
      dotClass: "bg-amber-500",
    },
  },

  // FurCondition
  FurCondition: {
    BINH_THUONG: {
      label: "Lông bình thường",
      colorClass: "bg-emerald-50 text-emerald-800 border-emerald-200",
      dotClass: "bg-emerald-500",
    },
    ROI_NHE: {
      label: "Rối nhẹ",
      colorClass: "bg-amber-50 text-amber-800 border-amber-200",
      dotClass: "bg-amber-500",
    },
    ROI_NANG: {
      label: "Rối nặng / Bết lông",
      colorClass: "bg-rose-50 text-rose-800 border-rose-200",
      dotClass: "bg-rose-500",
    },
    RUNG_NHIEU: {
      label: "Rụng nhiều",
      colorClass: "bg-orange-50 text-orange-800 border-orange-200",
      dotClass: "bg-orange-500",
    },
    NHAY_CAM: {
      label: "Da nhạy cảm",
      colorClass: "bg-purple-50 text-purple-800 border-purple-200",
      dotClass: "bg-purple-500",
    },
  },

  // ServiceType (loaiDichVu)
  ServiceType: {
    SPA: {
      label: "Spa tổng hợp",
      colorClass: "bg-sky-50 text-sky-800 border-sky-200",
      dotClass: "bg-sky-500",
    },
    SPA_BASIC: {
      label: "Spa cơ bản",
      colorClass: "bg-sky-50 text-sky-800 border-sky-200",
      dotClass: "bg-sky-500",
    },
    SPA_ADVANCED: {
      label: "Spa nâng cao",
      colorClass: "bg-indigo-50 text-indigo-800 border-indigo-200",
      dotClass: "bg-indigo-500",
    },
    HEALTHCARE: {
      label: "Chăm sóc sức khỏe",
      colorClass: "bg-emerald-50 text-emerald-800 border-emerald-200",
      dotClass: "bg-emerald-500",
    },
  },

  // LoaiKhoan (InvoiceLine)
  InvoiceLineType: {
    SPA: {
      label: "Dịch vụ Spa",
      colorClass: "bg-sky-50 text-sky-800 border-sky-200",
      dotClass: "bg-sky-500",
    },
    HOTEL: {
      label: "Lưu trú Hotel",
      colorClass: "bg-indigo-50 text-indigo-800 border-indigo-200",
      dotClass: "bg-indigo-500",
    },
    PHU_PHI: {
      label: "Phụ phí",
      colorClass: "bg-amber-50 text-amber-800 border-amber-200",
      dotClass: "bg-amber-500",
    },
  },
};

/**
 * Tra cứu cấu hình badge theo domain và giá trị enum.
 * Giá trị lạ trả về nhãn "Không xác định" (AC6.2).
 * @param {string} domain
 * @param {string|null|undefined} value
 */
export function getEnumBadge(domain, value) {
  if (!value) return { ...UNKNOWN_BADGE };
  const domainMap = ENUM_BADGES[domain];
  if (domainMap && Object.prototype.hasOwnProperty.call(domainMap, value)) {
    return { ...domainMap[value] };
  }
  if (!domain) {
    for (const map of Object.values(ENUM_BADGES)) {
      if (Object.prototype.hasOwnProperty.call(map, value)) {
        return { ...map[value] };
      }
    }
  }
  return { ...UNKNOWN_BADGE };
}

/**
 * Trả về nhãn tiếng Việt thuần cho bất kỳ enum nào (AC6.2).
 * @param {string} domain
 * @param {string|null|undefined} value
 * @returns {string}
 */
export function formatEnumLabel(domain, value) {
  return getEnumBadge(domain, value).label;
}

export function formatCurrency(amount) {
  if (amount === undefined || amount === null || isNaN(amount)) return "0 ₫";
  return new Intl.NumberFormat("vi-VN", {
    style: "currency",
    currency: "VND",
    maximumFractionDigits: 0,
  }).format(Number(amount));
}

export function formatDateTime(dateStr) {
  if (!dateStr) return "--:--";
  const date = new Date(dateStr);
  return new Intl.DateTimeFormat("vi-VN", {
    hour: "2-digit",
    minute: "2-digit",
    day: "2-digit",
    month: "2-digit",
    year: "numeric",
    timeZone: "Asia/Ho_Chi_Minh",
  }).format(date);
}

export function formatDate(dateStr) {
  if (!dateStr) return "--/--/----";
  const date = new Date(dateStr);
  return new Intl.DateTimeFormat("vi-VN", {
    day: "2-digit",
    month: "2-digit",
    year: "numeric",
  }).format(date);
}

export function formatTime(timeStr) {
  if (!timeStr) return "--:--";
  if (timeStr.includes(":")) {
    const parts = timeStr.split(":");
    return `${parts[0]}:${parts[1]}`;
  }
  return timeStr;
}

export function getCareStatusBadge(status) {
  return getEnumBadge("PetCareState", status);
}

export function getBookingStatusBadge(status) {
  return getEnumBadge("BookingState", status);
}

export function getCustomerRiskBadge(status) {
  return getEnumBadge("CustomerRiskLevel", status);
}

/** Catalog price text shared by the service card and its detail dialog. */
export function formatCatalogPrice(item) {
  if (!Number.isFinite(item?.price)) return "Chưa có giá";
  return item.category === "Hotel" ? `${formatCurrency(item.price)} / đêm` : `Từ ${formatCurrency(item.price)}`;
}
