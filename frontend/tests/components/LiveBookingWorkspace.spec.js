// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { reactive } from "vue";
import { afterEach, beforeEach, expect, it, vi } from "vitest";

const api = vi.hoisted(() => ({ getWorkspace: vi.fn(), getBookingDetail: vi.fn(), getHotelStays: vi.fn() }));
const catalogApi = vi.hoisted(() => ({ getBookingOptions: vi.fn() }));
vi.mock("../../src/services/api/bookingService", () => ({ bookingService: api }));
vi.mock("../../src/services/api/catalogService", () => ({ catalogService: catalogApi }));

let testRoute;
vi.mock("vue-router", () => ({
  useRoute: () => testRoute,
  useRouter: () => ({ replace: async (location) => { testRoute.query = { ...location.query }; } }),
}));

import { useAuthStore } from "../../src/stores/auth";
import Workspace from "../../src/components/booking/LiveBookingWorkspace.vue";
import { localDate } from "../../src/utils/dates";

const defaultShifts = [
  { tenCa: "Ca Sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00" },
  { tenCa: "Ca Chiều", gioBatDau: "13:30:00", gioKetThuc: "17:30:00" },
];

const sampleOrder = (maDon, trangThai = "PENDING", date = localDate(), more = {}) => ({
  id: maDon,
  maDon,
  trackingCode: `CODE${maDon}`,
  trangThai,
  date,
  endDate: date,
  thoiGianBatDau: `${date}T01:00:00Z`, // 08:00 VN
  tongTamTinh: 200000,
  khachHang: { tenKhachHang: `Khách ${maDon}`, soDienThoai: "0901234567" },
  thuCung: [
    {
      maChiTietDon: maDon * 10,
      tenThuCung: "Bông",
      loaiPet: "CHO",
      sizeDuKien: "M",
      trangThai: "NOT_ARRIVED",
      dichVu: [{ tenDichVu: "Tắm & sấy", trangThai: "CHO_THUC_HIEN" }],
    },
  ],
  ...more,
});

const workspacePage = (bookings, tongSo = bookings.length, trang = 1, kichThuocTrang = 100) => ({
  success: true,
  data: { bookings, users: [], requests: [], trang, kichThuocTrang, tongSo },
});

const baseStubs = {
  Dialog: {
    props: ["visible"],
    template: '<section v-if="visible"><button data-testid="close-detail" @click="$emit(\'update:visible\', false)">close</button><slot /></section>',
  },
  LiveSpaBookingDetail: {
    props: ["booking", "focusPetId"],
    template: '<div data-testid="snapshot">{{ booking.maDon }}</div>',
  },
  CustomerLookupPanel: true,
};

let pinia;
beforeEach(() => {
  vi.resetAllMocks();
  testRoute = reactive({ query: {} });
  pinia = createPinia();
  setActivePinia(pinia);
  useAuthStore().user = {
    maNhanVien: 72,
    vaiTro: "STAFF",
    isActive: true,
    quyen: ["BOOKING_APPROVE", "BOOKING_CREATE", "CUSTOMER_LOOKUP", "CHECKIN_PERFORM"],
  };
  catalogApi.getBookingOptions.mockResolvedValue({ success: true, data: { ca: defaultShifts } });
  api.getWorkspace.mockImplementation(async (query) => {
    const today = localDate();
    if (query.trangThai === "PENDING") {
      return workspacePage([sampleOrder(101, "PENDING", today, { trackingCode: "ABCD1234" })], 1, query.trang);
    }
    return workspacePage([], 0, query.trang);
  });
});

afterEach(() => {
  vi.useRealTimers();
});

it("resolves notification query changes across pending pages", async () => {
  const today = localDate();
  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: baseStubs } });
  await flushPromises();

  api.getWorkspace.mockImplementation(async (query) => {
    if (query.trangThai !== "PENDING") return workspacePage([]);
    if (query.trang === 1) {
      const first100 = Array.from({ length: 100 }, (_, i) => sampleOrder(i + 1, "PENDING", today, { trackingCode: `OTH${i + 1}` }));
      return workspacePage(first100, 101, 1, 100);
    }
    return workspacePage([sampleOrder(202, "PENDING", "2035-01-01", { trackingCode: "TARGET42" })], 101, 2, 100);
  });

  testRoute.query.code = "TARGET42";
  await flushPromises();
  expect(wrapper.get('[data-testid="snapshot"]').text()).toBe("202");
  wrapper.unmount();
});

it("closes a final-handover snapshot when its authoritative completed row is outside the page", async () => {
  const wrapper = mount(Workspace, {
    global: {
      plugins: [pinia],
      stubs: {
        ...baseStubs,
        LiveSpaBookingDetail: {
          props: ["booking"],
          template: '<button data-testid="finish" @click="$emit(\'changed\', { trangThai: \'COMPLETED\', reloadOnly: true, pet: { maChiTietDon: 301, trangThai: \'DONE\' } })">finish</button>',
        },
      },
    },
  });
  await flushPromises();
  await wrapper.get('[data-testid="open-101"]').trigger("click");
  await flushPromises();

  api.getWorkspace.mockResolvedValue(workspacePage([], 0, 1, 100));
  await wrapper.get('[data-testid="finish"]').trigger("click");
  await flushPromises();

  expect(wrapper.find('[data-testid="finish"]').exists()).toBe(false);
  expect(wrapper.text()).toContain("Đã bàn giao thú cưng.");
  wrapper.unmount();
});

