// @vitest-environment jsdom
import { it, describe, expect, vi, afterEach, beforeEach } from "vitest";
import { mount, flushPromises } from "@vue/test-utils";
import BookingProgress from "../../src/components/tracking/BookingProgress.vue";
import { createPinia } from "pinia";
import Tracking from "../../src/views/customer/CustomerTrackingView.vue";
const lookup = vi.hoisted(() => vi.fn());
const api = vi.hoisted(() => ({
  cancelTrackingBooking: vi.fn(), customerRequest: vi.fn(), createTrackingReview: vi.fn(),
}));
const flags = vi.hoisted(() => ({ mock: true }));
vi.mock("../../src/services/api/httpClient", () => ({
  get IS_MOCK_ENABLED() { return flags.mock; },
}));
vi.mock("../../src/services/api/bookingService", () => ({
  bookingService: { lookupBooking: lookup, ...api },
}));
vi.mock("../../src/services/api/catalogService", () => ({
  catalogService: { catalog: async () => ({ data: { services: [] } }) },
}));
vi.mock("vue-router", () => ({
  useRoute: () => ({ query: { code: "TRK-DEMO" } }),
}));
describe("live tracking", () => {
  let w;
  const reason = "Lịch hẹn còn phụ phí hiệu lực. Vui lòng liên hệ PetSpa để được hỗ trợ.";
  const result = (fields = {}) => ({ data: {
    id: 1, trackingCode: "TRK-DEMO", trangThai: "CONFIRMED", chiTietDonList: [], requests: [],
    khachHang: { soDienThoai: "0900000000" }, hanhDongChoPhep: [], lyDoKhongTheHuy: reason, ...fields,
  } });
  const allowed = result({ hanhDongChoPhep: ["CANCEL"], lyDoKhongTheHuy: null });
  const toggle = "[data-testid=tracking-cancel-toggle]";
  const input = "[data-testid=tracking-cancel-reason]";
  async function search(response) {
    lookup.mockResolvedValueOnce(response);
    await w.get("#tracking-code").setValue(response.data.trackingCode);
    await w.get("#tracking-phone").setValue("0900000000");
    await w.get("[data-testid=lookup-form]").trigger("submit");
    await flushPromises();
  }
  beforeEach(() => {
    flags.mock = false;
    vi.useFakeTimers();
    vi.clearAllMocks();
    w = mount(Tracking, { global: { plugins: [createPinia()], stubs: { RouterLink: true } } });
  });
  afterEach(() => {
    w.unmount();
    vi.useRealTimers();
    flags.mock = true;
    lookup.mockReset();
  });

  it("shows no empty customer row, since the public lookup returns no name", async () => {
    await search(result());
    expect(w.text()).toContain("Điện thoại");
    expect(w.text()).not.toContain("Khách hàng");
  });

  it("shows the return shift, sessions and private care that the lookup already returns", async () => {
    const pet = {
      id: 1, maLoaiPhong: 2, trangThaiChamSoc: "WAITING", label: "Tắm + Sấy", nhatKyChamSoc: [], thuCung: { tenThuCung: "Milo" },
      chamSocRieng: { viec: ["UONG_THUOC"], phiMoiDem: 50000 },
      dichVu: [
        { maDichVuTrongDon: 1, tenDichVu: "Tắm", ngay: "2035-01-02", tenCa: "Sáng", giaChot: 120000, trangThai: "CHO_THUC_HIEN" },
        { maDichVuTrongDon: 2, tenDichVu: "Sấy", ngay: "2035-01-03", tenCa: "Chiều", giaChot: null, trangThai: "HUY" },
      ],
    };
    await search(result({ date: "2035-01-01", endDate: "2035-01-04", tenCaTra: "Sáng", chiTietDonList: [pet] }));
    expect(w.get("[data-testid=tracking-return]").text()).toMatch(/04\/01\/2035.*Sáng/);
    const lines = w.findAll("[data-testid=tracking-pet-line]").map((line) => line.text().replace(/\s+/g, " "));
    expect(lines).toEqual([
      expect.stringMatching(/^Tắm · 02\/01 · Sáng · 120\.000/),
      expect.stringMatching(/^Sấy · 03\/01 · Chiều · Đã hủy$/),
      expect.stringMatching(/^Chăm sóc riêng · 50\.000 ₫\/đêm$/),
    ]);
  });

  it("lists what the estimated total is made of, per pet and for the whole booking", async () => {
    const pet = {
      id: 1, maLoaiPhong: 2, trangThaiChamSoc: "WAITING", label: "Tắm", nhatKyChamSoc: [], thuCung: { tenThuCung: "Milo" },
      chamSocRieng: { viec: ["UONG_THUOC"], phiMoiDem: 50000 },
      dichVu: [{ maDichVuTrongDon: 7, tenDichVu: "Tắm", ngay: "2035-01-02", tenCa: "Sáng", giaChot: null, trangThai: "CHO_THUC_HIEN" }],
    };
    const line = (tenKhoan, soLuong, donGia, extra = {}) =>
      ({ maChiTietDon: 1, maDichVuTrongDon: null, tenKhoan, soLuong, donGia, thanhTien: donGia * soLuong, ...extra });
    await search(result({
      date: "2035-01-01", endDate: "2035-01-04", tongTienTamTinh: 1195000, chiTietDonList: [pet],
      chiTietTamTinh: [
        line("Tắm", 1, 150000, { maDichVuTrongDon: 7 }), line("Tiền phòng", 3, 250000), line("Phụ thu ca trả", 1, 125000),
        line("Chăm sóc riêng", 3, 50000), line("Phí đón", 1, 20000, { maChiTietDon: null }),
      ],
    }));
    const text = (id) => w.findAll(`[data-testid=${id}]`).map((x) => x.text().replace(/\s+/g, " "));
    expect(text("tracking-pet-line")).toEqual([
      "Tắm · 02/01 · Sáng · 150.000 ₫",
      "Tiền phòng · 3 đêm × 250.000 ₫ · 750.000 ₫",
      "Phụ thu ca trả · 125.000 ₫",
      "Chăm sóc riêng · 3 đêm × 50.000 ₫ · 150.000 ₫",
    ]);
    expect(text("tracking-shared-line")).toEqual(["Phí đón · 20.000 ₫"]);
  });

  it("opens cancellation on demand and preserves the draft during polling", async () => {
    await search(allowed);
    expect(w.find(input).exists()).toBe(false);
    expect(w.get(toggle).attributes("aria-expanded")).toBe("false");
    await w.get(toggle).trigger("click");
    expect(w.get(toggle).attributes("aria-expanded")).toBe("true");
    await w.get(input).setValue("Bận việc");
    lookup.mockResolvedValueOnce(allowed);
    await vi.advanceTimersByTimeAsync(10000);
    expect(lookup).toHaveBeenCalledTimes(2);
    expect(w.get(input).element.value).toBe("Bận việc");
  });

  it("accepts a slow response instead of starting a second poll after ten seconds", async () => {
    await search(result({ trangThai: "IN_PROGRESS" }));
    lookup.mockImplementationOnce(() => new Promise(resolve => {
      setTimeout(() => resolve(result({ trangThai: "COMPLETED" })), 11000);
    }));
    await vi.advanceTimersByTimeAsync(21000);
    expect(lookup).toHaveBeenCalledTimes(2);
    expect(w.find("[data-testid=review-rating]").exists()).toBe(true);
  });

  it("hides a late lookup when the visitor returns without verifying again", async () => {
    const pinia = w.vm.$pinia;
    let finish;
    lookup.mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    await w.get("#tracking-phone").setValue("0900000000");
    await w.get("[data-testid=lookup-form]").trigger("submit");
    w.unmount();
    w = mount(Tracking, { global: { plugins: [pinia], stubs: { RouterLink: true } } });
    finish(allowed);
    await flushPromises();
    expect(w.find("[data-testid=tracking-result]").exists()).toBe(false);
  });

  it("ignores a late poll for a previous booking", async () => {
    await search(allowed);
    let finish;
    lookup.mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    await vi.advanceTimersByTimeAsync(10000);
    await search(result({ id: 2, trackingCode: "TRK-NEXT" }));
    finish(allowed);
    await flushPromises();
    expect(w.get("[data-testid=tracking-result]").text()).toContain("TRK-NEXT");
  });

  it("keeps a retry on the original request but clears it for a different booking", async () => {
    await search(allowed);
    await w.get(toggle).trigger("click");
    await w.get(input).setValue("Bận việc");
    api.cancelTrackingBooking.mockRejectedValue(new Error("Timeout"));
    const submit = async () => {
      await w.get("[data-testid=tracking-cancel-section] form").trigger("submit");
      await flushPromises();
    };
    await submit();
    await submit();
    const calls = api.cancelTrackingBooking.mock.calls;
    expect(calls[0][0].requestId).toBeTruthy();
    expect(calls[1][0]).toEqual(calls[0][0]);
    await search(result({ ...allowed.data, id: 2, trackingCode: "TRK-NEXT" }));
    expect(w.find(input).exists()).toBe(false);
    await w.get(toggle).trigger("click");
    expect(w.get(input).element.value).toBe("");
    await w.get(input).setValue("Đổi lịch");
    await submit();
    expect(calls[2][0]).toMatchObject({ trackingCode: "TRK-NEXT", lyDo: "Đổi lịch" });
    expect(calls[2][0].requestId).not.toBe(calls[0][0].requestId);
  });

  it.each(["PENDING", "CONFIRMED"])("explains blocked cancellation for %s", async trangThai => {
    await search(result({ trangThai }));
    expect(w.text()).toContain(reason);
    expect(w.find(input).exists()).toBe(false);
    expect(w.find(toggle).exists()).toBe(false);
  });

  it.each(["COMPLETED", "CANCELLED"])("hides cancellation guidance for %s", async trangThai => {
    await search(result({ trangThai, hoaDon: { trangThaiThanhToan: "PAID", ctHoaDonList: [] } }));
    expect(w.text()).not.toContain(reason);
    expect(w.text()).toContain("Đã thanh toán");
    expect(w.text()).not.toContain("PAID");
  });

  it.each(["CONFIRMED", "IN_PROGRESS"])("shows contact guidance for %s and submits only a review after completion", async trangThai => {
    await search(result({ trangThai }));
    expect(w.find("[data-testid=request-type]").exists()).toBe(false);
    expect(w.text()).toContain("Liên hệ PetSpa");
    lookup.mockResolvedValueOnce(result({ trangThai: "COMPLETED" }));
    await vi.advanceTimersByTimeAsync(10000);
    expect(w.find("[data-testid=request-type]").exists()).toBe(false);
    await w.get("[data-testid=review-rating]").setValue(4);
    await w.get("[data-testid=request-note]").setValue("Rất tốt");
    await w.get("[data-testid=tracking-feedback-section] form").trigger("submit");
    await flushPromises();
    expect(api.createTrackingReview).toHaveBeenCalledWith(expect.objectContaining({ soSao: 4, binhLuan: "Rất tốt" }));
    expect(api.customerRequest).not.toHaveBeenCalled();
  });
});

