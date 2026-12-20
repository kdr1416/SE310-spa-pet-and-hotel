// @vitest-environment jsdom
import { it, describe, expect, vi } from "vitest";
import { mount, flushPromises } from "@vue/test-utils";
import BookingProgress from "../../src/components/tracking/BookingProgress.vue";
import { createPinia } from "pinia";
import Tracking from "../../src/views/customer/CustomerTrackingView.vue";
const lookup = vi.hoisted(() => vi.fn());
vi.mock("../../src/services/api/bookingService", () => ({
  bookingService: { lookupBooking: lookup },
}));
vi.mock("../../src/services/api/catalogService", () => ({
  catalogService: { catalog: async () => ({ data: { services: [] } }) },
}));
vi.mock("vue-router", () => ({
  useRoute: () => ({ query: { code: "TRK-DEMO" } }),
}));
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