it("initializes the listing for a direct notification URL and consumes its query when closed (AC11)", async () => {
  testRoute.query.code = "OUTSIDE9";
  api.getWorkspace.mockImplementation(async (query) => {
    if (query.trangThai === "PENDING") {
      return workspacePage([sampleOrder(109, "PENDING", "2035-02-15", { trackingCode: "OUTSIDE9" })], 1, 1, 100);
    }
    return workspacePage([]);
  });

  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: baseStubs } });
  await flushPromises();

  expect(api.getWorkspace).toHaveBeenCalledWith(expect.objectContaining({ kichThuocTrang: 100, trangThai: "PENDING" }));
  expect(wrapper.get('[data-testid="snapshot"]').text()).toBe("109");

  await wrapper.get('[data-testid="close-detail"]').trigger("click");
  await flushPromises();
  expect(testRoute.query.code).toBeUndefined();

  testRoute.query.code = "MISSING1";
  await flushPromises();
  expect(wrapper.text()).toContain("Không tìm thấy lịch hẹn đang chờ từ thông báo");
  wrapper.unmount();
});

it("reads all 5 explicit states and retains the open snapshot across week navigation", async () => {
  const wrapper = mount(Workspace, {
    global: {
      plugins: [pinia],
      stubs: {
        ...baseStubs,
        LiveSpaBookingDetail: {
          props: ["booking"],
          template: '<div data-testid="snapshot">{{ booking.maDon }}<button data-testid="changed" @click="$emit(\'changed\', { trangThai: \'CONFIRMED\' })">confirm</button></div>',
        },
      },
    },
  });
  await flushPromises();

  const statesCalled = api.getWorkspace.mock.calls.map(([q]) => q.trangThai).sort();
  expect(statesCalled).toEqual(["CANCELLED", "COMPLETED", "CONFIRMED", "IN_PROGRESS", "PENDING"]);

  await wrapper.get('[data-testid="open-101"]').trigger("click");
  await wrapper.get('[data-testid="week-next"]').trigger("click");
  await flushPromises();
  expect(wrapper.get('[data-testid="snapshot"]').text()).toContain("101");

  api.getWorkspace.mockClear();
  await wrapper.get('[data-testid="changed"]').trigger("click");
  await flushPromises();
  expect(api.getWorkspace.mock.calls.map(([q]) => q.trangThai)).toContain("CONFIRMED");
  wrapper.unmount();
});

it("preserves canhBao/mocCuoiCa on changed() and passes maKhachHang from CustomerLookupPanel to LiveSpaBookingForm", async () => {
  const today = localDate();
  api.getWorkspace.mockImplementation(async (query) => {
    if (query.trangThai === "CONFIRMED") {
      return workspacePage([
        sampleOrder(101, "CONFIRMED", today, {
          canhBao: { muc: "WARNING", lyDo: "Cảnh báo" },
          mocCuoiCa: `${today}T05:00:00Z`,
        }),
      ]);
    }
    return workspacePage([]);
  });
  api.getBookingDetail.mockResolvedValue({
    success: true,
    data: {
      maDon: 101,
      trackingCode: "CODE101",
      trangThai: "CANCELLED",
      canhBao: { muc: "WARNING", lyDo: "Cảnh báo" },
      mocCuoiCa: `${today}T05:00:00Z`,
      thuCung: [],
    },
  });

  const wrapper = mount(Workspace, {
    global: {
      plugins: [pinia],
      stubs: {
        ...baseStubs,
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

  api.getWorkspace.mockResolvedValue({ success: false, message: "Mất kết nối" });
  await wrapper.get('[data-testid="cancel-emitted"]').trigger("click");
  await flushPromises();
  expect(wrapper.get('[data-testid="detail-meta"]').text()).toContain(`WARNING|${today}T05:00:00Z`);
  expect(api.getBookingDetail).toHaveBeenCalled();

  await wrapper.get('[data-testid="open-lookup"]').trigger("click");
  await flushPromises();
  await wrapper.get('[data-testid="pick-cust"]').trigger("click");
  await flushPromises();
  expect(wrapper.get('[data-testid="form-props"]').text()).toBe("0901118888|3");
  wrapper.unmount();
});

it("W1-D status filters show Vietnamese BookingState labels, not raw enum codes", async () => {
  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: baseStubs } });
  await flushPromises();
  const labels = ["PENDING", "CONFIRMED", "IN_PROGRESS", "READY", "COMPLETED", "CANCELLED"].map(
    (s) => wrapper.get(`[data-testid="state-${s}"]`).text(),
  );
  expect(labels.some((t) => t.includes("PENDING") || t.includes("IN_PROGRESS"))).toBe(false);
  expect(labels.some((t) => t.includes("Chờ duyệt"))).toBe(true);
  expect(labels.some((t) => t.includes("Đang thực hiện"))).toBe(true);
  expect(labels.some((t) => t.includes("Chờ nhận pet"))).toBe(true);
  expect(labels.some((t) => t.includes("Hoàn thành"))).toBe(true);
  wrapper.unmount();
});

it("W1-D calendar renders formatted Vietnamese dates, never raw ISO dates", async () => {
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime(new Date("2026-12-27T02:00:00Z"));
  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: baseStubs } });
  await flushPromises();
  expect(wrapper.text()).toContain("27/12");
  expect(wrapper.text()).not.toContain("2026-12-27");
  wrapper.unmount();
});

it("AC1 'Tất cả' loads and shows all 5 booking states without ever sending trangThai=ALL", async () => {
  const today = localDate();
  const byState = {
    PENDING: [sampleOrder(1, "PENDING", today)],
    CONFIRMED: [sampleOrder(2, "CONFIRMED", today)],
    IN_PROGRESS: [sampleOrder(3, "IN_PROGRESS", today)],
    COMPLETED: [sampleOrder(4, "COMPLETED", today)],
    CANCELLED: [sampleOrder(5, "CANCELLED", today)],
  };
  api.getWorkspace.mockImplementation(async (query) => workspacePage(byState[query.trangThai] ?? []));

  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: baseStubs } });
  await flushPromises();

  expect(JSON.stringify(api.getWorkspace.mock.calls)).not.toContain('"ALL"');
  for (const id of [1, 2, 3, 4, 5]) {
    expect(wrapper.find(`[data-testid="open-${id}"]`).exists()).toBe(true);
  }
  wrapper.unmount();
});

