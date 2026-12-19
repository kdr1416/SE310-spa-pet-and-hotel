/**
 * @file httpClient.js
 * Cấu hình Axios instance chuẩn .NET 8/9 Web API Envelope, hỗ trợ Mock Delay,
 * Token injection và Response Interceptors.
 */

import axios from "axios";
import {
  mockBookings,
  mockDichVuList,
  mockComboList,
  mockHeSoCanNang,
  mockLoaiPhong,
  mockCaLamViec,
  mockKhungGioDatLich,
  mockUsers,
} from "./mockData";

// Cờ cấu hình: Ưu tiên gọi Backend .NET nếu VITE_USE_MOCK_API = 'false'
const IS_MOCK_ENABLED = import.meta.env.VITE_USE_MOCK_API !== "false";
const MOCK_LATENCY_MS = 450;

/**
 * Hàm mô phỏng độ trễ mạng (Network Latency)
 * @param {number} ms
 */
export const mockDelay = (ms = MOCK_LATENCY_MS) =>
  new Promise((resolve) => setTimeout(resolve, ms));

/**
 * Chuẩn hóa Envelope phản hồi .NET Web API
 * Envelope: { success: boolean, data: any, message: string, errors: string[] }
 */
export function normalizeEnvelope(
  data,
  message = "Thao tác thành công",
  success = true,
  errors = [],
) {
  return {
    success,
    data,
    message,
    errors,
  };
}

// Khởi tạo Axios Instance
const httpClient = axios.create({
  baseURL: import.meta.env.VITE_API_BASE_URL || "/api",
  timeout: 12000,
  headers: {
    "Content-Type": "application/json",
    Accept: "application/json",
  },
});

// =========================================================================
// 1. REQUEST INTERCEPTOR: Tự động đính kèm JWT Bearer Token
// =========================================================================
httpClient.interceptors.request.use(
  (config) => {
    const token = localStorage.getItem("petspa_auth_token");
    if (token) {
      config.headers.set("Authorization", `Bearer ${token}`, false);
    }
    if (typeof FormData !== "undefined" && config.data instanceof FormData) {
      // Axios keeps the FormData body intact and lets the browser set its boundary.
      config.headers.delete("Content-Type");
    }
    return config;
  },
  (error) => Promise.reject(error),
);

// =========================================================================
// 2. RESPONSE INTERCEPTOR: Unwrap .NET Envelope & Chuẩn hóa lỗi
// =========================================================================
const httpErrorMessages = {
  400: "Yêu cầu không hợp lệ.",
  401: "Phiên làm việc đã hết hạn hoặc bạn chưa đăng nhập.",
  403: "Bạn không có quyền thực hiện thao tác này.",
  404: "Không tìm thấy dữ liệu yêu cầu.",
  409: "Khung giờ đã hết chỗ hoặc dữ liệu bị xung đột.",
  413: "Tệp tải lên vượt quá kích thước cho phép.",
  415: "Định dạng tệp tải lên không được hỗ trợ.",
  422: "Yêu cầu không hợp lệ.",
  429: "Có quá nhiều yêu cầu. Vui lòng thử lại sau.",
  503: "Dịch vụ tạm thời không khả dụng. Vui lòng thử lại sau.",
};

httpClient.interceptors.response.use(
  (response) => {
    // Nếu backend trả về đúng Envelope .NET { success, data, message, errors }
    const resData = response.data;
    if (resData && typeof resData === "object" && "success" in resData) {
      return resData;
    }
    // Nếu backend trả về dữ liệu trần (raw data), tự bọc vào Envelope
    return normalizeEnvelope(resData);
  },
  (error) => {
    if (!error.response) {
      if (error.errorCode) return Promise.reject(error);
      if (error.request) {
        return Promise.reject(normalizeEnvelope(
          null,
          "Không thể kết nối đến máy chủ Backend .NET.",
          false,
          ["Network Error / Server Offline"],
        ));
      }
      return Promise.reject(normalizeEnvelope(
        null,
        error.message || "Có lỗi xảy ra, vui lòng thử lại!",
        false,
      ));
    }

    const { status, data } = error.response;
    const requestToken = error.config?.headers?.get?.("Authorization") ?? error.config?.headers?.Authorization;
    const currentToken = localStorage.getItem("petspa_auth_token");
    const belongsToCurrentSession = !currentToken || requestToken === `Bearer ${currentToken}`;
    if (!IS_MOCK_ENABLED && status === 403 && currentToken && belongsToCurrentSession &&
        !error.config?.skipSessionRefresh && /^\/(admin|internal)\//.test(error.config?.url || "")) {
      window.dispatchEvent(new CustomEvent("auth:forbidden"));
    }
    if (status === 401 && belongsToCurrentSession) {
      localStorage.removeItem("petspa_auth_token");
      localStorage.removeItem("petspa_auth_user");
      sessionStorage.removeItem("petspa_mock_session");
      window.dispatchEvent(new CustomEvent("auth:unauthorized"));
    }

    // Preserve the API error, including errorCode, traceId and field errors.
    if (data?.success === false) {
      return Promise.reject(data);
    }

    const errors = data?.errors;
    if (
      (status === 400 || status === 422) &&
      errors &&
      typeof errors === "object" &&
      !Array.isArray(errors)
    ) {
      // ASP.NET ModelState can return a field-to-messages dictionary.
      const messages = Object.values(errors).flatMap((value) =>
        Array.isArray(value) || typeof value === "string" ? value : [],
      );
      return Promise.reject(normalizeEnvelope(
        null,
        data.title || "Dữ liệu gửi lên không hợp lệ.",
        false,
        messages,
      ));
    }

    const message = data?.message ||
      httpErrorMessages[status] ||
      "Lỗi hệ thống máy chủ .NET. Vui lòng liên hệ Admin.";
    return Promise.reject(normalizeEnvelope(
      null, message, false, Array.isArray(errors) ? errors : [],
    ));
  },
);