it("removes the prior result when a subsequent lookup fails", async () => {
  lookup
    .mockResolvedValueOnce({
      data: {
        id: "demo",
        trackingCode: "TRK-DEMO",
        trangThai: "PENDING",
        khachHang: { tenKhachHang: "Demo", soDienThoai: "0900000000" },
        chiTietDonList: [],
        requests: [],
      },
    })
    .mockRejectedValueOnce(new Error("Thông tin tra cứu không chính xác."));
  const w = mount(Tracking, {
    global: { plugins: [createPinia()], stubs: { RouterLink: true } },
  });
  await flushPromises();
  await w.get("#tracking-phone").setValue("0900000000");
  await w.get("[data-testid=lookup-form]").trigger("submit");
  await flushPromises();
  expect(w.find("[data-testid=tracking-result]").exists()).toBe(true);
  await w.get("#tracking-code").setValue("bad");
  await w.get("[data-testid=lookup-form]").trigger("submit");
  await flushPromises();
  expect(w.find("[data-testid=tracking-result]").exists()).toBe(false);
  expect(w.text()).toContain("Thông tin tra cứu không chính xác.");
  w.unmount();
});

it("keeps tracking result mounted during 10s background refresh", async () => {
  vi.useFakeTimers();
  try {
    let resolvePoll;
    lookup
      .mockResolvedValueOnce({
        data: {
          id: "demo",
          trackingCode: "TRK-DEMO",
          trangThai: "PENDING",
          khachHang: { tenKhachHang: "Demo", soDienThoai: "0900000000" },
          chiTietDonList: [],
          requests: [],
        },
      })
      .mockImplementationOnce(
        () => new Promise((resolve) => { resolvePoll = resolve; }),
      );

    const w = mount(Tracking, {
      global: { plugins: [createPinia()], stubs: { RouterLink: true } },
    });
    await flushPromises();
    await w.get("#tracking-phone").setValue("0900000000");
    await w.get("[data-testid=lookup-form]").trigger("submit");
    await flushPromises();
    expect(w.find("[data-testid=tracking-result]").exists()).toBe(true);

    vi.advanceTimersByTime(10000);
    await flushPromises();
    expect(w.find("[data-testid=tracking-result]").exists()).toBe(true);

    resolvePoll({
      data: {
        id: "demo",
        trackingCode: "TRK-DEMO",
        trangThai: "CONFIRMED",
        khachHang: { tenKhachHang: "Demo", soDienThoai: "0900000000" },
        chiTietDonList: [],
        requests: [],
      },
    });
    await flushPromises();
    expect(w.find("[data-testid=tracking-result]").exists()).toBe(true);
    w.unmount();
  } finally {
    vi.useRealTimers();
  }
});