it("AC5 at 03:00 VN picks VN today; moving week shows go-today and returns to today", async () => {
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime(new Date("2026-12-26T20:00:00Z")); // 03:00 on 27/12 VN

  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: baseStubs } });
  await flushPromises();

  expect(wrapper.get('[data-testid="day-2026-12-27"]').attributes("aria-pressed")).toBe("true");
  expect(wrapper.find('[data-testid="go-today"]').exists()).toBe(false);

  await wrapper.get('[data-testid="week-next"]').trigger("click");
  await flushPromises();
  expect(wrapper.get('[data-testid="day-2027-01-03"]').attributes("aria-pressed")).toBe("true");

  await wrapper.get('[data-testid="go-today"]').trigger("click");
  await flushPromises();
  expect(wrapper.get('[data-testid="day-2026-12-27"]').attributes("aria-pressed")).toBe("true");
  wrapper.unmount();
});

it("qua nửa đêm tự chuyển hôm nay và tải lại tuần nếu đang xem hôm nay, nhưng giữ nguyên nếu chọn ngày khác", async () => {
  vi.useFakeTimers();
  vi.setSystemTime(new Date("2026-12-27T16:59:00Z")); // 23:59 VN ngày 27/12

  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: baseStubs } });
  await flushPromises();
  expect(wrapper.get('[data-testid="day-2026-12-27"]').attributes("aria-pressed")).toBe("true");

  api.getWorkspace.mockClear();
  vi.advanceTimersByTime(120_000); // 00:01 VN ngày 28/12
  await flushPromises();

  expect(wrapper.get('[data-testid="day-2026-12-28"]').attributes("aria-pressed")).toBe("true");
  expect(api.getWorkspace).toHaveBeenCalledWith(expect.objectContaining({ tuNgay: "2026-12-28" }));

  // Chọn ngày khác (29/12), qua nửa đêm sang 29/12 -> giữ nguyên 29/12 và không tải lại tuần
  await wrapper.get('[data-testid="day-2026-12-29"]').trigger("click");
  await flushPromises();
  vi.setSystemTime(new Date("2026-12-28T16:59:00Z"));
  api.getWorkspace.mockClear();
  vi.advanceTimersByTime(120_000);
  await flushPromises();

  expect(wrapper.get('[data-testid="day-2026-12-29"]').attributes("aria-pressed")).toBe("true");
  expect(api.getWorkspace).not.toHaveBeenCalled();
  wrapper.unmount();
});

it("ca tải lỗi vẫn hiện đơn trong nhóm Bắt đầu 08:00", async () => {
  catalogApi.getBookingOptions.mockRejectedValue(new Error("network"));
  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: baseStubs } });
  await flushPromises();

  const shift = wrapper.get('[data-testid="shift-08:00"]');
  expect(shift.text()).toContain("Bắt đầu 08:00");
  expect(shift.find('[data-testid="open-101"]').exists()).toBe(true);
  wrapper.unmount();
});

it("thẻ mới sắp theo ca và tìm không dấu bằng normalizeSearch", async () => {
  const today = localDate();
  api.getWorkspace.mockImplementation(async (query) => {
    if (query.trangThai === "PENDING") {
      return workspacePage([
        sampleOrder(2, "PENDING", today, {
          thoiGianBatDau: `${today}T06:30:00Z`,
          khachHang: { tenKhachHang: "Trần B", soDienThoai: "0900000002" },
          thuCung: [{ maChiTietDon: 21, tenThuCung: "Mèo", loaiPet: "MEO", sizeDuKien: "S", dichVu: [{ tenDichVu: "Cắt tỉa" }] }],
        }),
        sampleOrder(1, "PENDING", today, {
          thoiGianBatDau: `${today}T01:00:00Z`,
          khachHang: { tenKhachHang: "Lê A", soDienThoai: "0900000001" },
          thuCung: [{ maChiTietDon: 11, tenThuCung: "Cún", loaiPet: "CHO", sizeDuKien: "M", dichVu: [{ tenDichVu: "Tắm sấy" }] }],
        }),
      ]);
    }
    return workspacePage([]);
  });

  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: baseStubs } });
  await flushPromises();

  expect(wrapper.get('[data-testid="shift-08:00"]').text()).toContain("Lê A");
  expect(wrapper.get('[data-testid="shift-08:00"]').text()).toContain("Tắm sấy");
  expect(wrapper.get('[data-testid="shift-13:30"]').text()).toContain("Trần B");

  await wrapper.get('[data-testid="booking-search"]').setValue("tran");
  expect(wrapper.find('[data-testid="open-1"]').exists()).toBe(false);
  expect(wrapper.find('[data-testid="open-2"]').exists()).toBe(true);
  wrapper.unmount();
});

