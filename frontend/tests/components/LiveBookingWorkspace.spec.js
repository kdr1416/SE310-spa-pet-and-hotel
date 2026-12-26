// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { reactive } from "vue";
import { beforeEach, expect, it, vi } from "vitest";
const api = vi.hoisted(() => ({ getWorkspace: vi.fn(), getBookingDetail: vi.fn(), getHotelStays: vi.fn() }));
vi.mock("../../src/services/api/bookingService", () => ({ bookingService: api }));
let testRoute;
vi.mock("vue-router", () => ({ useRoute: () => testRoute, useRouter: () => ({ replace: async location => { testRoute.query = { ...location.query }; } }) }));
import { useAuthStore } from "../../src/stores/auth";
import Workspace from "../../src/components/booking/LiveBookingWorkspace.vue";
let pinia;
beforeEach(() => {
  vi.resetAllMocks(); testRoute = reactive({ query: {} });
  pinia = createPinia(); setActivePinia(pinia);
  useAuthStore().user = { maNhanVien: 72, vaiTro: "STAFF", isActive: true, quyen: ["BOOKING_APPROVE", "CHECKIN_PERFORM"] };
  api.getWorkspace.mockImplementation(async query => ({ success: true, data: {
    bookings: [{ id: query.trang === 2 ? 102 : 101, maDon: query.trang === 2 ? 102 : 101, trackingCode: "ABCD1234", trangThai: query.trangThai, thuCung: [], date: "2035-01-01" }], users: [], requests: [], trang: query.trang, kichThuocTrang: 20, tongSo: 125,
  } }));
});
it("resolves notification query changes across pending pages", async () => {
  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: { Dialog: { props: ['visible'], template: '<section v-if="visible"><slot /></section>' }, LiveSpaBookingDetail: { props: ['booking'], template: '<div data-testid="snapshot">{{ booking.maDon }}</div>' } } } });
  await flushPromises();
  api.getWorkspace.mockImplementation(async query => ({ success: true, data: { bookings: [{ maDon: query.trang === 2 ? 202 : 101, trackingCode: query.trang === 2 ? "TARGET42" : "OTHER001", trangThai: "PENDING", date: "2035-01-01", thuCung: [] }], trang: query.trang, kichThuocTrang: query.kichThuocTrang, tongSo: 101 } }));
  testRoute.query.code = "TARGET42"; await flushPromises();
  expect(wrapper.get('[data-testid="snapshot"]').text()).toBe("202"); wrapper.unmount();
});
it("closes a final-handover snapshot when its authoritative completed row is outside the page", async () => {
  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: { Dialog: { props: ['visible'], template: '<section v-if="visible"><slot /></section>' }, LiveSpaBookingDetail: { props: ['booking'], template: '<button data-testid="finish" @click="$emit(\'changed\', {trangThai: \'COMPLETED\', reloadOnly: true, pet: {maChiTietDon: 301, trangThai: \'DONE\'}})">finish</button>' } } } });
  await flushPromises(); await wrapper.get('[data-testid="open-101"]').trigger("click");
  api.getWorkspace.mockResolvedValueOnce({ success: true, data: { bookings: [], trang: 1, kichThuocTrang: 20, tongSo: 125 } });
  await wrapper.get('[data-testid="finish"]').trigger("click"); await flushPromises();
  expect(wrapper.find('[data-testid="finish"]').exists()).toBe(false);
  expect(wrapper.text()).toContain("không nằm trong trang hiện tại"); wrapper.unmount();
});
it("initializes the listing for a direct notification URL and consumes its query when closed", async () => {
  testRoute.query.code = "ABCD1234";
  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: { Dialog: { props: ['visible'], template: '<section v-if="visible"><button data-testid="close-detail" @click="$emit(\'update:visible\', false)">close</button><slot /></section>' }, LiveSpaBookingDetail: { props: ['booking'], template: '<div data-testid="snapshot">{{ booking.maDon }}</div>' } } } });
  await flushPromises();
  expect(api.getWorkspace).toHaveBeenCalledWith(expect.objectContaining({ kichThuocTrang: 20, trangThai: "PENDING" }));
  await wrapper.get('[data-testid="close-detail"]').trigger("click"); await flushPromises(); expect(testRoute.query.code).toBeUndefined();
  testRoute.query.code = "ABCD1234"; await flushPromises(); expect(wrapper.find('[data-testid="snapshot"]').exists()).toBe(true); wrapper.unmount();
});
it("uses an explicit state and server total, retaining the open snapshot across page changes", async () => {
  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: { Dialog: { props: ['visible'], template: '<section v-if="visible"><slot /></section>' }, LiveSpaBookingDetail: { props: ['booking'], template: '<div data-testid="snapshot">{{ booking.maDon }}<button data-testid="changed" @click="$emit(\'changed\', {trangThai: \'CONFIRMED\'})">confirm</button></div>' } } } });
  await flushPromises();
  expect(api.getWorkspace).toHaveBeenCalledWith(expect.objectContaining({ trangThai: "PENDING", trang: 1 }));
  expect(wrapper.text()).toContain("125");
  await wrapper.get('[data-testid="open-101"]').trigger("click");
  await wrapper.get('[data-testid="next-page"]').trigger("click"); await flushPromises();
  expect(wrapper.get('[data-testid="snapshot"]').text()).toContain("101");
  await wrapper.get('[data-testid="changed"]').trigger("click"); await flushPromises();
  expect(api.getWorkspace).toHaveBeenLastCalledWith(expect.objectContaining({ trangThai: "CONFIRMED", trang: 1 }));
});