// =========================================================================
// 3. MOCK API SERVICE: Sẵn sàng test độc lập cho Frontend
// =========================================================================
export const mockApiService = {
  // --- AUTH ---
  async login(tenDangNhap, matKhau) {
    await mockDelay(500);
    const user = mockUsers.find((u) => u.tenDangNhap === tenDangNhap);
    if (!user || matKhau !== "123456") {
      const err = normalizeEnvelope(
        null,
        "Tên đăng nhập hoặc mật khẩu không chính xác",
        false,
        ["Invalid Credentials"],
      );
      return Promise.reject(err);
    }
    const token = `fake-jwt-token-for-${user.tenDangNhap}-${Date.now()}`;
    return normalizeEnvelope(
      {
        token,
        expiresIn: 3600 * 8,
        user,
      },
      "Đăng nhập thành công",
    );
  },

  // --- BOOKINGS (LỊCH HẸN) ---
  async getBookings(filters = {}) {
    await mockDelay(350);
    let result = [...mockBookings];
    if (filters.status) {
      result = result.filter((b) => b.trangThai === filters.status);
    }
    if (filters.search) {
      const q = filters.search.toLowerCase();
      result = result.filter(
        (b) =>
          b.trackingCode.toLowerCase().includes(q) ||
          b.khachHang?.tenKhachHang?.toLowerCase().includes(q) ||
          b.khachHang?.soDienThoai?.includes(q),
      );
    }
    return normalizeEnvelope(result, "Lấy danh sách lịch hẹn thành công");
  },

  async getBookingByTracking(trackingCode, soDienThoai) {
    await mockDelay(400);
    const booking = mockBookings.find(
      (b) => b.trackingCode.toUpperCase() === trackingCode.toUpperCase(),
    );
    if (!booking) {
      return Promise.reject(
        normalizeEnvelope(
          null,
          "Không tìm thấy đơn đặt lịch với thông tin đã cung cấp",
          false,
          ["Not Found"],
        ),
      );
    }
    // BR-01: Kiểm tra SĐT nếu có truyền
    if (soDienThoai && booking.khachHang?.soDienThoai !== soDienThoai) {
      return Promise.reject(
        normalizeEnvelope(
          null,
          "Số điện thoại không khớp với mã Tracking",
          false,
          ["Invalid Phone Number"],
        ),
      );
    }
    return normalizeEnvelope(booking, "Tra cứu thành công");
  },

  // --- CHECK-IN TẠI QUẦY (UC23, BR-04) ---
  async checkInPet(chiTietDonId, canNangThucTe, tinhTrangLong) {
    await mockDelay(500);
    for (const booking of mockBookings) {
      const item = booking.chiTietDonList.find((c) => c.id === chiTietDonId);
      if (item) {
        item.canNangThucTe = canNangThucTe;
        item.tinhTrangLong = tinhTrangLong;

        // Tính hệ số cân nặng
        const matchedHeSo = mockHeSoCanNang.find(
          (h) => canNangThucTe >= h.canNangTu && canNangThucTe <= h.canNangDen,
        );
        const heSo = matchedHeSo ? matchedHeSo.heSo : 1.0;

        const basePrice = item.combo
          ? item.combo.giaCombo
          : item.dichVu?.giaCoBan || 150000;
        item.donGiaChot = basePrice * heSo;
        item.trangThaiChamSoc = "WAITING";
        booking.trangThai = "IN_PROGRESS";

        return normalizeEnvelope(
          {
            chiTietDon: item,
            donGiaChot: item.donGiaChot,
            heSo,
          },
          "Tiếp nhận thú cưng và chốt giá thành công",
        );
      }
    }
    return Promise.reject(
      normalizeEnvelope(null, "Không tìm thấy chi tiết đơn", false),
    );
  },

  // --- MASTER DATA ---
  async getDichVuList() {
    await mockDelay(250);
    return normalizeEnvelope(mockDichVuList);
  },

  async getComboList() {
    await mockDelay(250);
    return normalizeEnvelope(mockComboList);
  },

  async getKhungGioList(ngay) {
    await mockDelay(300);
    const list = mockKhungGioDatLich.filter((k) => !ngay || k.ngay === ngay);
    return normalizeEnvelope(list);
  },
};

export default httpClient;
export { IS_MOCK_ENABLED };