it("tạo đơn ngoài dải chuyển lịch sang ngày đó, mở chi tiết và chỉ bỏ bộ lọc/tìm đang ẩn đơn", async () => {
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime(new Date("2026-12-27T02:00:00Z"));

  let emitCreated;
  const wrapper = mount(Workspace, {
    global: {
      plugins: [pinia],
      stubs: {
        ...baseStubs,
        LiveSpaBookingForm: {
          setup(_, { emit }) {
            emitCreated = (payload) => emit("created", payload);
            return {};
          },
          template: '<div data-testid="counter-form" />',
        },
      },
    },
  });
  await flushPromises();

  // Đang lọc COMPLETED và tìm "minh" -> tạo đơn PENDING của Trần Lan ngày 10/01 -> bỏ cả hai và chuyển tuần tới 10/01
  await wrapper.get('[data-testid="state-COMPLETED"]').trigger("click");
  await wrapper.get('[data-testid="booking-search"]').setValue("minh");
  await wrapper.get('[data-testid="create-counter-booking"]').trigger("click");
  await flushPromises();

  emitCreated({
    maDon: 555,
    trackingCode: "NEW55500",
    trangThai: "PENDING",
    batDauDuKien: "2027-01-10T01:00:00Z",
    ketThucDuKien: "2027-01-10T05:00:00Z",
    lienHe: { hoTen: "Trần Lan", soDienThoai: "0909888777" },
    tongTamTinh: 180000,
    thuCung: [],
  });
  await flushPromises();

  expect(wrapper.get('[data-testid="day-2027-01-10"]').attributes("aria-pressed")).toBe("true");
  expect(wrapper.get('[data-testid="snapshot"]').text()).toBe("555");
  expect(wrapper.get('[data-testid="state-ALL"]').attributes("aria-pressed")).toBe("true");
  expect(wrapper.get('[data-testid="booking-search"]').element.value).toBe("");

  // Đang lọc PENDING và tìm "lan" -> tạo đơn PENDING của Trần Lan -> giữ cả hai
  await wrapper.get('[data-testid="state-PENDING"]').trigger("click");
  await wrapper.get('[data-testid="booking-search"]').setValue("lan");
  await wrapper.get('[data-testid="create-counter-booking"]').trigger("click");
  await flushPromises();

  emitCreated({
    maDon: 556,
    trackingCode: "NEW55600",
    trangThai: "PENDING",
    batDauDuKien: "2027-01-10T01:00:00Z",
    ketThucDuKien: "2027-01-10T05:00:00Z",
    lienHe: { hoTen: "Trần Lan", soDienThoai: "0909888777" },
    tongTamTinh: 180000,
    thuCung: [],
  });
  await flushPromises();

  expect(wrapper.get('[data-testid="state-PENDING"]').attributes("aria-pressed")).toBe("true");
  expect(wrapper.get('[data-testid="booking-search"]').element.value).toBe("lan");
  wrapper.unmount();
});

it("sự kiện petspa-workspace-updated tải lại cả hai phần mà không làm mất thẻ cũ trong lúc chờ", async () => {
  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: baseStubs } });
  await flushPromises();
  expect(wrapper.find('[data-testid="open-101"]').exists()).toBe(true);

  let resolvePending;
  api.getWorkspace.mockClear();
  api.getWorkspace.mockImplementation(
    () => new Promise((res) => { resolvePending = () => res(workspacePage([sampleOrder(101, "PENDING")])); }),
  );

  window.dispatchEvent(new Event("petspa-workspace-updated"));
  await flushPromises();

  expect(api.getWorkspace).toHaveBeenCalledTimes(5);
  expect(wrapper.find('[data-testid="open-101"]').exists()).toBe(true);
  resolvePending?.();
  wrapper.unmount();
});

it("E1 tab Lưu trú switches via ?tab=stays&group=, loads /internal/hotel-stays, and opens E10b focused on selected pet (AC11)", async () => {
  testRoute.query = { tab: "stays", group: "TRA_HOM_NAY" };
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
        ...baseStubs,
        LiveSpaBookingDetail: { props: ["booking", "focusPetId"], template: '<div data-testid="stay-detail">{{ booking.maDon }}|{{ focusPetId }}</div>' },
      },
    },
  });
  await flushPromises();
  expect(api.getHotelStays).toHaveBeenCalledWith({ nhom: "TRA_HOM_NAY", trang: 1, kichThuocTrang: 20 });
  await wrapper.get('[data-testid="open-stay-903"]').trigger("click");
  await flushPromises();
  expect(api.getBookingDetail).toHaveBeenCalledWith({ bookingId: 305 });
  expect(wrapper.get('[data-testid="stay-detail"]').text()).toBe("305|903");
  wrapper.unmount();
});

it("reloads E10b detail on changed() even when booking remains on current calendar, and hides Lưu trú tab for ADMIN without explicit BOOKING_APPROVE", async () => {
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
        ...baseStubs,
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

it("Task 6: đơn A về muộn không đè lên B; đóng hoặc chuyển sang Tra khách khi đang tải không mở lại", async () => {
  const today = localDate();
  api.getWorkspace.mockImplementation(async (query) => {
    if (query.trangThai === "PENDING") {
      return workspacePage([sampleOrder(101, "PENDING", today), sampleOrder(102, "PENDING", today)]);
    }
    return workspacePage([]);
  });

  let resolveA;
  api.getBookingDetail
    .mockImplementationOnce(() => new Promise((res) => { resolveA = res; }))
    .mockResolvedValueOnce({ success: true, data: sampleOrder(102, "PENDING", today, { trackingCode: "DETAILB" }) });

  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: baseStubs } });
  await flushPromises();

  await wrapper.get('[data-testid="open-101"]').trigger("click");
  await wrapper.get('[data-testid="open-102"]').trigger("click");
  await flushPromises();
  expect(wrapper.get('[data-testid="booking-pane"]').text()).toContain("102");

  resolveA({ success: true, data: sampleOrder(101, "PENDING", today, { trackingCode: "LATEA" }) });
  await flushPromises();
  expect(wrapper.get('[data-testid="booking-pane"]').text()).toContain("102");
  expect(wrapper.get('[data-testid="booking-pane"]').text()).not.toContain("LATEA");

  // Đóng khi đang tải -> không tự mở lại
  let resolveSlowClose;
  api.getBookingDetail.mockImplementationOnce(() => new Promise((res) => { resolveSlowClose = res; }));
  await wrapper.get('[data-testid="open-101"]').trigger("click");
  await wrapper.get('[data-testid="close-detail"]').trigger("click");
  expect(wrapper.find('[data-testid="booking-pane"]').exists()).toBe(false);
  resolveSlowClose({ success: true, data: sampleOrder(101, "PENDING", today) });
  await flushPromises();
  expect(wrapper.find('[data-testid="booking-pane"]').exists()).toBe(false);

  // Chuyển sang Tra khách khi đang tải -> không bị đơn A ghi đè
  let resolveSlowLookup;
  api.getBookingDetail.mockImplementationOnce(() => new Promise((res) => { resolveSlowLookup = res; }));
  await wrapper.get('[data-testid="open-101"]').trigger("click");
  await wrapper.get('[data-testid="open-lookup"]').trigger("click");
  resolveSlowLookup({ success: true, data: sampleOrder(101, "PENDING", today) });
  await flushPromises();
  expect(wrapper.get('[data-testid="pane-title"]').text()).toContain("Tra khách");
  expect(wrapper.find('[data-testid="snapshot"]').exists()).toBe(false);
  wrapper.unmount();
});

