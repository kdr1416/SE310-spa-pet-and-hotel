// @vitest-environment jsdom
import { flushPromises, mount } from "@vue/test-utils";
import { afterEach, beforeEach, expect, it, vi } from "vitest";

const bookingApi = vi.hoisted(() => ({ reviewBooking: vi.fn() }));
vi.mock("@/services/api/bookingService", () => ({ bookingService: bookingApi }));

import BookingApprovalQueue from "@/components/booking/BookingApprovalQueue.vue";

const shifts = [
  { tenCa: "Ca sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00" },
  { tenCa: "Ca chiều", gioBatDau: "13:30:00", gioKetThuc: "17:30:00" },
];

const order = (maDon, more = {}) => ({
  maDon,
  trackingCode: `TRK${maDon}`,
  trangThai: "PENDING",
  date: "2026-12-28",
  thoiGianBatDau: "2026-12-28T01:00:00Z", // 08:00 VN
  khachHang: { tenKhachHang: `Khách ${maDon}`, soDienThoai: "0901234567" },
  thuCung: [
    {
      maChiTietDon: maDon * 10,
      tenThuCung: `Bé ${maDon}`,
      loaiPet: "CHO",
      sizeDuKien: "M",
      dichVu: [{ tenDichVu: "Tắm & sấy", trangThai: "CHO_THUC_HIEN" }],
    },
  ],
  ...more,
});

function deferred() {
  let resolve, reject;
  const promise = new Promise((res, rej) => { resolve = res; reject = rej; });
  return { promise, resolve, reject };
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime(new Date("2026-12-27T02:00:00Z"));
});

afterEach(() => {
  vi.useRealTimers();
});

it("AC6 xác nhận hai đơn liên tiếp không mở chi tiết, khác requestId, báo status và chuyển focus sang đơn kế tiếp", async () => {
  const list = [
    order(1, { thoiGianBatDau: "2026-12-28T01:00:00Z" }),
    order(2, { thoiGianBatDau: "2026-12-28T06:30:00Z" }),
    order(3, { thoiGianBatDau: "2026-12-29T01:00:00Z" }),
  ];
  bookingApi.reviewBooking.mockImplementation(async ({ bookingId }) => ({
    success: true,
    data: { ...list.find((b) => b.maDon === bookingId), trangThai: "CONFIRMED" },
  }));

  const wrapper = mount(BookingApprovalQueue, {
    attachTo: document.body,
    props: { bookings: list, shifts, failed: false },
  });

  await wrapper.get('[data-testid="queue-confirm-1"]').trigger("click");
  await flushPromises();
  expect(wrapper.emitted("open")).toBeUndefined();
  expect(wrapper.emitted("confirmed")?.[0]?.[0]).toMatchObject({ maDon: 1, trangThai: "CONFIRMED" });
  expect(wrapper.get('[data-testid="queue-status"]').text()).toContain("Đã xác nhận đơn TRK1");

  await wrapper.setProps({ bookings: list.slice(1) });
  await flushPromises();
  expect(document.activeElement).toBe(wrapper.get('[data-testid="queue-confirm-2"]').element);

  await wrapper.get('[data-testid="queue-confirm-2"]').trigger("click");
  await flushPromises();
  expect(wrapper.get('[data-testid="queue-status"]').text()).toContain("Đã xác nhận đơn TRK2");
  await wrapper.setProps({ bookings: list.slice(2) });
  await flushPromises();
  expect(document.activeElement).toBe(wrapper.get('[data-testid="queue-confirm-3"]').element);

  expect(bookingApi.reviewBooking).toHaveBeenCalledTimes(2);
  const req1 = bookingApi.reviewBooking.mock.calls[0][0].requestId;
  const req2 = bookingApi.reviewBooking.mock.calls[1][0].requestId;
  expect(req1).toBeTruthy();
  expect(req2).toBeTruthy();
  expect(req1).not.toBe(req2);
  wrapper.unmount();
});

it("đơn chờ đủ cọc không có nút Xác nhận nhanh nhưng vẫn có Xem chi tiết", async () => {
  const wrapper = mount(BookingApprovalQueue, {
    props: {
      bookings: [order(10, { tienCoc: { trangThaiYeuCau: "CHO_THU", soTienYeuCau: 100000 } })],
      shifts,
      failed: false,
    },
  });

  const item = wrapper.get('[data-testid="queue-item-10"]');
  expect(item.text()).toContain("Chờ đủ cọc");
  expect(item.find('[data-testid="queue-confirm-10"]').exists()).toBe(false);
  await item.get('[data-testid="queue-open-10"]').trigger("click");
  expect(wrapper.emitted("open")?.[0]?.[0]).toMatchObject({ maDon: 10 });
  wrapper.unmount();
});

