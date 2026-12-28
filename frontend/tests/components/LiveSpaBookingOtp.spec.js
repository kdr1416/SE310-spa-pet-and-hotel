// @vitest-environment jsdom
import { KeepAlive, defineComponent, h, ref } from "vue";
import { mount, flushPromises } from "@vue/test-utils";
import { beforeEach, afterEach, describe, expect, it, vi } from "vitest";

const api = vi.hoisted(() => ({
  catalog: vi.fn(), getStayAvailability: vi.fn(), callOperation: vi.fn(), createCustomerBooking: vi.fn(),
  createInternalBooking: vi.fn(), sendBookingOtp: vi.fn(), verifyBookingOtp: vi.fn(),
}));
vi.mock("../../src/services/api/catalogService", () => ({ catalogService: api }));
vi.mock("../../src/services/api/operationClient", () => ({ callOperation: api.callOperation }));
vi.mock("../../src/services/api/bookingService", () => ({ createCustomerBooking: api.createCustomerBooking, bookingService: api }));

import LiveSpaBookingForm from "../../src/components/booking/LiveSpaBookingForm.vue";
import { next, pickSlot, stayResponse, toggle } from "../fixtures/stayBooking";

const needsOtp = { success: false, errorCode: "PROOF_SCOPE_INVALID", message: "Không thể xác minh quyền đặt lịch cho hồ sơ đã chọn.", errors: [] };
const booked = { success: true, data: { trackingCode: "ABCD1234" } };
const DialogStub = { props: ["visible", "header"], emits: ["update:visible"], template: '<section v-if="visible" role="dialog"><button data-testid="x" @click="$emit(\'update:visible\', false)" /><slot /></section>' };
const global = { stubs: { Dialog: DialogStub } };

beforeEach(() => {
  vi.useFakeTimers({ toFake: ["Date", "setTimeout", "clearTimeout"] });
  vi.setSystemTime(new Date("2035-01-01T01:00:00Z"));
  vi.resetAllMocks();
  api.catalog.mockResolvedValue({ success: true, data: {
    services: [{ id: 8, tenDichVu: "Tắm", isActive: true, loaiDichVu: "SPA_BASIC", thoiLuongPhut: 60, bangGia: [] }],
    khoangSize: [], combos: [], rooms: [],
  } });
  api.getStayAvailability.mockImplementation(stayResponse());
  api.callOperation.mockResolvedValue({ success: true, data: { coTheDat: true, slotConLai: 4, phutConLai: 180 } });
  let n = 0;
  api.sendBookingOtp.mockImplementation(async () => ({ success: true, data: { challengeId: `challenge-${++n}`, hetHanAt: new Date(Date.now() + 300000).toISOString(), guiLaiSau: 60 } }));
  api.verifyBookingOtp.mockResolvedValue({ success: true, data: { proof: "proof-1" } });
});
afterEach(() => vi.useRealTimers());

const el = (w, id) => w.find(`[data-testid="${id}"]`);
async function send(w) {
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();
  await w.get("form").trigger("submit");
  await flushPromises();
}
async function fill(w) {
  await flushPromises();
  await el(w, "mode-spa").trigger("click");
  await pickSlot(w, "2035-01-01-1");
  await next(w);
  for (const [field, value] of Object.entries({ name: "Lan", phone: "0912345678", email: "lan@example.test", "pet-name": "Milo", weight: "4" }))
    await el(w, field).setValue(value);
  await toggle(w, "service-card-8");
  await next(w);
}
async function open() {
  const w = mount(LiveSpaBookingForm, { global });
  await fill(w);
  await send(w);
  return w;
}
async function enter(w, code = "123456") {
  await el(w, "otp-code").setValue(code);
  await el(w, "otp-form").trigger("submit");
  await flushPromises();
}
const sent = (i) => api.createCustomerBooking.mock.calls[i][0];