it("preserves canhBao/mocCuoiCa on changed() and passes maKhachHang from CustomerLookupPanel to LiveSpaBookingForm", async () => {
  api.getWorkspace.mockResolvedValueOnce({
    success: true,
    data: {
      bookings: [{ id: 101, maDon: 101, trackingCode: "ABCD1234", trangThai: "CONFIRMED", thuCung: [], date: "2035-01-01", canhBao: { muc: "WARNING", lyDo: "Cảnh báo" }, mocCuoiCa: "2035-01-01T05:00:00Z" }],
      users: [], requests: [], trang: 1, kichThuocTrang: 20, tongSo: 1,
    },
  });
  api.getBookingDetail.mockResolvedValue({
    success: true,
    data: { maDon: 101, trackingCode: "ABCD1234", trangThai: "CANCELLED", canhBao: { muc: "WARNING", lyDo: "Cảnh báo" }, mocCuoiCa: "2035-01-01T05:00:00Z", thuCung: [] },
  });
  const wrapper = mount(Workspace, {
    global: {
      plugins: [pinia],
      stubs: {
        Dialog: { props: ["visible"], template: '<section v-if="visible"><slot /></section>' },
        LiveSpaBookingDetail: {
          props: ["booking"],
          template: '<div data-testid="detail-meta">{{ booking.canhBao?.muc }}|{{ booking.mocCuoiCa }}<button data-testid="cancel-emitted" @click="$emit(\'changed\', { trangThai: \'CANCELLED\', booking: { maDon: 101, trangThai: \'CANCELLED\' } })">cancel</button></div>',
        },
        CustomerLookupPanel: {
          template: '<button data-testid="pick-cust" @click="$emit(\'select\', { soDienThoai: \'0901118888\', maKhachHang: 3 })">pick</button>',
        },
        LiveSpaBookingForm: {
          props: ["initialPhone", "initialCustomerId"],
          template: '<div data-testid="form-props">{{ initialPhone }}|{{ initialCustomerId }}</div>',
        },
      },
    },
  });
  await flushPromises();
  await wrapper.get('[data-testid="open-101"]').trigger("click");
  await flushPromises();
  api.getWorkspace.mockResolvedValueOnce({ success: false, message: "Mất kết nối" });
  await wrapper.get('[data-testid="cancel-emitted"]').trigger("click");
  await flushPromises();
  expect(wrapper.get('[data-testid="detail-meta"]').text()).toContain("WARNING|2035-01-01T05:00:00Z");
  expect(api.getBookingDetail).toHaveBeenCalled();

  await wrapper.get('[data-testid="pick-cust"]').trigger("click");
  await flushPromises();
  expect(wrapper.get('[data-testid="form-props"]').text()).toBe("0901118888|3");
  wrapper.unmount();
});

it("W1-D status filter dropdown shows Vietnamese BookingState labels, not raw enum codes", async () => {
  const wrapper = mount(Workspace, {
    global: { plugins: [pinia], stubs: { Dialog: { props: ["visible"], template: '<section v-if="visible"><slot /></section>' }, LiveSpaBookingDetail: true } },
  });
  await flushPromises();
  const opts = wrapper.get('[data-testid="status"]').findAll("option");
  const texts = opts.map(o => o.text());
  expect(texts.some(t => t === "PENDING")).toBe(false);
  expect(texts.some(t => t === "IN_PROGRESS")).toBe(false);
  expect(texts.some(t => t.includes("Chờ duyệt"))).toBe(true);
  expect(texts.some(t => t.includes("Đang thực hiện"))).toBe(true);
  expect(texts.some(t => t.includes("Hoàn thành"))).toBe(true);
  wrapper.unmount();
});

