// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { beforeEach, afterEach, expect, it, vi } from "vitest";
const api = vi.hoisted(() => ({ getBookingOptions: vi.fn(), getFurConditions: vi.fn(), getAssignmentCandidates: vi.fn(), checkInPet: vi.fn(), reassignPet: vi.fn(), reviewBooking: vi.fn() }));
vi.mock("../../src/services/api/catalogService", () => ({ catalogService: api }));
vi.mock("../../src/services/api/bookingService", () => ({ bookingService: api }));
import { useAuthStore } from "../../src/stores/auth";
import Detail from "../../src/components/booking/LiveSpaBookingDetail.vue";
let pinia;
const booking = () => ({ maDon: 101, trackingCode: "ABCD1234", trangThai: "IN_PROGRESS", batDauDuKien: "2034-12-31T01:00:00Z", thuCung: [{ maChiTietDon: 301, tenThuCung: "Milo", trangThai: "NOT_ARRIVED", dichVu: [{ maDichVu: 8, tenDichVu: "Tắm" }], nhatKy: [] }] });
beforeEach(() => {
  vi.resetAllMocks(); vi.useFakeTimers({ toFake: ["Date"] }); vi.setSystemTime(new Date("2035-01-01T02:00:00Z"));
  pinia = createPinia(); setActivePinia(pinia);
  useAuthStore().user = { maNhanVien: 72, vaiTro: "STAFF", isActive: true, quyen: ["CHECKIN_PERFORM"] };
  useAuthStore().sessionStatus = "ready";
  api.getBookingOptions.mockResolvedValue({ success: true, data: { ca: [{ maCa: 7, tenCa: "Ca hiện tại", gioBatDau: "08:00", gioKetThuc: "12:00", maKhungGio: null, moNhanKhach: false }] } });
  api.getFurConditions.mockResolvedValue({ success: true, data: [{ ma: "NORMAL", ten: "Bình thường", dangHoatDong: true }] });
  api.getAssignmentCandidates.mockResolvedValue({ success: true, data: [{ maNhanVien: 44, tenNhanVien: "Spa A" }] });
  api.checkInPet.mockResolvedValue({ success: true, data: { ...booking().thuCung[0], trangThai: "WAITING" } });
});
afterEach(() => vi.useRealTimers());
async function open() { const wrapper = mount(Detail, { props: { booking: booking() }, global: { plugins: [pinia] } }); await flushPromises(); await wrapper.get('[data-testid="checkin-301"]').trigger("click"); await flushPromises(); return wrapper; }
async function fill(wrapper) {
  for (const [field, value] of Object.entries({ weight: "4", health: "Khỏe", fur: "NORMAL", employee: "44", price: "SIZE_THUC_TE" })) await wrapper.get(`[data-testid="${field}"]`).setValue(value);
  await wrapper.get('[data-testid="consent"]').setValue(true);
  const file = new File(["image"], "intake.jpg", { type: "image/jpeg" });
  const input = wrapper.get('[data-testid="intake-photo"]'); Object.defineProperty(input.element, "files", { value: [file] }); await input.trigger("change"); return file;
}
it("uses today's operating shift and explicit complete inputs to check in a second pet", async () => {
  const wrapper = await open();
  expect(api.getAssignmentCandidates).toHaveBeenCalledWith({ ngay: "2035-01-01", maCa: 7, maChiTietDon: 301 });
  expect(wrapper.get('[data-testid="consent"]').element.checked).toBe(false);
  expect(wrapper.get('[data-testid="price"]').element.value).toBe("");
  const file = await fill(wrapper); await wrapper.get('[data-testid="checkin-form"]').trigger("submit"); await flushPromises();
  expect(api.checkInPet).toHaveBeenCalledWith(expect.objectContaining({ maChiTietDon: 301, maNhanVien: 44, tinhTrangLong: ["NORMAL"], ghiChuSucKhoe: "Khỏe", quyetDinhGia: "SIZE_THUC_TE", xacNhanKhach: true, anhTiepNhan: file, requestId: expect.any(String) }));
  expect(api.checkInPet.mock.calls[0][0].bookingId).toBeUndefined();
  expect(wrapper.emitted("changed")[0][0]).toMatchObject({ trangThai: "IN_PROGRESS" });
});
it("never invents consent, health or current assignee and retains inputs after field errors", async () => {
  const wrapper = await open(); await wrapper.get('[data-testid="checkin-form"]').trigger("submit"); await flushPromises();
  expect(api.checkInPet).not.toHaveBeenCalled();
  await fill(wrapper);
  api.checkInPet.mockRejectedValueOnce({ message: "Danh mục thay đổi", errorCode: "VALIDATION_FAILED", errors: [{ field: "tinhTrangLong", message: "Chọn lại tình trạng lông" }] });
  await wrapper.get('[data-testid="checkin-form"]').trigger("submit"); await flushPromises();
  expect(wrapper.get('[role="alert"]').text()).toContain("Chọn lại tình trạng lông");
  expect(wrapper.get('[data-testid="health"]').element.value).toBe("Khỏe");
});
it("reloads assignment candidates on the canonical stale-assignment conflict", async () => {
  const wrapper = await open(); await fill(wrapper);
  api.checkInPet.mockRejectedValueOnce({ errorCode: "ASSIGNMENT_UNAVAILABLE", message: "Phân công đã đổi" });
  await wrapper.get('[data-testid="checkin-form"]').trigger("submit"); await flushPromises();
  expect(api.getAssignmentCandidates).toHaveBeenCalledTimes(2);
  expect(wrapper.get('[data-testid="employee"]').element.value).toBe("");
});
it("previews the recommendation and changes the dropdown only after the suggestion button is clicked", async () => {
  api.getAssignmentCandidates.mockResolvedValue({
    success: true,
    data: [{
      maNhanVien: 44, tenNhanVien: "Spa A", diemGoiY: 70, laGoiY: true,
      taiViec: { soPetTrongCa: 1, phutTrongCa: 120, soPetDangXuLy: 0, soPet7Ngay: 0 },
      lyDo: ["Đang giữ 1 pet · còn 120 phút việc trong ca"],
    }],
  });
  const wrapper = await open();
  expect(wrapper.get('[data-testid="employee"]').element.value).toBe("");
  expect(wrapper.text()).toContain("Đang giữ 1 pet · còn 120 phút việc trong ca");
  expect(wrapper.get("progress").attributes("value")).toBe("50");
  await wrapper.findAll("button").find(button => button.text() === "Gán người đề xuất").trigger("click");
  expect(wrapper.get('[data-testid="employee"]').element.value).toBe("44");
  expect(api.checkInPet).not.toHaveBeenCalled();
});