describe("Mã xác nhận email khi đặt lịch online", () => {
  it("cờ tắt: gửi đơn như cũ, không gọi OTP", async () => {
    api.createCustomerBooking.mockResolvedValue(booked);
    const w = await open();
    expect(w.emitted("created")).toHaveLength(1);
    expect(sent(0)).not.toHaveProperty("bookingProof");
    expect(api.sendBookingOtp).not.toHaveBeenCalled();
    expect(el(w, "otp-form").exists()).toBe(false);
  });

  it("máy chủ đòi mã: gửi mã, nhập đúng thì gửi lại đúng đơn đó kèm proof", async () => {
    api.createCustomerBooking.mockRejectedValueOnce(needsOtp).mockResolvedValue(booked);
    const w = await open();
    expect(api.sendBookingOtp).toHaveBeenCalledWith(expect.objectContaining({ soDienThoai: "0912345678", email: "lan@example.test", requestId: expect.any(String) }));
    expect(el(w, "otp-form").text()).toContain("lan@example.test");
    expect(w.find(".err").exists()).toBe(false);

    await enter(w, "123 456");
    expect(api.verifyBookingOtp).toHaveBeenCalledWith({ challengeId: "challenge-1", maOtp: "123456" });
    const { requestId: first, ...before } = sent(0);
    const { requestId: second, bookingProof, ...after } = sent(1);
    expect(after).toEqual(before);
    expect(second).not.toBe(first);
    expect(bookingProof).toBe("proof-1");
    expect(w.emitted("created")).toHaveLength(1);
    expect(el(w, "otp-form").exists()).toBe(false);
  });

  it("thiếu số thì không gọi máy chủ; mã sai thì báo lỗi và cho nhập lại", async () => {
    api.createCustomerBooking.mockRejectedValueOnce(needsOtp).mockResolvedValue(booked);
    api.verifyBookingOtp.mockRejectedValueOnce({ success: false, errorCode: "OTP_INVALID", message: "Mã không đúng hoặc đã hết hạn." });
    const w = await open();
    await enter(w, "12ab");
    expect(api.verifyBookingOtp).not.toHaveBeenCalled();
    expect(w.get('[data-testid="otp-form"] [role="alert"]').text()).toContain("6 số");
    await enter(w, "000000");
    expect(w.get('[data-testid="otp-form"] [role="alert"]').text()).toContain("Mã không đúng");
    expect(api.createCustomerBooking).toHaveBeenCalledTimes(1);
    await enter(w);
    expect(w.emitted("created")).toHaveLength(1);
  });

  it("gửi lại mã chỉ sau khi hết thời gian chờ và dùng mã mới nhất", async () => {
    api.createCustomerBooking.mockRejectedValueOnce(needsOtp).mockResolvedValue(booked);
    const w = await open();
    expect(el(w, "otp-resend").element.disabled).toBe(true);
    expect(el(w, "otp-resend").text()).toContain("60");
    await vi.advanceTimersByTimeAsync(60000);
    expect(el(w, "otp-resend").element.disabled).toBe(false);
    await el(w, "otp-resend").trigger("click");
    await flushPromises();
    expect(api.sendBookingOtp).toHaveBeenCalledTimes(2);
    const ids = api.sendBookingOtp.mock.calls.map(([p]) => p.requestId);
    expect(ids[1]).not.toBe(ids[0]);
    await enter(w);
    expect(api.verifyBookingOtp).toHaveBeenCalledWith({ challengeId: "challenge-2", maOtp: "123456" });
  });

  it("mất mạng lúc gửi mã: thử lại bằng cùng requestId", async () => {
    api.createCustomerBooking.mockRejectedValueOnce(needsOtp);
    api.sendBookingOtp.mockRejectedValueOnce({ success: false, message: "Không kết nối được hệ thống.", errors: [] });
    const w = await open();
    expect(w.get('[data-testid="otp-form"] [role="alert"]').text()).toContain("Không kết nối");
    await el(w, "otp-resend").trigger("click");
    await flushPromises();
    const ids = api.sendBookingOtp.mock.calls.map(([p]) => p.requestId);
    expect(ids[1]).toBe(ids[0]);
    expect(w.find('[data-testid="otp-form"] [role="alert"]').exists()).toBe(false);
  });

  it("đóng rồi gửi lại thì dùng mã đang có; đổi email thì gửi mã mới", async () => {
    api.createCustomerBooking.mockRejectedValue(needsOtp);
    const w = await open();
    await el(w, "x").trigger("click");
    expect(el(w, "name").element.value).toBe("Lan");
    await send(w);
    expect(el(w, "otp-form").exists()).toBe(true);
    expect(api.sendBookingOtp).toHaveBeenCalledTimes(1);

    await el(w, "otp-close").trigger("click");
    await el(w, "email").setValue("moi@example.test");
    await send(w);
    expect(api.sendBookingOtp).toHaveBeenCalledTimes(2);
    expect(api.sendBookingOtp.mock.calls[1][0].email).toBe("moi@example.test");
    expect(el(w, "otp-form").text()).toContain("moi@example.test");
  });

  it("phản hồi gửi mã đến trễ của email cũ không ghi đè mã của email mới", async () => {
    api.createCustomerBooking.mockRejectedValue(needsOtp);
    let late;
    api.sendBookingOtp.mockImplementationOnce(() => new Promise((resolve) => { late = resolve; }));
    const w = await open();
    await el(w, "otp-close").trigger("click");
    await el(w, "email").setValue("moi@example.test");
    await send(w);
    late({ success: true, data: { challengeId: "cu", hetHanAt: "2035-01-01T02:00:00Z", guiLaiSau: 60 } });
    await flushPromises();
    await enter(w);
    expect(api.verifyBookingOtp.mock.calls[0][0].challengeId).toBe("challenge-1");
  });

  it("hết chỗ sau khi xác nhận: giữ proof, lần sau không phải nhập mã lại; đổi email thì bỏ proof", async () => {
    api.createCustomerBooking.mockRejectedValueOnce(needsOtp)
      .mockRejectedValue({ success: false, errorCode: "BOOKING_NOT_ALLOWED", message: "Chưa đặt được.", errors: [] });
    const w = await open();
    await enter(w);
    expect(w.get(".err").text()).toContain("Chưa đặt được.");
    await send(w);
    expect(sent(2).bookingProof).toBe("proof-1");
    await el(w, "email").setValue("moi@example.test");
    await send(w);
    expect(sent(3).bookingProof).toBeUndefined();
  });

  it("proof hết hạn: xin mã mới thay vì gửi lại proof cũ", async () => {
    api.createCustomerBooking.mockRejectedValue(needsOtp);
    const w = await open();
    await enter(w);
    expect(sent(1).bookingProof).toBe("proof-1");
    expect(api.sendBookingOtp).toHaveBeenCalledTimes(2);
    expect(el(w, "otp-form").exists()).toBe(true);
    expect(el(w, "otp-code").element.value).toBe("");
    await el(w, "x").trigger("click");
    await send(w);
    expect(sent(2).bookingProof).toBeUndefined();
  });

  it("rời trang khi đang xác minh: đóng hộp mã và không tự gửi đơn", async () => {
    api.createCustomerBooking.mockRejectedValue(needsOtp);
    let done;
    api.verifyBookingOtp.mockImplementation(() => new Promise((resolve) => { done = resolve; }));
    const shown = ref(true);
    const w = mount(defineComponent(() => () => h(KeepAlive, () => (shown.value ? h(LiveSpaBookingForm) : null))), { global });
    await fill(w);
    await send(w);
    await enter(w);
    await el(w, "x").trigger("click");
    expect(el(w, "otp-form").exists()).toBe(true); // không đóng được khi đang xác minh
    shown.value = false;
    await flushPromises();
    done({ success: true, data: { proof: "proof-1" } });
    await flushPromises();
    expect(api.createCustomerBooking).toHaveBeenCalledTimes(1);
    shown.value = true;
    await flushPromises();
    expect(el(w, "otp-form").exists()).toBe(false);
    await send(w);
    expect(sent(1).bookingProof).toBe("proof-1");
  });

  it("đơn tại quầy không bao giờ mở hộp mã", async () => {
    api.createInternalBooking.mockRejectedValue(needsOtp);
    const w = mount(LiveSpaBookingForm, { props: { internalMode: true, initialPhone: "0912345678" }, global });
    await flushPromises();
    Object.assign(w.vm.$.setupState.contact, { hoTen: "Lan", soDienThoai: "0912345678", email: "lan@example.test" });
    await el(w, "mode-spa").trigger("click");
    await pickSlot(w, "2035-01-01-1");
    await next(w);
    await el(w, "pet-name").setValue("Milo");
    await el(w, "weight").setValue("4");
    await toggle(w, "service-card-8");
    await next(w);
    await send(w);
    expect(api.createInternalBooking).toHaveBeenCalledTimes(1);
    expect(api.sendBookingOtp).not.toHaveBeenCalled();
    expect(w.get(".err").text()).toContain(needsOtp.message);
  });
});
