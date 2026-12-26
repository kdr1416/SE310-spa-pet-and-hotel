// @vitest-environment jsdom
import { flushPromises, mount } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import LiveSpaBookingDetail from "../../src/components/booking/LiveSpaBookingDetail.vue";
import { useAuthStore } from "../../src/stores/auth";

const bookingApi = vi.hoisted(() => ({
  cancelBooking: vi.fn(),
  reviewBooking: vi.fn(),
  rescheduleBooking: vi.fn(),
}));
vi.mock("../../src/services/api/bookingService", () => ({ bookingService: bookingApi }));
vi.mock("../../src/services/api/catalogService", () => ({ catalogService: { catalog: vi.fn(), getBookingOptions: vi.fn() } }));
vi.mock("../../src/services/api/financeService", () => ({ financeService: { confirmDepositReceipt: vi.fn() } }));

function makeBooking(overrides = {}) {
  return {
    maDon: 42,
    trackingCode: "SPATEST1",
    trangThai: "CONFIRMED",
    batDauDuKien: "2026-12-15T05:00:00Z", // 12:00 Asia/Ho_Chi_Minh
    ketThucDuKien: "2026-12-15T07:00:00Z",
    mocCuoiCa: "2026-12-15T05:00:00Z", // 12:00 Asia/Ho_Chi_Minh -> +30m = 12:30
    canhBao: { muc: "WARNING", lyDo: "Hay vắng hẹn" },
    thuCung: [{ maChiTietDon: 101, tenThuCung: "Milo", trangThai: "NOT_ARRIVED", dichVu: [] }],
    hoaDon: null,
    tienCoc: null,
    ...overrides,
  };
}

function mountDetail(booking, role = "STAFF", permissions = ["BOOKING_APPROVE"]) {
  const pinia = createPinia();
  setActivePinia(pinia);
  const auth = useAuthStore();
  auth.user = { maNhanVien: 2, vaiTro: role, quyen: permissions, dangHoatDong: true };
  return mount(LiveSpaBookingDetail, {
    props: { booking },
    global: {
      plugins: [pinia],
      stubs: {
        Dialog: { props: ["visible", "header"], template: '<section v-if="visible" data-testid="dialog-stub"><slot /></section>' },
        LiveBookingFeesPanel: true,
        LiveSpaInvoice: true,
        AssigneeSelect: true,
      },
    },
  });
}

beforeEach(() => {
  vi.useFakeTimers();
  bookingApi.cancelBooking.mockReset();
});

afterEach(() => {
  vi.useRealTimers();
});

describe("LiveSpaBookingDetail UX-6C-03 (CONFIRMED cancel / NO_SHOW)", () => {
  it("hides cancel/NO_SHOW section if any pet has checked in or status is not CONFIRMED", () => {
    vi.setSystemTime(new Date("2026-12-15T06:00:00Z"));
    const checkedIn = mountDetail(makeBooking({ thuCung: [{ maChiTietDon: 101, tenThuCung: "Milo", trangThai: "WAITING", dichVu: [] }] }));
    expect(checkedIn.find('[data-testid="confirmed-cancel-section"]').exists()).toBe(false);

    const pending = mountDetail(makeBooking({ trangThai: "PENDING" }));
    expect(pending.find('[data-testid="confirmed-cancel-section"]').exists()).toBe(false);
  });

  it("disables NO_SHOW before mocCuoiCa + 30m with Asia/Ho_Chi_Minh HH:mm hint and disables staff cancel within 2h of batDauDuKien", () => {
    // 11:30 Asia/Ho_Chi_Minh (04:30Z): within 2h of 12:00 batDauDuKien AND before 12:30 mocCuoiCa+30m
    vi.setSystemTime(new Date("2026-12-15T04:30:00Z"));
    const wrapper = mountDetail(makeBooking(), "STAFF", ["BOOKING_APPROVE"]);

    const section = wrapper.get('[data-testid="confirmed-cancel-section"]');
    expect(section.text()).toContain("Chỉ đánh dấu vắng hẹn sau 12:30");
    expect(section.text()).toContain("Cần Admin hủy trong vòng 2 giờ trước giờ hẹn");
    expect(wrapper.get('option[value="NO_SHOW"]').attributes("disabled")).toBeDefined();
    expect(wrapper.get('option[value="STAFF_CANCELLED"]').attributes("disabled")).toBeDefined();
    expect(wrapper.get('option[value="CUSTOMER_CANCELLED"]').attributes("disabled")).toBeDefined();
    expect(wrapper.get('[data-testid="open-cancel-dialog"]').attributes("disabled")).toBeDefined();
  });

  it("auto-composes default NO_SHOW reason after mocCuoiCa + 30m, retries uncertain with same requestId, and emits changed", async () => {
    // 12:35 Asia/Ho_Chi_Minh (05:35Z): after 12:30 mocCuoiCa+30m
    vi.setSystemTime(new Date("2026-12-15T05:35:00Z"));
    bookingApi.cancelBooking
      .mockRejectedValueOnce({ errorCode: "TEMPORARY_FAILURE", message: "Mất kết nối tạm thời" })
      .mockResolvedValueOnce({ success: true, data: { maDon: 42, trangThai: "CANCELLED" } });

    const wrapper = mountDetail(makeBooking(), "ADMIN", ["BOOKING_APPROVE"]);
    await wrapper.get('[data-testid="cancel-type-select"]').setValue("NO_SHOW");
    await wrapper.get('[data-testid="open-cancel-dialog"]').trigger("click");

    // Submit with blank note -> auto-composes "Khách không liên hệ"
    await wrapper.get('[data-testid="dialog-stub"] form').trigger("submit");
    await flushPromises();

    expect(bookingApi.cancelBooking).toHaveBeenCalledTimes(1);
    const firstPayload = bookingApi.cancelBooking.mock.calls[0][0];
    expect(firstPayload.loaiHuy).toBe("NO_SHOW");
    expect(firstPayload.lyDo).toBe("Khách không liên hệ");
    expect(firstPayload.requestId).toBeTruthy();
    expect(wrapper.get('[data-testid="dialog-stub"] [role="alert"]').text()).toContain("Mất kết nối tạm thời");

    // Retry uncertain reuses the exact same requestId
    await wrapper.get('[data-testid="dialog-stub"] form').trigger("submit");
    await flushPromises();

    expect(bookingApi.cancelBooking).toHaveBeenCalledTimes(2);
    expect(bookingApi.cancelBooking.mock.calls[1][0].requestId).toBe(firstPayload.requestId);
    expect(wrapper.emitted("changed")?.[0]?.[0]).toMatchObject({ trangThai: "CANCELLED", booking: { maDon: 42, trangThai: "CANCELLED" } });
  });
});