it("loads the pet context and submits a manually confirmed technician change", async () => {
  const currentBooking = booking();
  currentBooking.thuCung[0].trangThai = "WAITING";
  api.reassignPet.mockResolvedValue({ success: true, data: currentBooking.thuCung[0] });
  const wrapper = mount(Detail, { props: { booking: currentBooking }, global: { plugins: [pinia] } });
  await wrapper.get('[data-testid="reassign-301"]').trigger("click");
  await flushPromises();
  expect(api.getAssignmentCandidates).toHaveBeenCalledWith({ ngay: "2035-01-01", maCa: 7, maChiTietDon: 301 });
  await wrapper.get('[data-testid="reassign-employee"]').setValue("44");
  await wrapper.get('[data-testid="reassign-reason"]').setValue("Điều phối ca");
  await wrapper.get('[data-testid="reassign-form"]').trigger("submit");
  await flushPromises();
  expect(api.reassignPet).toHaveBeenCalledWith(expect.objectContaining({
    maChiTietDon: 301, maNhanVien: 44, lyDo: "Điều phối ca", requestId: expect.any(String),
  }));
});

it("shows per-pet checkin error when blocked (ASSIGNMENT_UNAVAILABLE)", async () => {
  const wrapper = await open();
  api.checkInPet.mockRejectedValueOnce({ errorCode: "ASSIGNMENT_UNAVAILABLE", message: "Nhân viên không còn trong ca" });
  await fill(wrapper);
  await wrapper.get('[data-testid="checkin-form"]').trigger("submit");
  await flushPromises();
  const perPetError = wrapper.find('[data-testid="checkin-error-301"]');
  expect(perPetError.exists()).toBe(true);
  expect(perPetError.text()).toContain("Nhân viên không còn trong ca");
});

