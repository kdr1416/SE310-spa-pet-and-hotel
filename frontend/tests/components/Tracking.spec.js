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
});