it("W1-D booking card shows the date as dd/MM/yyyy, not the raw ISO date", async () => {
  const wrapper = mount(Workspace, {
    global: { plugins: [pinia], stubs: { Dialog: { props: ["visible"], template: '<section v-if="visible"><slot /></section>' }, LiveSpaBookingDetail: true } },
  });
  await flushPromises();
  const card = wrapper.get("article").text();
  expect(card).toContain("01/01/2035");
  expect(card).not.toContain("2035-01-01");
  wrapper.unmount();
});

const wave2Stubs = { Dialog: { props: ['visible'], template: '<section v-if="visible"><slot /></section>' }, LiveSpaBookingDetail: { props: ['booking'], template: '<div data-testid="snapshot">{{ booking.maDon }}</div>' }, CustomerLookupPanel: true };
it("Wave2 2C 'Tất cả' sends no trangThai (never ALL) and resets to page 1", async () => {
  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: wave2Stubs } });
  await flushPromises();
  await wrapper.get('[data-testid="next-page"]').trigger("click"); await flushPromises();
  const select = wrapper.get('[data-testid="status"]');
  expect(select.findAll("option").map(o => o.text())).toContain("Tất cả");
  await select.setValue(""); await flushPromises();
  const last = api.getWorkspace.mock.calls.at(-1)[0];
  expect(last.trangThai).toBeUndefined();
  expect(last.trang).toBe(1);
  expect(JSON.stringify(api.getWorkspace.mock.calls)).not.toContain("ALL");
  wrapper.unmount();
});
it("Wave2 2C quick presets filter today, tomorrow and pending", async () => {
  vi.useFakeTimers({ toFake: ["Date"] }); vi.setSystemTime(new Date("2035-01-01T20:00:00Z")); // 03:00 on 02/01 in VN
  try {
    const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: wave2Stubs } });
    await flushPromises();
    await wrapper.get('[data-testid="preset-today"]').trigger("click"); await flushPromises();
    expect(api.getWorkspace.mock.calls.at(-1)[0]).toMatchObject({ tuNgay: "2035-01-02", denNgay: "2035-01-02", trang: 1 });
    await wrapper.get('[data-testid="preset-tomorrow"]').trigger("click"); await flushPromises();
    expect(api.getWorkspace.mock.calls.at(-1)[0]).toMatchObject({ tuNgay: "2035-01-03", denNgay: "2035-01-03" });
    await wrapper.get('[data-testid="preset-pending"]').trigger("click"); await flushPromises();
    const last = api.getWorkspace.mock.calls.at(-1)[0];
    expect(last.trangThai).toBe("PENDING"); expect(last.tuNgay).toBeUndefined(); expect(last.denNgay).toBeUndefined();
    wrapper.unmount();
  } finally { vi.useRealTimers(); }
});
it("Wave2 2C cards show time, services, phone and sort by start time; search filters the loaded page", async () => {
  api.getWorkspace.mockResolvedValue({ success: true, data: { trang: 1, kichThuocTrang: 20, tongSo: 2, bookings: [
    { maDon: 2, trackingCode: "LATE0001", trangThai: "PENDING", date: "2035-01-03", thoiGianBatDau: "2035-01-03T02:00:00Z", khachHang: { tenKhachHang: "Trần B", soDienThoai: "0900000002" }, thuCung: [{ tenThuCung: "Mèo", dichVu: [{ tenDichVu: "Cắt tỉa" }] }] },
    { maDon: 1, trackingCode: "EARLY001", trangThai: "PENDING", date: "2035-01-02", thoiGianBatDau: "2035-01-02T01:30:00Z", khachHang: { tenKhachHang: "Lê A", soDienThoai: "0900000001" }, thuCung: [{ tenThuCung: "Cún", dichVu: [{ tenDichVu: "Tắm sấy" }] }] },
  ] } });
  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: wave2Stubs } });
  await flushPromises();
  const cards = wrapper.findAll("article");
  expect(cards[0].text()).toContain("EARLY001");
  expect(cards[0].text()).toContain("08:30");
  expect(cards[0].text()).toContain("Tắm sấy");
  expect(cards[0].text()).toContain("0900000001");
  expect(cards[0].get('[data-testid="open-1"]').classes()).toContain("btn-primary");
  await wrapper.get('[data-testid="booking-search"]').setValue("trần");
  expect(wrapper.findAll("article").map(a => a.text()).join()).not.toContain("EARLY001");
  expect(wrapper.findAll("article")).toHaveLength(1);
  wrapper.unmount();
});