it("clears per-pet checkin error when checkin form is reopened", async () => {
  const wrapper = await open();
  api.checkInPet.mockRejectedValueOnce({ errorCode: "ASSIGNMENT_UNAVAILABLE", message: "Nhân viên không còn trong ca" });
  await fill(wrapper);
  await wrapper.get('[data-testid="checkin-form"]').trigger("submit");
  await flushPromises();
  expect(wrapper.find('[data-testid="checkin-error-301"]').exists()).toBe(true);
  // Reopen intake clears the error
  await wrapper.get('[data-testid="checkin-301"]').trigger("click");
  await flushPromises();
  expect(wrapper.find('[data-testid="checkin-error-301"]').exists()).toBe(false);
});

it("offers only a labeled retry of the original uncertain booking decision", async () => {
  useAuthStore().user.quyen = ["BOOKING_APPROVE"];
  const b = booking(); b.trangThai = "PENDING";
  api.reviewBooking.mockRejectedValueOnce({ message: "Mất kết nối" });
  const wrapper = mount(Detail, { props: { booking: b }, global: { plugins: [pinia] } });
  await wrapper.get("form").trigger("submit"); await flushPromises();
  expect(wrapper.findAll("button").some(button => button.text() === "Từ chối đơn" && !button.attributes("disabled"))).toBe(false);
  expect(wrapper.text()).toContain("Thử lại xác nhận đơn");
});

it("W1-E local validation failure sets per-pet checkin error (missing info)", async () => {
  const wrapper = await open();
  // Submit without filling → local validation fails
  await wrapper.get('[data-testid="checkin-form"]').trigger("submit");
  await flushPromises();
  expect(api.checkInPet).not.toHaveBeenCalled();
  expect(wrapper.find('[data-testid="checkin-error-301"]').exists()).toBe(true);
  expect(wrapper.get('[data-testid="checkin-error-301"]').text().length).toBeGreaterThan(0);
});

it("W1-E no shift loaded shows per-pet checkin error", async () => {
  api.getBookingOptions.mockResolvedValue({ success: true, data: { ca: [] } }); // no shifts
  const wrapper = await open();
  await wrapper.get('[data-testid="checkin-form"]').trigger("submit");
  await flushPromises();
  expect(api.checkInPet).not.toHaveBeenCalled();
  const perPetErr = wrapper.find('[data-testid="checkin-error-301"]');
  expect(perPetErr.exists()).toBe(true);
  // should mention shift or reload
  expect(perPetErr.text().length).toBeGreaterThan(5);
});

it("W1-E TEMPORARY_FAILURE shows per-pet uncertain result message", async () => {
  const wrapper = await open();
  api.checkInPet.mockRejectedValueOnce({ errorCode: "TEMPORARY_FAILURE", message: "Mất kết nối" });
  await fill(wrapper);
  await wrapper.get('[data-testid="checkin-form"]').trigger("submit");
  await flushPromises();
  const perPetErr = wrapper.find('[data-testid="checkin-error-301"]');
  expect(perPetErr.exists()).toBe(true);
  expect(perPetErr.text()).toContain("Kết quả chưa rõ");
  // retry button must still be enabled
  const submitBtn = wrapper.get('[data-testid="checkin-form"] button[type="submit"]');
  expect(submitBtn.attributes("disabled")).toBeUndefined();
});

it("W1-E loading references failure shows per-pet error with retry hint", async () => {
  api.getBookingOptions.mockRejectedValueOnce(new Error("Server error"));
  const wrapper = await open();
  await flushPromises();
  const perPetErr = wrapper.find('[data-testid="checkin-error-301"]');
  expect(perPetErr.exists()).toBe(true);
  expect(perPetErr.text().length).toBeGreaterThan(5);
});

it("W1-E multi-pet: error on one pet does not affect other pets", async () => {
  const twoBooking = { maDon: 101, trackingCode: "ABCD1234", trangThai: "IN_PROGRESS", batDauDuKien: "2034-12-31T01:00:00Z",
    thuCung: [
      { maChiTietDon: 301, tenThuCung: "Milo", trangThai: "NOT_ARRIVED", dichVu: [] },
      { maChiTietDon: 302, tenThuCung: "Bông", trangThai: "NOT_ARRIVED", dichVu: [] },
    ] };
  const wrapper = mount(Detail, { props: { booking: twoBooking }, global: { plugins: [pinia] } });
  await flushPromises();
  // Open check-in for pet 301, submit without fill → per-pet error on 301
  await wrapper.get('[data-testid="checkin-301"]').trigger("click");
  await flushPromises();
  await wrapper.get('[data-testid="checkin-form"]').trigger("submit");
  await flushPromises();
  expect(wrapper.find('[data-testid="checkin-error-301"]').exists()).toBe(true);
  expect(wrapper.find('[data-testid="checkin-error-302"]').exists()).toBe(false);
});