it("Task 6: kéo cửa sổ qua mốc 900px giữ nguyên chữ đang gõ, đóng rồi mở lại mới đổi kiểu khung", async () => {
  const listeners = [];
  const mql = {
    matches: true,
    media: "(min-width: 901px)",
    addEventListener: (_ev, fn) => listeners.push(fn),
    removeEventListener: (_ev, fn) => {
      const i = listeners.indexOf(fn);
      if (i >= 0) listeners.splice(i, 1);
    },
  };
  const origMatchMedia = window.matchMedia;
  window.matchMedia = vi.fn(() => mql);
  try {
    const wrapper = mount(Workspace, {
      global: {
        plugins: [pinia],
        stubs: {
          Dialog: {
            props: ["visible", "position"],
            template: '<section v-if="visible" data-testid="bottom-sheet" :data-pos="position"><slot /></section>',
          },
          LiveSpaBookingDetail: {
            props: ["booking"],
            template: '<textarea data-testid="draft-reject" />',
          },
          CustomerLookupPanel: true,
        },
      },
    });
    await flushPromises();

    await wrapper.get('[data-testid="open-101"]').trigger("click");
    await flushPromises();
    expect(wrapper.find("aside[data-testid='booking-pane']").exists()).toBe(true);
    await wrapper.get('[data-testid="draft-reject"]').setValue("Khách đổi giờ");

    mql.matches = false;
    for (const fn of listeners) fn({ matches: false });
    await flushPromises();

    // Vẫn giữ đúng <aside> và chữ đang gõ không mất
    expect(wrapper.get('[data-testid="draft-reject"]').element.value).toBe("Khách đổi giờ");

    // Đóng rồi mở lại mới chuyển sang Dialog bottom
    await wrapper.get('[data-testid="close-detail"]').trigger("click");
    await flushPromises();
    await wrapper.get('[data-testid="open-101"]').trigger("click");
    await flushPromises();
    expect(wrapper.find('[data-testid="bottom-sheet"]').exists()).toBe(true);

    // Nếu trình duyệt đổi kích thước lại >900px mà không phát sự kiện change, mở khung mới vẫn đọc lại media.matches
    await wrapper.get('[data-testid="close-detail"]').trigger("click");
    await flushPromises();
    mql.matches = true;
    await wrapper.get('[data-testid="open-101"]').trigger("click");
    await flushPromises();
    expect(wrapper.find("aside[data-testid='booking-pane']").exists()).toBe(true);
    wrapper.unmount();
  } finally {
    window.matchMedia = origMatchMedia;
  }
});

it("Task 6 (AC19): giữ loài/dị ứng khi changed thiếu trường và bỏ dự kiến sau tiếp nhận kể cả khi đọc lại lỗi", async () => {
  const today = localDate();
  api.getWorkspace.mockImplementation(async (query) => {
    if (query.trangThai === "CONFIRMED") {
      return workspacePage([
        sampleOrder(101, "CONFIRMED", today, {
          thuCung: [
            { maChiTietDon: 10, tenThuCung: "Bông", trangThai: "NOT_ARRIVED", loaiPet: "CHO", sizeDuKien: "M", dichVu: [] },
          ],
        }),
      ]);
    }
    return workspacePage([]);
  });

  api.getBookingDetail
    .mockResolvedValueOnce({
      success: true,
      data: sampleOrder(101, "CONFIRMED", today, {
        thuCung: [
          {
            maChiTietDon: 10,
            tenThuCung: "Bông",
            trangThai: "NOT_ARRIVED",
            loaiPet: "CHO",
            sizeDuKien: "M",
            ghiChuDiUng: "sữa",
            dichVu: [],
          },
        ],
      }),
    })
    .mockRejectedValueOnce(new Error("Mất mạng"));

  const wrapper = mount(Workspace, {
    global: {
      plugins: [pinia],
      stubs: {
        ...baseStubs,
        LiveSpaBookingDetail: {
          props: ["booking", "detailState"],
          template: `
            <div data-testid="ac19-view">
              <span>{{ booking.thuCung?.[0]?.loaiPet }}|{{ booking.thuCung?.[0]?.ghiChuDiUng }}|{{ booking.thuCung?.[0]?.sizeChot }}|{{ booking.thuCung?.[0]?.sizeThucTe }}|{{ detailState }}</span>
              <button data-testid="emit-checkin" @click="$emit('changed', { trangThai: 'IN_PROGRESS', pet: { maChiTietDon: 10, tenThuCung: 'Bông', trangThai: 'WAITING', sizeChot: 'L', sizeThucTe: 'L' } })">ci</button>
            </div>
          `,
        },
      },
    },
  });
  await flushPromises();
  await wrapper.get('[data-testid="open-101"]').trigger("click");
  await flushPromises();
  expect(wrapper.get('[data-testid="ac19-view"]').text()).toContain("CHO|sữa");

  await wrapper.get('[data-testid="emit-checkin"]').trigger("click");
  await flushPromises();

  expect(api.getBookingDetail).toHaveBeenCalledTimes(2);
  expect(wrapper.get('[data-testid="ac19-view"]').text()).toContain("CHO|sữa|L|L|error");
  wrapper.unmount();
});

