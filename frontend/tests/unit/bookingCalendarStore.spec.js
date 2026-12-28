// @vitest-environment jsdom
import { createPinia, setActivePinia } from "pinia";
import { beforeEach, expect, it, vi } from "vitest";

const services = vi.hoisted(() => ({ getWorkspace: vi.fn(), listCareTasks: vi.fn() }));
vi.mock("@/services/api/bookingService", () => ({ bookingService: services }));

import { useWorkspaceStore } from "@/stores/workspace";
import { useAuthStore } from "@/stores/auth";

function deferred() {
  let resolve, reject;
  const promise = new Promise((res, rej) => { resolve = res; reject = rej; });
  return { promise, resolve, reject };
}

const booking = (maDon, trangThai = "CONFIRMED", more = {}) => ({
  maDon,
  trackingCode: `CODE${maDon}`,
  trangThai,
  date: "2026-12-27",
  thoiGianBatDau: "2026-12-27T01:00:00Z",
  khachHang: { tenKhachHang: `Khách ${maDon}`, soDienThoai: "0901234567" },
  thuCung: [{ maChiTietDon: maDon * 10, tenThuCung: "Bông", trangThai: "NOT_ARRIVED", loaiPet: "CHO", sizeDuKien: "M" }],
  ...more,
});

const page = (bookings, tongSo = bookings.length, trang = 1, kichThuocTrang = 100) => ({
  success: true,
  data: { bookings, users: [], requests: [], trang, kichThuocTrang, tongSo },
});

beforeEach(() => {
  setActivePinia(createPinia());
  vi.resetAllMocks();
});

it("AC1/B1 đọc đủ 5 trạng thái song song và không gửi ngày cho hàng chờ PENDING", async () => {
  const byState = {
    PENDING: [booking(1, "PENDING")],
    CONFIRMED: [booking(2, "CONFIRMED")],
    IN_PROGRESS: [booking(3, "IN_PROGRESS")],
    COMPLETED: [booking(4, "COMPLETED")],
    CANCELLED: [booking(5, "CANCELLED")],
  };
  services.getWorkspace.mockImplementation(async (query) => page(byState[query.trangThai] ?? []));

  const store = useWorkspaceStore();
  await Promise.all([store.loadBookingQueue(), store.loadBookingWeek("2026-12-27")]);

  expect(services.getWorkspace).toHaveBeenCalledTimes(5);
  const calls = services.getWorkspace.mock.calls.map(([q]) => q);
  const pendingCall = calls.find((q) => q.trangThai === "PENDING");
  expect(pendingCall).toEqual({ trang: 1, kichThuocTrang: 100, trangThai: "PENDING" });
  expect(pendingCall).not.toHaveProperty("tuNgay");
  expect(pendingCall).not.toHaveProperty("denNgay");

  for (const state of ["CONFIRMED", "IN_PROGRESS", "COMPLETED", "CANCELLED"]) {
    expect(calls).toContainEqual({
      trang: 1,
      kichThuocTrang: 100,
      trangThai: state,
      tuNgay: "2026-12-27",
      denNgay: "2027-01-02",
    });
  }

  expect(store.queueReady).toBe(true);
  expect(store.bookingWeek.ready).toBe(true);
  expect(store.calendarFailures).toEqual([]);
  expect(store.calendarBookings.map((b) => b.trangThai).sort()).toEqual([
    "CANCELLED", "COMPLETED", "CONFIRMED", "IN_PROGRESS", "PENDING",
  ]);
});

it("AC2 đọc hết trang khi trạng thái có 101 đơn và bỏ trùng theo maDon", async () => {
  const first100 = Array.from({ length: 100 }, (_, i) => booking(i + 1, "COMPLETED"));
  services.getWorkspace.mockImplementation(async (query) => {
    if (query.trangThai !== "COMPLETED") return page([]);
    if (query.trang === 1) return page(first100, 101, 1, 100);
    return page([booking(100, "COMPLETED"), booking(101, "COMPLETED")], 101, 2, 100);
  });

  const store = useWorkspaceStore();
  await store.loadBookingWeek("2026-12-27");

  expect(store.calendarBookings).toHaveLength(101);
  expect(new Set(store.calendarBookings.map((b) => b.maDon)).size).toBe(101);
  expect(store.bookingWeek.failures).toEqual([]);
});