it("shows tienCoc block when booking has deposit", async () => {
  lookup.mockResolvedValueOnce({
    data: {
      id: "dep-1",
      trackingCode: "TRK-DEMO",
      trangThai: "PENDING",
      khachHang: { tenKhachHang: "Demo", soDienThoai: "0900000000" },
      chiTietDonList: [],
      requests: [],
      tienCoc: { soTienYeuCau: 300000, trangThaiYeuCau: "CHO_THU" },
    },
  });
  const w = mount(Tracking, {
    global: { plugins: [createPinia()], stubs: { RouterLink: true } },
  });
  await flushPromises();
  await w.get("#tracking-phone").setValue("0900000000");
  await w.get("[data-testid=lookup-form]").trigger("submit");
  await flushPromises();
  expect(w.find("[data-testid=tracking-tien-coc]").exists()).toBe(true);
  expect(w.find("[data-testid=tracking-tien-coc]").text()).toContain("300");
  w.unmount();
});

it("hides tienCoc block when booking has no deposit", async () => {
  lookup.mockResolvedValueOnce({
    data: {
      id: "no-dep-1",
      trackingCode: "TRK-DEMO",
      trangThai: "PENDING",
      khachHang: { tenKhachHang: "Demo", soDienThoai: "0900000000" },
      chiTietDonList: [],
      requests: [],
    },
  });
  const w = mount(Tracking, {
    global: { plugins: [createPinia()], stubs: { RouterLink: true } },
  });
  await flushPromises();
  await w.get("#tracking-phone").setValue("0900000000");
  await w.get("[data-testid=lookup-form]").trigger("submit");
  await flushPromises();
  expect(w.find("[data-testid=tracking-tien-coc]").exists()).toBe(false);
  w.unmount();
});