it("Task 6: dời lịch sang ngày ngoài dải chuyển lịch và giữ khung mở; locked chặn Esc/đóng/đổi thẻ; focus và đổi tài khoản", async () => {
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime(new Date("2026-12-27T02:00:00Z"));
  api.getWorkspace.mockImplementation(async (query) => {
    if (query.trangThai === "PENDING") {
      return workspacePage([sampleOrder(101, "PENDING", "2026-12-27"), sampleOrder(102, "PENDING", "2026-12-27")]);
    }
    return workspacePage([]);
  });

  const isLocked = reactive({ value: false });
  const wrapper = mount(Workspace, {
    attachTo: document.body,
    global: {
      plugins: [pinia],
      stubs: {
        ...baseStubs,
        LiveSpaBookingDetail: {
          props: ["booking"],
          setup() {
            return { locked: isLocked };
          },
          expose: ["locked"],
          template: `
            <div data-testid="snapshot">{{ booking.maDon }}
              <button data-testid="emit-reschedule" @click="$emit('changed', { trangThai: 'PENDING', booking: { maDon: 101, trackingCode: 'CODE101', trangThai: 'PENDING', batDauDuKien: '2027-01-10T01:00:00Z', ketThucDuKien: '2027-01-10T05:00:00Z', thuCung: [] } })">move</button>
            </div>
          `,
        },
      },
    },
  });
  await flushPromises();

  // Mở khung -> focus pane-title; đóng khi thẻ còn -> trả focus về open-101
  await wrapper.get('[data-testid="open-101"]').trigger("click");
  await flushPromises();
  expect(document.activeElement).toBe(wrapper.get('[data-testid="pane-title"]').element);
  await wrapper.get('[data-testid="close-detail"]').trigger("click");
  await flushPromises();
  expect(document.activeElement).toBe(wrapper.get('[data-testid="open-101"]').element);

  // Mở lại -> đang gửi (locked) -> Esc, đóng, bấm thẻ khác đều không đổi khung
  await wrapper.get('[data-testid="open-101"]').trigger("click");
  await flushPromises();
  isLocked.value = true;
  await flushPromises();
  await wrapper.get('[data-testid="booking-pane"]').trigger("keydown", { key: "Escape" });
  await wrapper.get('[data-testid="close-detail"]').trigger("click");
  await wrapper.get('[data-testid="open-102"]').trigger("click");
  await flushPromises();
  expect(wrapper.get('[data-testid="snapshot"]').text()).toContain("101");

  // Hết locked -> dời lịch sang 2027-01-10 -> lịch nhảy tới ngày mới, khung vẫn mở
  isLocked.value = false;
  await flushPromises();
  await wrapper.get('[data-testid="emit-reschedule"]').trigger("click");
  await flushPromises();
  expect(wrapper.get('[data-testid="day-2027-01-10"]').attributes("aria-pressed")).toBe("true");
  expect(wrapper.find('[data-testid="booking-pane"]').exists()).toBe(true);

  // Đóng khung khi thẻ không còn trên ngày 2027-01-10 -> focus rơi về state-ALL
  await wrapper.get('[data-testid="close-detail"]').trigger("click");
  await flushPromises();
  expect(wrapper.find('[data-testid="booking-pane"]').exists()).toBe(false);
  expect(document.activeElement).toBe(wrapper.get('[data-testid="state-ALL"]').element);

  // Mở lại rồi đổi tài khoản -> khung đóng, ô tìm rỗng
  await wrapper.get('[data-testid="booking-search"]').setValue("lan");
  await wrapper.get('[data-testid="open-lookup"]').trigger("click");
  await flushPromises();
  expect(wrapper.find('[data-testid="booking-pane"]').exists()).toBe(true);

  useAuthStore().user = { maNhanVien: 99, vaiTro: "STAFF", isActive: true, quyen: ["BOOKING_APPROVE"] };
  await flushPromises();
  expect(wrapper.find('[data-testid="booking-pane"]').exists()).toBe(false);
  expect(wrapper.get('[data-testid="booking-search"]').element.value).toBe("");
  wrapper.unmount();
});