describe("Wave2 2C receptionist detail", () => {
  it("clears the previous deposit success message when the receptionist then confirms the booking", async () => {
    const { financeService } = await import("../../src/services/api/financeService");
    financeService.confirmDepositReceipt.mockResolvedValue({ success: true, data: {} });
    bookingApi.reviewBooking.mockResolvedValue({ success: true, data: { trangThai: "CONFIRMED" } });
    const wrapper = mountDetail(makeBooking({ trangThai: "PENDING", tienCoc: { maTienCoc: 9, trangThaiYeuCau: "CHO_THU", soTienYeuCau: 100000 } }), "STAFF", ["BOOKING_APPROVE", "DEPOSIT_CONFIRM"]);
    await wrapper.get('[data-testid="deposit-bank"]').setValue("VCB");
    await wrapper.get('[data-testid="deposit-ref"]').setValue("TXN001");
    await wrapper.get('[data-testid="inline-deposit-form"]').trigger("submit"); await flushPromises();
    expect(wrapper.text()).toContain("Đã xác nhận thu cọc.");
    await wrapper.findAll("form").find(f => f.text().includes("Xác nhận đơn")).trigger("submit"); await flushPromises();
    expect(wrapper.text()).not.toContain("Đã xác nhận thu cọc.");
    expect(wrapper.text()).toContain("Đã xác nhận đơn.");
    wrapper.unmount();
  });
  it("shows the room type name instead of a raw room id", async () => {
    const { catalogService } = await import("../../src/services/api/catalogService");
    catalogService.catalog.mockResolvedValue({ success: true, data: { services: [], combos: [], rooms: [{ id: 2, tenPhong: "Phòng VIP" }] } });
    const wrapper = mountDetail(makeBooking({ thuCung: [{ maChiTietDon: 101, tenThuCung: "Milo", trangThai: "NOT_ARRIVED", maLoaiPhong: 2, dichVu: [] }] }));
    await flushPromises();
    expect(wrapper.text()).toContain("Phòng VIP");
    expect(wrapper.text()).not.toMatch(/Phòng #\d/);
    wrapper.unmount();
  });
  it("puts cancel / no-show in a danger zone after the pet actions, with a danger button", async () => {
    const wrapper = mountDetail(makeBooking({ batDauDuKien: "2099-01-01T05:00:00Z" }), "ADMIN", ["BOOKING_CANCEL", "BOOKING_APPROVE", "CHECKIN_PERFORM"]);
    await flushPromises();
    const zone = wrapper.get('[data-testid="danger-zone"]');
    expect(zone.find('[data-testid="confirmed-cancel-section"]').exists()).toBe(true);
    expect(zone.get('[data-testid="open-cancel-dialog"]').classes()).toContain("btn-danger");
    const html = wrapper.html();
    expect(html.indexOf('data-testid="danger-zone"')).toBeGreaterThan(html.indexOf('data-testid="checkin-101"'));
    wrapper.unmount();
  });
});