it("shows READY handover progress when booking is IN_PROGRESS and all active pets are READY", async () => {
  lookup.mockResolvedValueOnce({
    data: {
      id: "ready-1",
      trackingCode: "TRK-DEMO",
      trangThai: "IN_PROGRESS",
      khachHang: { tenKhachHang: "Demo", soDienThoai: "0900000000" },
      chiTietDonList: [
        {
          id: 1,
          trangThaiChamSoc: "READY",
          thuCung: { tenThuCung: "Milo", loaiPet: "CHO", giongLoai: "Poodle", canNangDangKy: 4 },
          nhatKyChamSoc: [],
          label: "Tắm",
        },
      ],
      requests: [],
    },
  });

  const w = mount(Tracking, {
    global: { plugins: [createPinia()], stubs: { RouterLink: true } },
  });
  await flushPromises();
  await w.get("#tracking-phone").setValue("0900000000");
  await w.get("[data-testid=lookup-form]").trigger("submit");
  await flushPromises();

  const currentStep = w.get('[aria-current="step"]');
  expect(currentStep.text()).toContain("Sẵn sàng bàn giao");
  w.unmount();
});

describe("BookingProgress — 5-step contract (no WAITING)", () => {
  it("renders exactly 5 steps", () => {
    const w = mount(BookingProgress, { props: { status: "PENDING" } });
    expect(w.findAll("li")).toHaveLength(5);
    w.unmount();
  });

  it("CONFIRMED marks step 2 as current", () => {
    const w = mount(BookingProgress, { props: { status: "CONFIRMED" } });
    const current = w.get('[aria-current="step"]');
    expect(current.text()).toContain("Đã xác nhận");
    w.unmount();
  });

  it("does not render WAITING step", () => {
    const w = mount(BookingProgress, { props: { status: "PENDING" } });
    expect(w.text()).not.toContain("Chờ tiếp nhận");
    w.unmount();
  });

  it("CANCELLED shows error message and no step is marked current", () => {
    const w = mount(BookingProgress, { props: { status: "CANCELLED" } });
    expect(w.findAll('[aria-current="step"]')).toHaveLength(0);
    expect(w.text()).toContain("hủy");
    w.unmount();
  });
});

