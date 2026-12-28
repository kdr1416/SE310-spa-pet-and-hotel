import { beforeEach, describe, expect, it, vi } from "vitest";

const http = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), patch: vi.fn() }));
vi.mock("@/services/api/httpClient", () => ({
  default: http,
  IS_MOCK_ENABLED: false,
}));

import { callOperation } from "@/services/api/operationClient";

describe("sprint2Adapter — Cụm 1 (E05, E10b, E09, E13, E50)", () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it("E05 createInternalBooking posts multipart FormData with requestId and vaccination file", async () => {
    http.post.mockResolvedValue({ success: true, data: { maDon: 11, trackingCode: "INT00011" } });
    const file = new File(["img"], "vac.jpg", { type: "image/jpeg" });
    const payload = {
      maKhungGio: 701,
      ngayTra: "2035-01-03",
      lienHe: { hoTen: "Minh", soDienThoai: "0912345678", email: "minh@test.vn" },
      thuCung: [
        {
          tenThuCung: "Corgi",
          loaiPet: "CHO",
          canNangKhaiBao: 8,
          maLoaiPhong: 2,
          dichVu: [{ maCombo: 5, maKhungGio: 701 }],
          vaccinationFile: file,
        },
      ],
    };

    const res = await callOperation("createInternalBooking", payload);
    expect(res.success).toBe(true);
    expect(http.post).toHaveBeenCalledWith("/internal/bookings", expect.any(FormData));
    const form = http.post.mock.calls[0][1];
    const parsed = JSON.parse(form.get("payload"));
    expect(parsed.requestId).toBeTruthy();
    expect(parsed.ngayTra).toBe("2035-01-03");
    expect(parsed.thuCung[0].maLoaiPhong).toBe(2);
    expect(parsed.thuCung[0].dichVu).toEqual([{ maCombo: 5, maKhungGio: 701 }]);
    expect(form.get(parsed.thuCung[0].vaccinationFileKey)).toBe(file);
  });

  it("E10b getBookingDetail calls GET /internal/bookings/:id", async () => {
    http.get.mockResolvedValue({ success: true, data: { maDon: 42 } });
    const res = await callOperation("getBookingDetail", { bookingId: 42 });
    expect(res.data.maDon).toBe(42);
    expect(http.get).toHaveBeenCalledWith("/internal/bookings/42");
  });

  it("E09 cancelTrackingBooking posts public pair + requestId + lyDo", async () => {
    http.post.mockResolvedValue({ success: true, data: { maDon: 42, trangThai: "CANCELLED" } });
    await callOperation(
      "cancelTrackingBooking",
      { soDienThoai: "0912-345-678", trackingCode: " abcd1234 ", lyDo: "Đổi kế hoạch" },
      true,
    );
    expect(http.post).toHaveBeenCalledWith(
      "/tracking/cancel",
      expect.objectContaining({
        soDienThoai: "0912345678",
        trackingCode: "ABCD1234",
        lyDo: "Đổi kế hoạch",
        requestId: expect.any(String),
      }),
    );
  });

  it("E13 rescheduleBooking posts new slot, ngayTra, lyDo and requestId", async () => {
    http.post.mockResolvedValue({ success: true, data: { maDon: 42 } });
    await callOperation("rescheduleBooking", {
      bookingId: 42,
      maKhungGio: 905,
      ngayTra: "2035-02-04",
      lyDo: "Khách bận",
    });
    expect(http.post).toHaveBeenCalledWith(
      "/internal/bookings/42/reschedule",
      expect.objectContaining({
        maKhungGio: 905,
        ngayTra: "2035-02-04",
        lyDo: "Khách bận",
        requestId: expect.any(String),
      }),
    );
  });

  it("E39/E40 send and verify the booking OTP without a token-bound mutation event", async () => {
    http.post.mockResolvedValue({ success: true, data: {} });
    await callOperation("sendBookingOtp", { requestId: "r1", soDienThoai: "0912-345-678", email: " lan@test.vn " }, true);
    expect(http.post).toHaveBeenCalledWith("/otp/challenges", { requestId: "r1", mucDich: "BOOKING", soDienThoai: "0912345678", email: "lan@test.vn" });
    await callOperation("verifyBookingOtp", { challengeId: "r1", maOtp: "123456" }, true);
    expect(http.post).toHaveBeenLastCalledWith("/otp/verify", { challengeId: "r1", maOtp: "123456" });
  });

  it("E50 resendTracking posts soDienThoai, email, optional ngayHen and is not blocked by unsupportedDemoActions", async () => {
    http.post.mockResolvedValue({ success: true, data: { daTiepNhan: true, thongBao: "Đã tiếp nhận" } });
    const res = await callOperation(
      "resendTracking",
      { soDienThoai: "0912345678", email: "khach@test.vn", ngayHen: "2035-02-01" },
      true,
    );
    expect(res.data.daTiepNhan).toBe(true);
    expect(http.post).toHaveBeenCalledWith("/tracking/resend", {
      soDienThoai: "0912345678",
      email: "khach@test.vn",
      ngayHen: "2035-02-01",
    });
  });

  it("propagates real HTTP errors without falling back to mockCall", async () => {
    http.post.mockRejectedValueOnce({
      success: false,
      errorCode: "CAPACITY_EXCEEDED",
      message: "Hết chỗ",
    });
    await expect(
      callOperation("rescheduleBooking", {
        bookingId: 42,
        maKhungGio: 905,
        ngayTra: "2035-02-04",
        lyDo: "Khách bận",
      }),
    ).rejects.toMatchObject({ errorCode: "CAPACITY_EXCEEDED" });
  });
});