it("đang gửi khóa các nút khác và bấm hai lần chỉ gửi một lần", async () => {
  const pending = deferred();
  bookingApi.reviewBooking.mockReturnValue(pending.promise);

  const wrapper = mount(BookingApprovalQueue, {
    props: { bookings: [order(1), order(2)], shifts, failed: false },
  });

  await wrapper.get('[data-testid="queue-confirm-1"]').trigger("click");
  await wrapper.get('[data-testid="queue-confirm-1"]').trigger("click");
  expect(bookingApi.reviewBooking).toHaveBeenCalledTimes(1);
  expect(wrapper.get('[data-testid="queue-confirm-2"]').attributes("disabled")).toBeDefined();
  expect(wrapper.get('[data-testid="queue-open-2"]').attributes("disabled")).toBeDefined();
  expect(wrapper.vm.locked).toBe(true);

  pending.resolve({ success: true, data: { ...order(1), trangThai: "CONFIRMED" } });
  await flushPromises();
  expect(wrapper.vm.locked).toBe(false);
  wrapper.unmount();
});

it("chưa rõ kết quả giữ đơn kể cả sau khi bookings mới mất đơn đó, thử lại dùng cùng requestId và mở khóa khi xong", async () => {
  bookingApi.reviewBooking
    .mockRejectedValueOnce({ errorCode: "TEMPORARY_FAILURE", message: "Mất kết nối mạng" })
    .mockResolvedValueOnce({ success: true, data: { ...order(1), trangThai: "CONFIRMED" } });

  const wrapper = mount(BookingApprovalQueue, {
    props: { bookings: [order(1), order(2)], shifts, failed: false },
  });

  await wrapper.get('[data-testid="queue-confirm-1"]').trigger("click");
  await flushPromises();

  const firstReqId = bookingApi.reviewBooking.mock.calls[0][0].requestId;
  expect(wrapper.get('[data-testid="queue-confirm-1"]').text()).toContain("Thử lại xác nhận đơn");
  expect(wrapper.get('[data-testid="queue-confirm-2"]').attributes("disabled")).toBeDefined();
  expect(wrapper.vm.locked).toBe(true);

  // Tải lại mà bookings mới không còn đơn 1 (trống hẳn) -> vẫn vẽ đơn 1 để thử lại, không hiện câu hết đơn
  await wrapper.setProps({ bookings: [] });
  await flushPromises();
  expect(wrapper.find('[data-testid="queue-item-1"]').exists()).toBe(true);
  expect(wrapper.get('[data-testid="queue-confirm-1"]').text()).toContain("Thử lại xác nhận đơn");
  expect(wrapper.text()).not.toContain("Không còn đơn chờ duyệt.");

  await wrapper.get('[data-testid="queue-confirm-1"]').trigger("click");
  await flushPromises();
  expect(bookingApi.reviewBooking).toHaveBeenCalledTimes(2);
  expect(bookingApi.reviewBooking.mock.calls[1][0].requestId).toBe(firstReqId);
  expect(wrapper.vm.locked).toBe(false);
  expect(wrapper.find('[data-testid="queue-item-1"]').exists()).toBe(false);
  expect(wrapper.text()).toContain("Không còn đơn chờ duyệt.");
  wrapper.unmount();
});

it("người khác đã duyệt trả INVALID_TRANSITION hiện thông báo máy chủ trong role=alert, mở khóa và phát stale", async () => {
  bookingApi.reviewBooking.mockRejectedValueOnce({
    errorCode: "INVALID_TRANSITION",
    message: "Đơn đã được nhân viên khác xử lý.",
  });

  const wrapper = mount(BookingApprovalQueue, {
    props: { bookings: [order(5)], shifts, failed: false },
  });

  await wrapper.get('[data-testid="queue-confirm-5"]').trigger("click");
  await flushPromises();

  expect(wrapper.get('[role="alert"]').text()).toContain("Đơn đã được nhân viên khác xử lý.");
  expect(wrapper.emitted("stale")).toHaveLength(1);
  expect(wrapper.vm.locked).toBe(false);
  wrapper.unmount();
});

it("hiển thị Đã qua giờ hẹn, câu hết đơn và trạng thái failed không hiện câu hết đơn", async () => {
  const pastOrder = order(7, { date: "2026-12-26", thoiGianBatDau: "2026-12-26T01:00:00Z" });
  const wrapper = mount(BookingApprovalQueue, {
    props: { bookings: [pastOrder], shifts, failed: false },
  });
  expect(wrapper.get('[data-testid="queue-item-7"]').text()).toContain("Đã qua giờ hẹn");

  await wrapper.setProps({ bookings: [], failed: false });
  expect(wrapper.text()).toContain("Không còn đơn chờ duyệt.");

  await wrapper.setProps({ bookings: [], failed: true });
  expect(wrapper.get('[role="alert"]').text()).toContain("Chưa tải được");
  expect(wrapper.text()).not.toContain("Không còn đơn chờ duyệt.");
  await wrapper.get('[data-testid="queue-reload"]').trigger("click");
  expect(wrapper.emitted("reload")).toHaveLength(1);
  wrapper.unmount();
});
