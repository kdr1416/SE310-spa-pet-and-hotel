// @vitest-environment jsdom
import { mount } from "@vue/test-utils";
import { expect, it } from "vitest";
import BookingCalendar from "@/components/booking/BookingCalendar.vue";

const shifts = [
  { tenCa: "Ca sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00" },
  { tenCa: "Ca chiều", gioBatDau: "13:30:00", gioKetThuc: "17:30:00" },
];

const booking = (maDon, trangThai = "CONFIRMED", more = {}) => ({
  maDon,
  trackingCode: `CODE${maDon}`,
  trangThai,
  date: "2026-12-27",
  endDate: "2026-12-27",
  thoiGianBatDau: "2026-12-27T01:00:00Z", // 08:00 VN
  tongTamTinh: 250000,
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

const baseProps = (overrides = {}) => ({
  bookings: [],
  failures: [],
  shifts,
  weekStart: "2026-12-27",
  day: "2026-12-27",
  today: "2026-12-27",
  mode: "day",
  filter: "ALL",
  search: "",
  selectedId: null,
  loading: false,
  ...overrides,
});

it("AC1 hiện đủ 5 trạng thái khi chọn Tất cả và mỗi thẻ có chữ trạng thái", () => {
  const rows = [
    booking(1, "PENDING"),
    booking(2, "CONFIRMED"),
    booking(3, "IN_PROGRESS"),
    booking(4, "COMPLETED"),
    booking(5, "CANCELLED"),
  ];
  const wrapper = mount(BookingCalendar, { props: baseProps({ bookings: rows }) });

  for (const [id, label] of [
    [1, "Chờ duyệt"],
    [2, "Đã xác nhận"],
    [3, "Đang thực hiện"],
    [4, "Hoàn thành"],
    [5, "Đã hủy"],
  ]) {
    const card = wrapper.get(`[data-testid="open-${id}"]`);
    expect(card.text()).toContain(label);
  }
});

it("AC3 trạng thái lỗi hiện thông báo thiếu, số là –, ngày không có đơn ghi – thay vì trống", () => {
  const wrapper = mount(BookingCalendar, {
    props: baseProps({
      bookings: [booking(1, "PENDING", { date: "2026-12-27" })],
      failures: ["CONFIRMED"],
    }),
  });

  expect(wrapper.get('[data-testid="calendar-missing"]').text()).toContain(
    "Chưa tải được đơn Đã xác nhận. Số đơn đang thiếu.",
  );
  expect(wrapper.get('[data-testid="state-CONFIRMED"]').text()).toContain("–");
  expect(wrapper.get('[data-testid="state-CONFIRMED"]').text()).not.toContain("0");
  expect(wrapper.get('[data-testid="day-2026-12-28"]').text()).toContain("–");
  expect(wrapper.get('[data-testid="day-2026-12-28"]').text()).not.toContain("trống");
});

it("tất cả 5 trạng thái lỗi và không có đơn thì báo lỗi, không hiện Chưa có đơn", () => {
  const wrapper = mount(BookingCalendar, {
    props: baseProps({
      bookings: [],
      failures: ["PENDING", "CONFIRMED", "IN_PROGRESS", "COMPLETED", "CANCELLED"],
    }),
  });

  expect(wrapper.get('[role="alert"]').text()).toContain("Không tải được");
  expect(wrapper.text()).not.toContain("Chưa có đơn");
});

it("nút Tải lại luôn có cả khi không lỗi và phát reload khi bấm", async () => {
  const wrapper = mount(BookingCalendar, { props: baseProps({ bookings: [booking(1)] }) });
  const btn = wrapper.get('[data-testid="calendar-reload"]');
  await btn.trigger("click");
  expect(wrapper.emitted("reload")).toHaveLength(1);
});

it("AC9 tìm không khớp ngày đang chọn thì gợi ý chuyển ngày; cả 7 ngày không khớp thì hiện Bỏ lọc", async () => {
  const rows = [
    booking(1, "CONFIRMED", { date: "2026-12-29", khachHang: { tenKhachHang: "Trần Lan", soDienThoai: "0901" } }),
    booking(2, "PENDING", { date: "2026-12-29", khachHang: { tenKhachHang: "Trần Minh", soDienThoai: "0902" } }),
  ];
  const wrapper = mount(BookingCalendar, {
    props: baseProps({ bookings: rows, search: "tran", day: "2026-12-27" }),
  });

  expect(wrapper.text()).toContain("Không có đơn khớp vào Chủ nhật 27/12");
  const jump = wrapper.get('[data-testid="calendar-jump"]');
  expect(jump.text()).toBe("Xem Thứ ba 29/12, có 2 đơn khớp");
  await jump.trigger("click");
  expect(wrapper.emitted("update:day")?.[0]).toEqual(["2026-12-29"]);

  await wrapper.setProps({ search: "khongtontai" });
  expect(wrapper.text()).toContain("Không có đơn khớp trong 7 ngày này");
  const clearBtn = wrapper.get('[data-testid="calendar-clear"]');
  await clearBtn.trigger("click");
  expect(wrapper.emitted("clear")).toHaveLength(1);
});

it("số trên ngày đổi theo ô tìm nhưng số trên nút trạng thái giữ theo cả 7 ngày; ngày có chờ duyệt ghi N chờ", () => {
  const rows = [
    booking(1, "PENDING", { date: "2026-12-27", khachHang: { tenKhachHang: "Trần Lan", soDienThoai: "0901" } }),
    booking(2, "CONFIRMED", { date: "2026-12-28", khachHang: { tenKhachHang: "Lê Minh", soDienThoai: "0902" } }),
  ];
  const wrapper = mount(BookingCalendar, {
    props: baseProps({ bookings: rows, search: "tran" }),
  });

  expect(wrapper.get('[data-testid="day-2026-12-27"]').text()).toContain("1 đơn");
  expect(wrapper.get('[data-testid="day-2026-12-27"]').text()).toContain("1 chờ");
  expect(wrapper.get('[data-testid="day-2026-12-28"]').text()).toContain("trống");
  expect(wrapper.get('[data-testid="state-CONFIRMED"]').text()).toContain("1");
  expect(wrapper.get('[data-testid="state-PENDING"]').text()).toContain("1");
});

it("thẻ hiện đúng loài/size/dịch vụ, lưu trú đến ngày trả và không cắt tên bé dài 60 ký tự", () => {
  const longName = "Bé Cún Siêu Đáng Yêu Tên Rất Dài Sáu Mươi Ký Tự Đầy Đủ 12345";
  const rows = [
    booking(1, "CONFIRMED", {
      thuCung: [
        {
          maChiTietDon: 11,
          tenThuCung: "Bông",
          loaiPet: "CHO",
          sizeDuKien: "M",
          trangThai: "NOT_ARRIVED",
          dichVu: [{ tenDichVu: "Tắm & sấy", trangThai: "CHO_THUC_HIEN" }],
        },
        {
          maChiTietDon: 12,
          tenThuCung: longName,
          loaiPet: "MEO",
          sizeDuKien: "S",
          maLoaiPhong: 2,
          trangThai: "NOT_ARRIVED",
          dichVu: [],
        },
      ],
      endDate: "2026-12-30",
    }),
  ];
  const wrapper = mount(BookingCalendar, { props: baseProps({ bookings: rows }) });
  const text = wrapper.get('[data-testid="open-1"]').text();

  expect(text).toContain("Bông, chó, size M dự kiến: Tắm & sấy");
  expect(text).toContain(`${longName}, mèo, size S dự kiến: Lưu trú đến 30/12`);
});

it("bảng 7 ngày có hàng là ca, cột là ngày và mở được đơn ở ngày khác", async () => {
  const otherDayOrder = booking(9, "CONFIRMED", {
    date: "2026-12-29",
    thoiGianBatDau: "2026-12-29T06:30:00Z", // 13:30 VN
  });
  const wrapper = mount(BookingCalendar, {
    props: baseProps({ bookings: [otherDayOrder], mode: "week" }),
  });

  const table = wrapper.get("table");
  expect(table.text()).toContain("Ca sáng");
  expect(table.text()).toContain("Ca chiều");
  expect(table.text()).toContain("29/12");

  await table.get('[data-testid="open-9"]').trigger("click");
  expect(wrapper.emitted("open")?.[0]?.[0]).toMatchObject({ maDon: 9 });
});

it("a11y ngày và nút lọc đang chọn có aria-pressed=true, nút Hôm nay hiện khi hôm nay ngoài tuần", async () => {
  const wrapper = mount(BookingCalendar, {
    props: baseProps({ weekStart: "2027-01-03", day: "2027-01-04", today: "2026-12-27", filter: "PENDING" }),
  });

  expect(wrapper.get('[data-testid="day-2027-01-04"]').attributes("aria-pressed")).toBe("true");
  expect(wrapper.get('[data-testid="day-2027-01-03"]').attributes("aria-pressed")).toBe("false");
  expect(wrapper.get('[data-testid="state-PENDING"]').attributes("aria-pressed")).toBe("true");
  expect(wrapper.get('[data-testid="state-ALL"]').attributes("aria-pressed")).toBe("false");

  const goToday = wrapper.get('[data-testid="go-today"]');
  await goToday.trigger("click");
  expect(wrapper.emitted("go-today")).toHaveLength(1);
});

it("AC8 cho phép bấm chuyển tuần nhanh và Hôm nay ngay cả khi đang tải", async () => {
  const wrapper = mount(BookingCalendar, {
    props: baseProps({ weekStart: "2027-01-03", day: "2027-01-03", today: "2026-12-27", loading: true }),
  });

  await wrapper.get('[data-testid="week-prev"]').trigger("click");
  await wrapper.get('[data-testid="week-next"]').trigger("click");
  await wrapper.get('[data-testid="go-today"]').trigger("click");

  expect(wrapper.emitted("move-week")).toEqual([[-7], [7]]);
  expect(wrapper.emitted("go-today")).toHaveLength(1);
});