it("Task 7: hàng chờ duyệt mở trong khung, quay lại hàng chờ khi xem chi tiết/từ chối, và xác nhận cập nhật lịch ngay", async () => {
  const today = localDate();
  api.getWorkspace.mockImplementation(async (query) => {
    if (query.trangThai === "PENDING") {
      return workspacePage([
        sampleOrder(201, "PENDING", today, { trackingCode: "Q201" }),
        sampleOrder(202, "PENDING", today, { trackingCode: "Q202" }),
      ]);
    }
    if (query.trangThai === "CONFIRMED") {
      // Đơn 202 đã được tuần thấy ở CONFIRMED -> phải loại khỏi hàng chờ và đếm còn 1
      return workspacePage([sampleOrder(202, "CONFIRMED", today, { trackingCode: "Q202" })]);
    }
    return workspacePage([]);
  });

  const wrapper = mount(Workspace, {
    global: {
      plugins: [pinia],
      stubs: {
        ...baseStubs,
        BookingApprovalQueue: {
          props: ["bookings"],
          template: `
            <div data-testid="queue-stub">
              <span data-testid="queue-count">{{ bookings.length }}</span>
              <button v-for="b in bookings" :key="b.maDon" :data-testid="'q-open-'+b.maDon" @click="$emit('open', b)">open</button>
              <button v-for="b in bookings" :key="'c'+b.maDon" :data-testid="'q-ok-'+b.maDon" @click="$emit('confirmed', { ...b, trangThai: 'CONFIRMED' })">ok</button>
            </div>
          `,
        },
        LiveSpaBookingDetail: {
          props: ["booking"],
          template: `
            <div data-testid="detail-stub">
              {{ booking.maDon }}
              <button data-testid="emit-reject" @click="$emit('changed', { trangThai: 'CANCELLED', booking: { ...booking, trangThai: 'CANCELLED' } })">rej</button>
            </div>
          `,
        },
      },
    },
  });
  await flushPromises();

  // Đơn 202 đã ở CONFIRMED nên dải báo chỉ đếm 1 đơn chờ (201)
  expect(wrapper.get('[data-testid="open-queue"]').text()).toContain("1 đơn chờ duyệt");
  await wrapper.get('[data-testid="open-queue"]').trigger("click");
  await flushPromises();
  expect(wrapper.get('[data-testid="queue-count"]').text()).toBe("1");

  // Mở chi tiết từ hàng chờ -> có nút Quay lại hàng chờ; bấm quay lại về queue
  await wrapper.get('[data-testid="q-open-201"]').trigger("click");
  await flushPromises();
  expect(wrapper.get('[data-testid="back-to-queue"]').text()).toContain("Quay lại hàng chờ");
  await wrapper.get('[data-testid="back-to-queue"]').trigger("click");
  await flushPromises();
  expect(wrapper.find('[data-testid="queue-stub"]').exists()).toBe(true);

  // Xác nhận từ hàng chờ khi lần tải lại treo -> đơn rời hàng ngay, dải báo ẩn, thẻ trên lịch thành Đã xác nhận
  api.getWorkspace.mockImplementation(() => new Promise(() => {}));
  await wrapper.get('[data-testid="q-ok-201"]').trigger("click");
  await flushPromises();
  expect(wrapper.get('[data-testid="queue-count"]').text()).toBe("0");
  expect(wrapper.find('[data-testid="open-queue"]').exists()).toBe(false);
  expect(wrapper.get('[data-testid="open-201"]').text()).toContain("Đã xác nhận");
  wrapper.unmount();
});

it("Task 7: từ chối đơn mở từ hàng chờ sẽ tự quay lại hàng chờ và bỏ đơn đó", async () => {
  const today = localDate();
  api.getWorkspace.mockImplementation(async (query) => {
    if (query.trangThai === "PENDING") {
      return workspacePage([sampleOrder(301, "PENDING", today, { trackingCode: "Q301" })]);
    }
    return workspacePage([]);
  });

  const wrapper = mount(Workspace, {
    global: {
      plugins: [pinia],
      stubs: {
        ...baseStubs,
        BookingApprovalQueue: {
          props: ["bookings"],
          template: '<div data-testid="queue-stub">{{ bookings.length }}<button v-for="b in bookings" :key="b.maDon" :data-testid="\'q-open-\'+b.maDon" @click="$emit(\'open\', b)">open</button></div>',
        },
        LiveSpaBookingDetail: {
          props: ["booking"],
          template: '<button data-testid="emit-reject" @click="$emit(\'changed\', { trangThai: \'CANCELLED\', booking: { ...booking, trangThai: \'CANCELLED\' } })">rej</button>',
        },
      },
    },
  });
  await flushPromises();

  await wrapper.get('[data-testid="open-queue"]').trigger("click");
  await flushPromises();
  await wrapper.get('[data-testid="q-open-301"]').trigger("click");
  await flushPromises();

  api.getWorkspace.mockResolvedValue(workspacePage([]));
  await wrapper.get('[data-testid="emit-reject"]').trigger("click");
  await flushPromises();

  expect(wrapper.find('[data-testid="queue-stub"]').exists()).toBe(true);
  expect(wrapper.get('[data-testid="queue-stub"]').text()).toContain("0");
  wrapper.unmount();
});

it("Task 9 self-review: từ chối đơn từ hàng chờ vẫn quay lại hàng chờ khi chi tiết emit busy(true) trước changed", async () => {
  const today = localDate();
  api.getWorkspace.mockImplementation(async (query) => {
    if (query.trangThai === "PENDING") {
      return workspacePage([sampleOrder(305, "PENDING", today, { trackingCode: "Q305" })]);
    }
    return workspacePage([]);
  });

  const wrapper = mount(Workspace, {
    global: {
      plugins: [pinia],
      stubs: {
        ...baseStubs,
        BookingApprovalQueue: {
          props: ["bookings"],
          template: '<div data-testid="queue-stub">{{ bookings.length }}<button v-for="b in bookings" :key="b.maDon" :data-testid="\'q-open-\'+b.maDon" @click="$emit(\'open\', b)">open</button></div>',
        },
        LiveSpaBookingDetail: {
          props: ["booking"],
          methods: {
            rejectLikeReal() {
              this.$emit("busy", true);
              this.$emit("changed", { trangThai: "CANCELLED", booking: { ...this.booking, trangThai: "CANCELLED" } });
              this.$emit("busy", false);
            },
          },
          template: '<button data-testid="emit-reject-real" @click="rejectLikeReal">rej</button>',
        },
      },
    },
  });
  await flushPromises();

  await wrapper.get('[data-testid="open-queue"]').trigger("click");
  await flushPromises();
  await wrapper.get('[data-testid="q-open-305"]').trigger("click");
  await flushPromises();

  api.getWorkspace.mockResolvedValue(workspacePage([]));
  await wrapper.get('[data-testid="emit-reject-real"]').trigger("click");
  await flushPromises();

  expect(wrapper.find('[data-testid="queue-stub"]').exists()).toBe(true);
  expect(wrapper.get('[data-testid="queue-stub"]').text()).toContain("0");
  wrapper.unmount();
});