it("đọc thiếu số lượng so với tongSo vẫn giữ phần đã có và báo thiếu", async () => {
  services.getWorkspace.mockImplementation(async (query) => {
    if (query.trangThai === "COMPLETED") return page([booking(1, "COMPLETED"), booking(2, "COMPLETED")], 3, 1, 100);
    return page([]);
  });

  const store = useWorkspaceStore();
  await store.loadBookingWeek("2026-12-27");

  expect(store.bookingWeek.bookings.map((b) => b.maDon)).toEqual([1, 2]);
  expect(store.bookingWeek.failures).toEqual(["COMPLETED"]);
  expect(store.calendarFailures).toEqual(["COMPLETED"]);
});

it("AC3 một trạng thái lỗi không chặn ba trạng thái còn lại", async () => {
  services.getWorkspace.mockImplementation(async (query) => {
    if (query.trangThai === "CONFIRMED") throw new Error("network");
    if (query.trangThai === "IN_PROGRESS") return page([booking(3, "IN_PROGRESS")]);
    if (query.trangThai === "COMPLETED") return page([booking(4, "COMPLETED")]);
    if (query.trangThai === "CANCELLED") return page([booking(5, "CANCELLED")]);
    return page([]);
  });

  const store = useWorkspaceStore();
  await store.loadBookingWeek("2026-12-27");

  expect(store.bookingWeek.bookings.map((b) => b.maDon).sort()).toEqual([3, 4, 5]);
  expect(store.calendarFailures).toEqual(["CONFIRMED"]);
});

it("tải lại cùng tuần bị lỗi thì giữ đơn cũ; đổi tuần bị lỗi thì xóa đơn cũ ngay", async () => {
  services.getWorkspace.mockImplementation(async (query) => {
    if (query.trangThai === "CONFIRMED") return page([booking(10, "CONFIRMED")]);
    return page([]);
  });

  const store = useWorkspaceStore();
  await store.loadBookingWeek("2026-12-27");
  expect(store.bookingWeek.bookings.map((b) => b.maDon)).toEqual([10]);

  services.getWorkspace.mockImplementation(async (query) => {
    if (query.trangThai === "CONFIRMED") throw new Error("timeout");
    return page([]);
  });
  await store.loadBookingWeek("2026-12-27");
  expect(store.bookingWeek.bookings.map((b) => b.maDon)).toEqual([10]);
  expect(store.bookingWeek.failures).toEqual(["CONFIRMED"]);

  const pendingNextWeek = deferred();
  services.getWorkspace.mockImplementation((query) => {
    if (query.trangThai === "CONFIRMED") return pendingNextWeek.promise;
    return Promise.resolve(page([]));
  });
  const nextLoad = store.loadBookingWeek("2027-01-03");
  expect(store.bookingWeek.start).toBe("2027-01-03");
  expect(store.bookingWeek.bookings).toEqual([]);
  pendingNextWeek.reject(new Error("timeout"));
  await nextLoad;
  expect(store.bookingWeek.bookings).toEqual([]);
  expect(store.bookingWeek.failures).toEqual(["CONFIRMED"]);
});

it("AC8 chuyển tuần nhanh chỉ giữ dữ liệu của tuần cuối", async () => {
  const weekA = deferred();
  services.getWorkspace.mockImplementation((query) => {
    if (query.tuNgay === "2026-12-27" && query.trangThai === "CONFIRMED") return weekA.promise;
    if (query.tuNgay === "2027-01-03" && query.trangThai === "CONFIRMED") {
      return Promise.resolve(page([booking(20, "CONFIRMED", { date: "2027-01-04" })]));
    }
    return Promise.resolve(page([]));
  });

  const store = useWorkspaceStore();
  const loadA = store.loadBookingWeek("2026-12-27");
  await store.loadBookingWeek("2027-01-03");
  weekA.resolve(page([booking(10, "CONFIRMED", { date: "2026-12-28" })]));
  await loadA;

  expect(store.bookingWeek.start).toBe("2027-01-03");
  expect(store.bookingWeek.bookings.map((b) => b.maDon)).toEqual([20]);
});

it("đổi tài khoản khi đang đọc thì xóa sạch và bỏ kết quả về muộn", async () => {
  const auth = useAuthStore();
  auth.user = { maNhanVien: 1, vaiTro: "STAFF", quyen: ["BOOKING_APPROVE"] };
  const store = useWorkspaceStore();

  const lateQueue = deferred();
  const lateWeek = deferred();
  services.getWorkspace.mockImplementation((query) => {
    if (query.trangThai === "PENDING") return lateQueue.promise;
    if (query.trangThai === "CONFIRMED") return lateWeek.promise;
    return Promise.resolve(page([]));
  });

  const q = store.loadBookingQueue();
  const w = store.loadBookingWeek("2026-12-27");
  auth.user = { maNhanVien: 2, vaiTro: "STAFF", quyen: ["BOOKING_APPROVE"] };

  lateQueue.resolve(page([booking(1, "PENDING")]));
  lateWeek.resolve(page([booking(2, "CONFIRMED")]));
  await Promise.all([q, w]);

  expect(store.bookingQueue).toEqual([]);
  expect(store.pendingBookings).toEqual([]);
  expect(store.queueReady).toBe(false);
  expect(store.queueFailed).toBe(false);
  expect(store.bookingWeek).toEqual({ start: "", bookings: [], failures: [], ready: false });
});