it("loadedAt not updated when refresh returns success:false", async () => {
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime(new Date("2035-01-01T02:00:00Z"));
  try {
    lookup
      .mockResolvedValueOnce({
        data: {
          id: "ref-1",
          trackingCode: "TRK-DEMO",
          trangThai: "PENDING",
          khachHang: { tenKhachHang: "Demo", soDienThoai: "0900000000" },
          chiTietDonList: [],
          requests: [],
        },
      })
      .mockRejectedValueOnce(new Error("Network error"));

    const w = mount(Tracking, {
      global: { plugins: [createPinia()], stubs: { RouterLink: true } },
    });
    await flushPromises();
    await w.get("#tracking-phone").setValue("0900000000");
    await w.get("[data-testid=lookup-form]").trigger("submit");
    await flushPromises();

    expect(w.find("[data-testid=tracking-result]").exists()).toBe(true);
    // 02:00Z = 09:00 giờ Việt Nam
    expect(w.text()).toContain("Dữ liệu tải lúc 09:00 01/01/2035");

    vi.setSystemTime(new Date("2035-01-01T05:30:00Z"));
    await w.findAll("button").find((b) => b.text() === "Tải cập nhật").trigger("click");
    await flushPromises();

    expect(lookup).toHaveBeenCalledTimes(2);
    expect(w.text()).toContain("Dữ liệu tải lúc 09:00 01/01/2035");
    expect(w.text()).not.toContain("12:30");
    expect(w.find("[data-testid=tracking-result]").exists()).toBe(true);
  } finally {
    vi.useRealTimers();
  }
});

it("deposit CHO_THU shows hetHanAt, DA_DAP_UNG does not", async () => {
  lookup.mockResolvedValueOnce({
    data: {
      id: "dep-2",
      trackingCode: "TRK-DEMO",
      trangThai: "PENDING",
      khachHang: { tenKhachHang: "Demo", soDienThoai: "0900000000" },
      chiTietDonList: [],
      requests: [],
      tienCoc: { soTienYeuCau: 300000, trangThaiYeuCau: "CHO_THU", hetHanAt: "2026-12-25T10:00:00+07:00" },
    },
  });
  const w = mount(Tracking, {
    global: { plugins: [createPinia()], stubs: { RouterLink: true } },
  });
  await flushPromises();
  await w.get("#tracking-phone").setValue("0900000000");
  await w.get("[data-testid=lookup-form]").trigger("submit");
  await flushPromises();
  expect(w.find("[data-testid=tracking-tien-coc]").text()).toContain("Chờ thu cọc");
  expect(w.find("[data-testid=tracking-tien-coc]").text()).toContain("Hạn thanh toán");
  w.unmount();
});

it("deposit DA_DAP_UNG shows label without hetHanAt deadline", async () => {
  lookup.mockResolvedValueOnce({
    data: {
      id: "dep-3",
      trackingCode: "TRK-DEMO",
      trangThai: "CONFIRMED",
      khachHang: { tenKhachHang: "Demo", soDienThoai: "0900000000" },
      chiTietDonList: [],
      requests: [],
      tienCoc: { soTienYeuCau: 300000, trangThaiYeuCau: "DA_DAP_UNG", hetHanAt: "2026-12-25T10:00:00+07:00" },
    },
  });
  const w = mount(Tracking, {
    global: { plugins: [createPinia()], stubs: { RouterLink: true } },
  });
  await flushPromises();
  await w.get("#tracking-phone").setValue("0900000000");
  await w.get("[data-testid=lookup-form]").trigger("submit");
  await flushPromises();
  const block = w.find("[data-testid=tracking-tien-coc]");
  expect(block.text()).toContain("Đã nhận đủ cọc");
  expect(block.text()).not.toContain("Hạn thanh toán");
  w.unmount();
});