it("Task 9 self-review: phím Escape không đóng khung phải khi có dialog con đang mở", async () => {
  const wrapper = mount(Workspace, {
    attachTo: document.body,
    global: {
      plugins: [pinia],
      stubs: {
        ...baseStubs,
        LiveSpaBookingDetail: {
          props: ["booking"],
          template: '<div data-testid="snapshot">{{ booking.maDon }}<div role="dialog">Confirm</div></div>',
        },
      },
    },
  });
  await flushPromises();

  await wrapper.get('[data-testid="open-101"]').trigger("click");
  await flushPromises();
  expect(wrapper.find('[data-testid="booking-pane"]').exists()).toBe(true);

  window.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape", bubbles: true }));
  await flushPromises();
  expect(wrapper.find('[data-testid="booking-pane"]').exists()).toBe(true);
  wrapper.unmount();
});

it("tải lại danh sách lưu trú khi bàn giao đơn nằm ngoài 7 ngày đang xem", async () => {
  testRoute.query = { tab: "stays", group: "DANG_O" };
  api.getBookingDetail.mockResolvedValue({ success: true, data: sampleOrder(9, "IN_PROGRESS", "2026-01-10") });
  const refresh = vi.fn();
  const wrapper = mount(Workspace, {
    global: {
      plugins: [pinia],
      stubs: {
        ...baseStubs,
        HotelStayList: {
          emits: ["open-booking"],
          template: '<button data-testid="stay" @click="$emit(\'open-booking\', { maDon: 9, maChiTietDon: 90 })">stay</button>',
          methods: { refresh },
        },
        LiveSpaBookingDetail: {
          props: ["booking"],
          emits: ["changed"],
          template: '<button data-testid="finish" @click="$emit(\'changed\', { trangThai: \'COMPLETED\', reloadOnly: true, pet: { maChiTietDon: 90, trangThai: \'DONE\' } })">finish</button>',
        },
      },
    },
  });
  await flushPromises();
  await wrapper.get('[data-testid="stay"]').trigger("click");
  await flushPromises();
  await wrapper.get('[data-testid="finish"]').trigger("click");
  await flushPromises();

  expect(wrapper.find('[data-testid="finish"]').exists()).toBe(false);
  expect(refresh).toHaveBeenCalledTimes(1);
  expect(refresh).toHaveBeenCalledWith({ checkPetId: 90 });
  wrapper.unmount();
});

it("báo lỗi thay vì lịch trống khi server từ chối quyền, tải lại được", async () => {
  const allowed = api.getWorkspace.getMockImplementation();
  api.getWorkspace.mockResolvedValue({ success: false, errorCode: "FORBIDDEN", message: "Không có quyền" });
  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: baseStubs } });
  await flushPromises();

  expect(wrapper.text()).toContain("Không tải được lịch hẹn");
  expect(wrapper.get('[data-testid="state-ALL"]').text()).toContain("–");
  expect(wrapper.text()).not.toMatch(/trống|Chưa có đơn/);

  api.getWorkspace.mockImplementation(allowed);
  await wrapper.get('[data-testid="calendar-reload"]').trigger("click");
  await flushPromises();
  expect(wrapper.text()).not.toContain("Không tải được lịch hẹn");
  expect(wrapper.find('[data-testid="open-101"]').exists()).toBe(true);
  wrapper.unmount();
});

it("không báo 0 hoặc trống khi tuần còn đang tải", async () => {
  const allowed = api.getWorkspace.getMockImplementation();
  let release;
  const gate = new Promise((resolve) => { release = resolve; });
  api.getWorkspace.mockImplementation(async (query) => {
    if (query.trangThai !== "PENDING") await gate;
    return allowed(query);
  });
  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: baseStubs } });
  await flushPromises();

  expect(wrapper.find('[data-testid="open-101"]').exists()).toBe(true);
  expect(wrapper.get('[data-testid="state-PENDING"]').text()).toContain("1");
  for (const key of ["ALL", "CONFIRMED", "IN_PROGRESS", "READY", "COMPLETED", "CANCELLED"]) {
    expect(wrapper.get(`[data-testid="state-${key}"]`).text()).toContain("–");
  }
  expect(wrapper.text()).not.toMatch(/trống|Chưa có đơn/);

  await wrapper.get('[data-testid="state-CONFIRMED"]').trigger("click");
  expect(wrapper.text()).toContain("Đang tải");
  expect(wrapper.text()).not.toContain("Không có đơn khớp");

  release();
  await flushPromises();
  expect(wrapper.get('[data-testid="state-CONFIRMED"]').text()).toContain("0");
  expect(wrapper.text()).toContain("Không có đơn khớp");
  wrapper.unmount();
});

it("đổi tuần sau khi bị từ chối quyền thì đọc lại cả hàng chờ", async () => {
  const allowed = api.getWorkspace.getMockImplementation();
  api.getWorkspace.mockResolvedValue({ success: false, errorCode: "FORBIDDEN", message: "Không có quyền" });
  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: baseStubs } });
  await flushPromises();
  api.getWorkspace.mockImplementation(allowed);

  await wrapper.get('[data-testid="week-next"]').trigger("click");
  await flushPromises();
  expect(wrapper.text()).toContain("1 đơn chờ duyệt");
  expect(wrapper.text()).not.toContain("Đang tải");
  wrapper.unmount();
});

it("quyền đổi khi đang mở lịch thì tự tải lại, không kẹt ở trạng thái đang tải", async () => {
  const wrapper = mount(Workspace, { global: { plugins: [pinia], stubs: baseStubs } });
  await flushPromises();
  const auth = useAuthStore();
  auth.user = { ...auth.user, quyen: ["BOOKING_APPROVE"] };
  await flushPromises();

  expect(wrapper.find('[data-testid="open-101"]').exists()).toBe(true);
  expect(wrapper.text()).not.toContain("Đang tải");
  wrapper.unmount();
});