it("W1-E per-pet error clears when check-in form field is edited", async () => {
  const wrapper = await open();
  // Trigger error
  await wrapper.get('[data-testid="checkin-form"]').trigger("submit");
  await flushPromises();
  expect(wrapper.find('[data-testid="checkin-error-301"]').exists()).toBe(true);
  // Edit a form field → error should clear
  await wrapper.get('[data-testid="weight"]').setValue("3.5");
  await flushPromises();
  expect(wrapper.find('[data-testid="checkin-error-301"]').exists()).toBe(false);
});

it("W1-E server ASSIGNMENT_UNAVAILABLE keeps per-pet error after references reload and parent update", async () => {
  const wrapper = await open();
  api.checkInPet.mockRejectedValueOnce({ errorCode: "ASSIGNMENT_UNAVAILABLE", message: "Nhân viên không còn được phân công trong ca." });
  await fill(wrapper);
  const optionsCalls = api.getBookingOptions.mock.calls.length;
  await wrapper.get('[data-testid="checkin-form"]').trigger("submit");
  await flushPromises();
  expect(api.getBookingOptions.mock.calls.length).toBeGreaterThan(optionsCalls);
  expect(wrapper.emitted("changed")).toBeTruthy();
  await wrapper.setProps({ booking: { ...wrapper.props("booking") } });
  await flushPromises();
  expect(wrapper.get('[data-testid="checkin-error-301"]').text()).toContain("không còn được phân công");
});

it("E1 sends lyDoXacMinh with xacNhanGiayHopLe when verifying vaccination without expiry", async () => {
  const wrapper = await open();
  await fill(wrapper);
  await wrapper.get('[data-testid="vaccine-valid"]').setValue(true);
  await wrapper.get('[data-testid="vaccine-verify-reason"]').setValue("Khách mang sổ giấy thiếu ngày hết hạn, đã đối chiếu");
  await wrapper.get('[data-testid="checkin-form"]').trigger("submit");
  await flushPromises();
  expect(api.checkInPet).toHaveBeenCalledWith(expect.objectContaining({
    maChiTietDon: 301,
    xacNhanGiayHopLe: true,
    lyDoXacMinh: "Khách mang sổ giấy thiếu ngày hết hạn, đã đối chiếu",
  }));
});

it("E1 omits lyDoXacMinh when vaccination checkbox is unchecked", async () => {
  const wrapper = await open();
  await fill(wrapper);
  await wrapper.get('[data-testid="checkin-form"]').trigger("submit");
  await flushPromises();
  const payload = api.checkInPet.mock.calls[0][0];
  expect(payload.xacNhanGiayHopLe).toBeUndefined();
  expect("lyDoXacMinh" in payload).toBe(false);
});

it("E1 displays server error message when vaccination is expired or rejected", async () => {
  const wrapper = await open();
  await fill(wrapper);
  await wrapper.get('[data-testid="vaccine-valid"]').setValue(true);
  await wrapper.get('[data-testid="vaccine-verify-reason"]').setValue("Đã xem sổ");
  api.checkInPet.mockRejectedValueOnce({
    errorCode: "VALIDATION_FAILED",
    message: "Giấy tiêm chủng đã hết hạn.",
    errors: [{ field: "maHoSoTiemChung", message: "Giấy tiêm chủng đã hết hạn." }],
  });
  await wrapper.get('[data-testid="checkin-form"]').trigger("submit");
  await flushPromises();
  expect(wrapper.get('[role="alert"]').text()).toContain("Giấy tiêm chủng đã hết hạn.");
  expect(wrapper.get('[data-testid="checkin-error-301"]').text()).toContain("Giấy tiêm chủng đã hết hạn.");
  expect(wrapper.get('[data-testid="vaccine-verify-reason"]').element.value).toBe("Đã xem sổ");
});