it("403 xóa sạch state lịch và chặn các lần đọc song song còn lại ghi vào", async () => {
  const store = useWorkspaceStore();
  services.getWorkspace.mockResolvedValue(page([booking(1, "PENDING")]));
  await store.loadBookingQueue();
  expect(store.bookingQueue).toHaveLength(1);

  const slowConfirmed = deferred();
  services.getWorkspace.mockImplementation((query) => {
    if (query.trangThai === "IN_PROGRESS") return Promise.reject({ errorCode: "FORBIDDEN" });
    if (query.trangThai === "CONFIRMED") return slowConfirmed.promise;
    return Promise.resolve(page([]));
  });

  const load = store.loadBookingWeek("2026-12-27");
  await Promise.resolve();
  slowConfirmed.resolve(page([booking(2, "CONFIRMED")]));
  await load;

  expect(store.bookingQueue).toEqual([]);
  expect(store.bookingWeek).toEqual({ start: "", bookings: [], failures: [], ready: false });
  expect(store.calendarFailures).toEqual(["PENDING", "CONFIRMED", "IN_PROGRESS", "COMPLETED", "CANCELLED"]);
});

it("hai lần đọc cùng thấy một đơn thì bỏ khỏi hàng chờ và chỉ giữ bản đi xa hơn", async () => {
  services.getWorkspace.mockImplementation(async (query) => {
    if (query.trangThai === "PENDING") return page([booking(7, "PENDING")]);
    if (query.trangThai === "CONFIRMED") return page([booking(7, "CONFIRMED")]);
    return page([]);
  });

  const store = useWorkspaceStore();
  await Promise.all([store.loadBookingQueue(), store.loadBookingWeek("2026-12-27")]);

  expect(store.pendingBookings).toEqual([]);
  expect(store.calendarBookings).toHaveLength(1);
  expect(store.calendarBookings[0]).toMatchObject({ maDon: 7, trangThai: "CONFIRMED" });
});

it("đơn lọt giữa hai lần đọc hiện lại khi tải lại (giới hạn spec 5.1)", async () => {
  services.getWorkspace.mockResolvedValue(page([]));
  const store = useWorkspaceStore();
  await Promise.all([store.loadBookingQueue(), store.loadBookingWeek("2026-12-27")]);
  expect(store.calendarBookings).toEqual([]);

  services.getWorkspace.mockImplementation(async (query) => {
    if (query.trangThai === "CONFIRMED") return page([booking(8, "CONFIRMED")]);
    return page([]);
  });
  await Promise.all([store.loadBookingQueue(), store.loadBookingWeek("2026-12-27")]);
  expect(store.calendarBookings.map((b) => b.maDon)).toEqual([8]);
});

it("settleBooking cập nhật ngay không gọi API, ghép thông tin bé và loại đơn ngoài tuần", async () => {
  services.getWorkspace.mockImplementation(async (query) => {
    if (query.trangThai === "PENDING") {
      return page([
        booking(11, "PENDING", { date: "2026-12-28" }),
        booking(12, "PENDING", { date: "2027-01-10" }),
      ]);
    }
    return page([]);
  });

  const store = useWorkspaceStore();
  await Promise.all([store.loadBookingQueue(), store.loadBookingWeek("2026-12-27")]);
  services.getWorkspace.mockClear();

  store.settleBooking({
    ...booking(11, "CONFIRMED", { date: "2026-12-28" }),
    thuCung: [{ maChiTietDon: 110, tenThuCung: "Bông", trangThai: "NOT_ARRIVED" }],
  });

  expect(services.getWorkspace).not.toHaveBeenCalled();
  expect(store.pendingBookings.map((b) => b.maDon)).toEqual([12]);
  const updated = store.calendarBookings.find((b) => b.maDon === 11);
  expect(updated?.trangThai).toBe("CONFIRMED");
  expect(updated?.thuCung[0]).toMatchObject({ loaiPet: "CHO", sizeDuKien: "M" });

  store.settleBooking(booking(12, "CONFIRMED", { date: "2027-01-10" }));
  expect(store.pendingBookings).toEqual([]);
  expect(store.calendarBookings.find((b) => b.maDon === 12)).toBeUndefined();
});
