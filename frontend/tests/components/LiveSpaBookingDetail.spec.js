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
  earlyReadyPet: vi.fn(),
  earlyHandoverPet: vi.fn(),
  actExtraService: vi.fn(),
  returnCancelledPet: vi.fn(),
  addExtraService: vi.fn(),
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

function mountDetail(booking, role = "STAFF", permissions = ["BOOKING_APPROVE"], extraProps = {}) {
  const pinia = createPinia();
  setActivePinia(pinia);
  const auth = useAuthStore();
  auth.user = { maNhanVien: 2, vaiTro: role, quyen: permissions, dangHoatDong: true };
  return mount(LiveSpaBookingDetail, {
    props: { booking, ...extraProps },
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

describe("E1 LiveSpaBookingDetail — cancel-extra, E42 bank/late receipt, Hotel reschedule lock, earlyReady, inline forms & E48/E49/E20", () => {
  beforeEach(() => {
    bookingApi.earlyReadyPet.mockReset();
    bookingApi.earlyHandoverPet.mockReset();
    bookingApi.actExtraService.mockReset();
    bookingApi.returnCancelledPet.mockReset();
    bookingApi.addExtraService.mockReset();
  });

  it("only allows cancelling extra services (laPhatSinh === true) and blocks Hotel reschedule", () => {
    const wrapper = mountDetail(
      makeBooking({
        trangThai: "IN_PROGRESS",
        thuCung: [
          {
            maChiTietDon: 101,
            tenThuCung: "Milo",
            trangThai: "IN_PROGRESS",
            dichVu: [
              { maDichVuTrongDon: 11, tenDichVu: "Tắm cơ bản", trangThai: "CHO_THUC_HIEN", laPhatSinh: false },
              { maDichVuTrongDon: 12, tenDichVu: "Cắt móng phát sinh", trangThai: "CHO_THUC_HIEN", laPhatSinh: true },
            ],
          },
        ],
      }),
      "STAFF",
      ["PET_CANCEL_LINE"],
    );
    expect(wrapper.find('[data-testid="cancel-extra-11"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="cancel-extra-12"]').exists()).toBe(true);
    wrapper.unmount();

    const hotel = mountDetail(
      makeBooking({
        thuCung: [{ maChiTietDon: 101, tenThuCung: "Milo", trangThai: "NOT_ARRIVED", maLoaiPhong: 2, dichVu: [] }],
      }),
      "STAFF",
      ["BOOKING_RESCHEDULE"],
    );
    expect(hotel.find('[data-testid="reschedule-form"]').exists()).toBe(false);
    hotel.unmount();
  });

  it("requires nganHang + maGiaoDich on BANK_TRANSFER, supports late receipt only when choPhepGhiNhanTienMuon is true, and retains requestId on retry", async () => {
    const { financeService } = await import("../../src/services/api/financeService");
    financeService.confirmDepositReceipt.mockReset();

    const hiddenFalse = mountDetail(
      makeBooking({
        trangThai: "CANCELLED",
        choPhepGhiNhanTienMuon: false,
        tienCoc: { maTienCoc: 20, trangThaiYeuCau: "HET_HAN", soTienYeuCau: 200000, thucNhan: 0, khauTru: 0, daHoan: 0 },
      }),
      "STAFF",
      ["DEPOSIT_CONFIRM"],
    );
    expect(hiddenFalse.find('[data-testid="inline-deposit-form"]').exists()).toBe(false);
    hiddenFalse.unmount();

    financeService.confirmDepositReceipt
      .mockRejectedValueOnce({ errorCode: "TEMPORARY_FAILURE", message: "Timeout" })
      .mockResolvedValueOnce({ success: true, data: { maTienCoc: 22 } });

    const late = mountDetail(
      makeBooking({
        trangThai: "CANCELLED",
        choPhepGhiNhanTienMuon: true,
        tienCoc: { maTienCoc: 22, trangThaiYeuCau: "HET_HAN", soTienYeuCau: 200000, thucNhan: 0, khauTru: 0, daHoan: 0 },
      }),
      "STAFF",
      ["DEPOSIT_CONFIRM"],
    );
    expect(late.get('[data-testid="late-deposit-warning"]').text()).toContain("Tiền đến muộn, không khôi phục giữ chỗ");
    expect(late.get('[data-testid="deposit-amount"]').element.value).toBe("");

    await late.get('[data-testid="deposit-amount"]').setValue(180000);
    await late.get('[data-testid="inline-deposit-form"]').trigger("submit");
    await flushPromises();
    expect(financeService.confirmDepositReceipt).not.toHaveBeenCalled();

    await late.get('[data-testid="deposit-bank"]').setValue(" VCB ");
    await late.get('[data-testid="deposit-ref"]').setValue(" LATE-22 ");
    await late.get('[data-testid="inline-deposit-form"]').trigger("submit");
    await flushPromises();
    const firstCall = financeService.confirmDepositReceipt.mock.calls[0][0];
    expect(firstCall).toMatchObject({
      depositId: 22,
      soTien: 180000,
      phuongThuc: "BANK_TRANSFER",
      nganHang: "VCB",
      maGiaoDich: "LATE-22",
    });
    expect(late.text()).toContain("Chưa rõ kết quả");

    await late.get('[data-testid="inline-deposit-form"]').trigger("submit");
    await flushPromises();
    expect(financeService.confirmDepositReceipt.mock.calls[1][0].requestId).toBe(firstCall.requestId);
    expect(late.text()).toContain("Đã ghi nhận tiền muộn và tạo lệnh chờ hoàn.");
    late.unmount();
  });

  it("handles earlyReadyPet missing proof, drop summary, 409 reload without auto-resubmit, and timeout retry", async () => {
    const noProof = mountDetail(
      makeBooking({
        trangThai: "IN_PROGRESS",
        thuCung: [
          { maChiTietDon: 101, tenThuCung: "Milo", trangThai: "IN_PROGRESS", maLoaiPhong: 2, maBangChungSanSang: null, dichVu: [] },
        ],
      }),
      "STAFF",
      ["CHECKIN_PERFORM", "BOOKING_APPROVE"],
    );
    expect(noProof.get('[data-testid="early-ready-101"]').attributes("disabled")).toBeDefined();
    expect(noProof.get('[data-testid="early-ready-missing-proof-101"]').text()).toContain("E18");
    noProof.unmount();

    bookingApi.earlyReadyPet
      .mockRejectedValueOnce({ status: 409, errorCode: "INVALID_TRANSITION", message: "Danh sách buổi bỏ không khớp." })
      .mockRejectedValueOnce({ errorCode: "TEMPORARY_FAILURE", message: "Mất mạng" })
      .mockResolvedValueOnce({ success: true, data: { maChiTietDon: 101, trangThai: "READY" } });

    const wrapper = mountDetail(
      makeBooking({
        trangThai: "IN_PROGRESS",
        thuCung: [
          {
            maChiTietDon: 101,
            tenThuCung: "Milo",
            trangThai: "IN_PROGRESS",
            maLoaiPhong: 2,
            maBangChungSanSang: 88,
            dichVu: [
              { maDichVuTrongDon: 51, tenDichVu: "Tắm ngày 2", trangThai: "CHO_THUC_HIEN", ngay: "2026-12-27", tenCa: "Ca sáng", giaChot: 150000 },
              { maDichVuTrongDon: 52, tenDichVu: "Cắt móng", trangThai: "CHO_THUC_HIEN", ngay: "2026-12-28", tenCa: "Ca chiều", giaChot: 50000 },
            ],
          },
        ],
      }),
      "STAFF",
      ["CHECKIN_PERFORM", "BOOKING_APPROVE"],
    );

    await wrapper.get('[data-testid="early-ready-101"]').trigger("click");
    expect(wrapper.get('[data-testid="early-ready-drop-summary"]').text()).toContain("200.000");
    await wrapper.get('[data-testid="early-ready-reason"]').setValue("Khách đón sớm");
    await wrapper.get('[data-testid="early-ready-form"]').trigger("submit");
    await flushPromises();

    expect(bookingApi.earlyReadyPet).toHaveBeenCalledTimes(1);
    expect(bookingApi.earlyReadyPet.mock.calls[0][0]).toMatchObject({ maChiTietDon: 101, maNhatKy: 88, maDichVuBo: [51, 52] });
    expect(wrapper.get('[data-testid="early-ready-stale-notice"]').text()).toContain("Danh sách buổi bỏ không khớp");
    expect(wrapper.emitted("changed")).toHaveLength(1);

    await wrapper.setProps({
      booking: makeBooking({
        trangThai: "IN_PROGRESS",
        thuCung: [
          {
            maChiTietDon: 101,
            tenThuCung: "Milo",
            trangThai: "IN_PROGRESS",
            maLoaiPhong: 2,
            maBangChungSanSang: 88,
            dichVu: [{ maDichVuTrongDon: 52, tenDichVu: "Cắt móng", trangThai: "CHO_THUC_HIEN", giaChot: 50000 }],
          },
        ],
      }),
    });
    await wrapper.get('[data-testid="early-ready-form"]').trigger("submit");
    await flushPromises();
    const timeoutCall = bookingApi.earlyReadyPet.mock.calls[1][0];
    expect(timeoutCall.maDichVuBo).toEqual([52]);

    await wrapper.get('[data-testid="early-ready-form"]').trigger("submit");
    await flushPromises();
    expect(bookingApi.earlyReadyPet.mock.calls[2][0].requestId).toBe(timeoutCall.requestId);
    expect(wrapper.text()).toContain("Đã chốt sẵn sàng đón sớm Milo.");
    wrapper.unmount();
  });

  it("uses ConfirmReasonDialog for E48 and Admin E49 pre-settlement, enforces explicit grants, and confirms E20 combo duplicates", async () => {
    bookingApi.earlyHandoverPet.mockResolvedValue({ success: true, data: { maChiTietDon: 101, trangThai: "DONE" } });
    bookingApi.returnCancelledPet.mockResolvedValue({ success: true, data: { maChiTietDon: 103, trangThai: "CANCELLED", traLaiAt: "2026-12-26T10:00:00Z" } });

    const booking = makeBooking({
      trangThai: "IN_PROGRESS",
      thuCung: [
        {
          maChiTietDon: 101,
          tenThuCung: "Milo",
          trangThai: "READY",
          maLoaiPhong: 2,
          maBangChungSanSang: 88,
          dichVu: [{ maDichVuTrongDon: 12, tenDichVu: "Cắt móng", trangThai: "CHO_THUC_HIEN", laPhatSinh: true }],
        },
        { maChiTietDon: 102, tenThuCung: "Bông", trangThai: "IN_PROGRESS", maLoaiPhong: 2, maBangChungSanSang: 89, dichVu: [] },
        { maChiTietDon: 103, tenThuCung: "Mun", trangThai: "CANCELLED", traLaiAt: null, dichVu: [] },
      ],
    });

    const adminNoGrant = mountDetail(booking, "ADMIN", []);
    expect(adminNoGrant.find('[data-testid="early-ready-102"]').exists()).toBe(false);
    expect(adminNoGrant.find('[data-testid="cancel-pet-102"]').exists()).toBe(false);
    expect(adminNoGrant.find('[data-testid="early-handover-101"]').exists()).toBe(false);
    expect(adminNoGrant.find('[data-testid="return-cancelled-pre-settlement-103"]').exists()).toBe(false);
    adminNoGrant.unmount();

    const staffOnlyCancel = mountDetail(booking, "STAFF", ["PET_CANCEL_LINE", "PET_HANDOVER"]);
    expect(staffOnlyCancel.find('[data-testid="cancel-extra-12"]').exists()).toBe(true);
    expect(staffOnlyCancel.find('[data-testid="cancel-pet-102"]').exists()).toBe(false);
    expect(staffOnlyCancel.find('[data-testid="return-cancelled-103"]').exists()).toBe(true);
    expect(staffOnlyCancel.find('[data-testid="return-cancelled-pre-settlement-103"]').exists()).toBe(false);
    staffOnlyCancel.unmount();

    const admin = mountDetail(booking, "ADMIN", ["EARLY_HANDOVER_APPROVE", "PET_HANDOVER", "PET_CANCEL_LINE"]);
    await admin.get('[data-testid="early-handover-101"]').trigger("click");
    expect(admin.get('[data-testid="dialog-stub"]').text()).toContain("sẵn sàng bàn giao");
    await admin.get('[data-testid="dialog-stub"] textarea').setValue("Nhận sớm Milo");
    await admin.get('[data-testid="dialog-stub"] form').trigger("submit");
    await flushPromises();
    expect(bookingApi.earlyHandoverPet).toHaveBeenCalledWith(expect.objectContaining({ maChiTietDon: 101, lyDo: "Nhận sớm Milo" }));

    await admin.get('[data-testid="return-cancelled-pre-settlement-103"]').trigger("click");
    await admin.get('[data-testid="dialog-stub"] textarea').setValue("Trả trước quyết toán");
    await admin.get('[data-testid="dialog-stub"] form').trigger("submit");
    await flushPromises();
    expect(bookingApi.returnCancelledPet).toHaveBeenCalledWith(
      expect.objectContaining({ maChiTietDon: 103, traTruocQuyetToan: true, lyDo: "Trả trước quyết toán" }),
    );
    admin.unmount();

    const { catalogService } = await import("../../src/services/api/catalogService");
    catalogService.catalog.mockResolvedValue({ success: true, data: { services: [{ id: 8, tenDichVu: "Tắm sấy", isActive: true }], combos: [] } });
    catalogService.getBookingOptions.mockResolvedValue({ success: true, data: { ca: [{ maCa: 1, maKhungGio: 99, tenCa: "Ca sáng" }] } });
    bookingApi.addExtraService.mockResolvedValue({ success: true, data: {} });

    const comboWrapper = mountDetail(
      makeBooking({
        trangThai: "IN_PROGRESS",
        thuCung: [
          {
            maChiTietDon: 101,
            tenThuCung: "Milo",
            trangThai: "IN_PROGRESS",
            dichVu: [
              {
                maDichVuTrongDon: 60,
                maCombo: 5,
                tenDichVu: "Combo Toàn Diện",
                trangThai: "CHO_THUC_HIEN",
                thanhPhan: [{ maThanhPhan: 1, maDichVu: 8, tenDichVu: "Tắm sấy", trangThai: "CHO_THUC_HIEN" }],
              },
            ],
          },
        ],
      }),
      "STAFF",
      ["INVOICE_CREATE"],
    );
    await comboWrapper.get('[data-testid="add-extra-101"]').trigger("click");
    await flushPromises();
    expect(comboWrapper.get('[data-testid="pet-article-101"]').find('[data-testid="extra-service-form"]').exists()).toBe(true);
    await comboWrapper.get('[data-testid="extra-service"]').setValue("8");
    await comboWrapper.get('[data-testid="extra-slot"]').setValue("99");
    await comboWrapper.get('[data-testid="extra-reason"]').setValue("Tắm thêm");
    expect(comboWrapper.get('[data-testid="extra-combo-warning"]').text()).toContain("Combo Toàn Diện");
    await comboWrapper.get('[data-testid="extra-service-form"]').trigger("submit");
    await flushPromises();
    expect(bookingApi.addExtraService).not.toHaveBeenCalled();

    await comboWrapper.get('[data-testid="extra-combo-confirm"]').setValue(true);
    await comboWrapper.get('[data-testid="extra-service-form"]').trigger("submit");
    await flushPromises();
    expect(bookingApi.addExtraService).toHaveBeenCalledWith(expect.objectContaining({ maChiTietDon: 101, maDichVu: 8 }));
    comboWrapper.unmount();
  });
});

describe("Task 6 booking detail footer, AC7, detail-more & AC16 allergy", () => {
  beforeEach(() => {
    bookingApi.reviewBooking.mockReset();
  });

  it("chân khung chỉ có ở PENDING duyệt được; đơn chờ cọc khóa Xác nhận nhưng vẫn cho Từ chối", () => {
    const pending = mountDetail(makeBooking({ trangThai: "PENDING" }), "STAFF", ["BOOKING_APPROVE"]);
    const footer = pending.get('[data-testid="detail-footer"]');
    expect(footer.text()).toContain("Từ chối");
    expect(footer.text()).toContain("Xác nhận đơn");
    pending.unmount();

    const confirmed = mountDetail(makeBooking({ trangThai: "CONFIRMED" }), "STAFF", ["BOOKING_APPROVE"]);
    expect(confirmed.find('[data-testid="detail-footer"]').exists()).toBe(false);
    confirmed.unmount();

    const waitDeposit = mountDetail(
      makeBooking({
        trangThai: "PENDING",
        tienCoc: { maTienCoc: 9, trangThaiYeuCau: "CHO_THU", soTienYeuCau: 100000, thucNhan: 0, khauTru: 0, daHoan: 0 },
      }),
      "STAFF",
      ["BOOKING_APPROVE"],
    );
    const depositFooter = waitDeposit.get('[data-testid="detail-footer"]');
    expect(depositFooter.text()).toContain("Chờ đủ cọc");
    expect(depositFooter.get('[data-testid="confirm-booking"]').attributes("disabled")).toBeDefined();
    expect(depositFooter.get('[data-testid="open-reject"]').attributes("disabled")).toBeUndefined();
    waitDeposit.unmount();
  });

  it("AC7 bấm Từ chối mở form lý do, chặn lý do rỗng và thử lại dùng cùng requestId", async () => {
    bookingApi.reviewBooking
      .mockRejectedValueOnce({ errorCode: "TEMPORARY_FAILURE", message: "Mất kết nối" })
      .mockResolvedValueOnce({ success: true, data: { maDon: 42, trangThai: "CANCELLED" } });

    const wrapper = mountDetail(makeBooking({ trangThai: "PENDING" }), "STAFF", ["BOOKING_APPROVE"]);
    await wrapper.get('[data-testid="open-reject"]').trigger("click");
    const form = wrapper.get('[data-testid="reject-form"]');
    expect(form.text()).toContain("Lý do từ chối, khách sẽ nhận qua email");

    await form.trigger("submit");
    await flushPromises();
    expect(bookingApi.reviewBooking).not.toHaveBeenCalled();

    await wrapper.get('[data-testid="reject-reason"]').setValue("Hết chỗ ca này");
    await form.trigger("submit");
    await flushPromises();
    expect(bookingApi.reviewBooking).toHaveBeenCalledTimes(1);
    const firstRequestId = bookingApi.reviewBooking.mock.calls[0][0].requestId;
    expect(firstRequestId).toBeTruthy();
    expect(wrapper.get('[data-testid="detail-footer"]').text()).toContain("Thử lại từ chối đơn");

    await wrapper.get('[data-testid="reject-form"]').trigger("submit");
    await flushPromises();
    expect(bookingApi.reviewBooking).toHaveBeenCalledTimes(2);
    expect(bookingApi.reviewBooking.mock.calls[1][0].requestId).toBe(firstRequestId);
    wrapper.unmount();
  });

  it("thao tác khác đóng sẵn khi có quyền và ẩn hoàn toàn khi không có quyền nào", () => {
    const canMove = mountDetail(makeBooking({ trangThai: "PENDING" }), "STAFF", ["BOOKING_RESCHEDULE"]);
    const more = canMove.get('[data-testid="detail-more"]');
    expect(more.element.open).toBe(false);
    canMove.unmount();

    const noRights = mountDetail(makeBooking({ trangThai: "PENDING" }), "STAFF", []);
    expect(noRights.find('[data-testid="detail-more"]').exists()).toBe(false);
    noRights.unmount();
  });

  it("AC16 hiện cả dị ứng hồ sơ và dị ứng theo đơn, và báo lỗi tải khi detailState=error", () => {
    const both = mountDetail(
      makeBooking({
        thuCung: [
          {
            maChiTietDon: 1,
            tenThuCung: "Bông",
            loaiPet: "CHO",
            sizeDuKien: "M",
            ghiChuDiUng: "sữa",
            ghiChuDiUngTheoDon: "thịt gà",
            trangThai: "NOT_ARRIVED",
            dichVu: [],
          },
        ],
      }),
      "STAFF",
      ["BOOKING_APPROVE"],
      { detailState: "ready" },
    );
    const allergy = both.get('[data-testid="pet-allergy-1"]').text();
    expect(allergy).toContain("Dị ứng:");
    expect(allergy).toContain("Hồ sơ: sữa");
    expect(allergy).toContain("Đơn này: thịt gà");
    both.unmount();

    const failed = mountDetail(
      makeBooking({
        thuCung: [{ maChiTietDon: 1, tenThuCung: "Bông", trangThai: "NOT_ARRIVED", dichVu: [] }],
      }),
      "STAFF",
      ["BOOKING_APPROVE"],
      { detailState: "error" },
    );
    expect(failed.get('[data-testid="pet-allergy-1"]').text()).toContain("Chưa tải được dị ứng");
    failed.unmount();
  });
});