// M12: neutral heading for every deposit state; deadline only while CHO_THU
describe("M12 deposit block heading and deadline per state", () => {
  it.each([
    ["CHO_THU", "Chờ thu cọc", true],
    ["DA_DAP_UNG", "Đã nhận đủ cọc", false],
    ["HET_HAN", "Hết hạn cọc", false],
    ["HUY", "Hủy yêu cầu cọc", false],
  ])("%s", async (state, label, showsDeadline) => {
    lookup.mockResolvedValueOnce({
      data: {
        id: `dep-${state}`,
        trackingCode: "TRK-DEMO",
        trangThai: "PENDING",
        khachHang: { tenKhachHang: "Demo", soDienThoai: "0900000000" },
        chiTietDonList: [],
        requests: [],
        tienCoc: { soTienYeuCau: 300000, trangThaiYeuCau: state, hetHanAt: "2026-12-25T10:00:00+07:00" },
      },
    });
    const w = mount(Tracking, { global: { plugins: [createPinia()], stubs: { RouterLink: true } } });
    await flushPromises();
    await w.get("#tracking-phone").setValue("0900000000");
    await w.get("[data-testid=lookup-form]").trigger("submit");
    await flushPromises();
    const text = w.get("[data-testid=tracking-tien-coc]").text();
    expect(text).toContain("Thông tin đặt cọc");
    expect(text).not.toContain("Yêu cầu đặt cọc");
    expect(text).toContain(label);
    expect(text.includes("Hạn thanh toán")).toBe(showsDeadline);
    w.unmount();
  });
});

// W2-R05: customer sees refund progress (status + amount only, never reason/reference)
describe("W2-R05 refund status in tracking", () => {
  const refund = (soTien, trangThai) => ({ maHoanCoc: 1, maTienCoc: 1, soTien, lyDo: "Lý do nội bộ XYZ", trangThai, hoanAt: null, thamChieu: "REF-SECRET-123" });
  it.each([
    ["no refund", { danhHoan: 0, daHoan: 0, hoanCoc: [] }, null],
    ["pending", { danhHoan: 75000, daHoan: 0, hoanCoc: [refund(75000, "CHO_HOAN")] }, "Đang xử lý hoàn cọc: 75.000"],
    ["partial", { danhHoan: 30000, daHoan: 30000, hoanCoc: [refund(30000, "DA_HOAN")] }, "Đã hoàn một phần cọc: 30.000"],
    ["full", { danhHoan: 75000, daHoan: 75000, hoanCoc: [refund(75000, "DA_HOAN")] }, "Đã hoàn toàn bộ cọc: 75.000"],
  ])("%s", async (_name, money, expected) => {
    lookup.mockResolvedValueOnce({
      data: {
        id: "dep-refund", trackingCode: "TRK-DEMO", trangThai: "CANCELLED",
        khachHang: { tenKhachHang: "Demo", soDienThoai: "0900000000" },
        chiTietDonList: [], requests: [],
        tienCoc: { soTienYeuCau: 75000, trangThaiYeuCau: "DA_DAP_UNG", thucNhan: 75000, khauTru: 0, giuLai: 0, ...money },
      },
    });
    const w = mount(Tracking, { global: { plugins: [createPinia()], stubs: { RouterLink: true } } });
    await flushPromises();
    await w.get("#tracking-phone").setValue("0900000000");
    await w.get("[data-testid=lookup-form]").trigger("submit");
    await flushPromises();
    const text = w.get("[data-testid=tracking-tien-coc]").text();
    expect(text).toContain("Thông tin đặt cọc");
    if (expected) expect(text).toContain(expected);
    else expect(text).not.toMatch(/hoàn/i);
    expect(text).not.toContain("XYZ");
    expect(text).not.toContain("REF-SECRET");
    w.unmount();
  });
});