it("E1 tab Lưu trú switches via ?tab=stays, loads /internal/hotel-stays, and opens E10b focused on selected pet", async () => {
  api.getHotelStays.mockResolvedValue({
    success: true,
    data: {
      trang: 1,
      kichThuocTrang: 20,
      tongSo: 1,
      items: [
        {
          maDon: 305,
          maChiTietDon: 903,
          tenThuCung: "Cún 3",
          tenLoaiPhong: "VIP",
          ngayNhan: "2026-12-25",
          ngayTra: "2026-12-27",
          trangThai: "IN_PROGRESS",
          tenNhanVienPhuTrach: "KTV Bình",
          choTraLai: false,
          quaHan: false,
        },
      ],
    },
  });
  api.getBookingDetail.mockResolvedValue({
    success: true,
    data: { maDon: 305, trackingCode: "HTL305", trangThai: "IN_PROGRESS", thuCung: [{ maChiTietDon: 903, tenThuCung: "Cún 3", trangThai: "IN_PROGRESS", dichVu: [] }] },
  });
  const wrapper = mount(Workspace, {
    global: {
      plugins: [pinia],
      stubs: {
        Dialog: { props: ["visible"], template: '<section v-if="visible"><slot /></section>' },
        LiveSpaBookingDetail: { props: ["booking", "focusPetId"], template: '<div data-testid="stay-detail">{{ booking.maDon }}|{{ focusPetId }}</div>' },
      },
    },
  });
  await flushPromises();
  await wrapper.get('[data-testid="tab-hotel-stays"]').trigger("click");
  await flushPromises();
  expect(testRoute.query.tab).toBe("stays");
  expect(api.getHotelStays).toHaveBeenCalledWith({ nhom: "DANG_O", trang: 1, kichThuocTrang: 20 });
  await wrapper.get('[data-testid="open-stay-903"]').trigger("click");
  await flushPromises();
  expect(api.getBookingDetail).toHaveBeenCalledWith({ bookingId: 305 });
  expect(wrapper.get('[data-testid="stay-detail"]').text()).toBe("305|903");
  wrapper.unmount();
});

it("reloads E10b detail on changed() even when booking remains on current E05 page, and hides Lưu trú tab for ADMIN without explicit BOOKING_APPROVE", async () => {
  api.getBookingDetail.mockResolvedValue({
    success: true,
    data: {
      maDon: 101,
      trackingCode: "ABCD1234",
      trangThai: "IN_PROGRESS",
      choPhepGhiNhanTienMuon: true,
      thuCung: [{ maChiTietDon: 501, tenThuCung: "Milo", maBangChungSanSang: 88, dichVu: [] }],
    },
  });
  const wrapper = mount(Workspace, {
    global: {
      plugins: [pinia],
      stubs: {
        Dialog: { props: ["visible"], template: '<section v-if="visible"><slot /></section>' },
        LiveSpaBookingDetail: {
          props: ["booking"],
          template: '<div data-testid="e10b-check">{{ booking.choPhepGhiNhanTienMuon }}|{{ booking.thuCung?.[0]?.maBangChungSanSang }}<button data-testid="emit-change" @click="$emit(\'changed\', { trangThai: \'IN_PROGRESS\' })">chg</button></div>',
        },
      },
    },
  });
  await flushPromises();
  await wrapper.get('[data-testid="open-101"]').trigger("click");
  await flushPromises();
  expect(wrapper.get('[data-testid="e10b-check"]').text()).toContain("true|88");

  await wrapper.get('[data-testid="emit-change"]').trigger("click");
  await flushPromises();
  expect(api.getBookingDetail).toHaveBeenCalledTimes(2);
  expect(wrapper.get('[data-testid="e10b-check"]').text()).toContain("true|88");
  wrapper.unmount();

  useAuthStore().user = { maNhanVien: 1, vaiTro: "ADMIN", isActive: true, quyen: [] };
  const adminNoGrant = mount(Workspace, { global: { plugins: [pinia], stubs: { Dialog: true } } });
  await flushPromises();
  expect(adminNoGrant.find('[data-testid="tab-hotel-stays"]').exists()).toBe(false);
  adminNoGrant.unmount();
});
