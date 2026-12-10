// @vitest-environment jsdom
import { mount } from "@vue/test-utils";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import BookingSlotPicker from "@/components/booking/BookingSlotPicker.vue";

const openShift = {
  maCa: 1,
  maKhungGio: 701,
  tenCa: "Sáng",
  gioBatDau: "08:00:00",
  gioKetThuc: "12:00:00",
  moNhanKhach: true,
};

const closedShift = {
  maCa: 2,
  maKhungGio: null,
  tenCa: "Chiều",
  gioBatDau: "13:00:00",
  gioKetThuc: "17:00:00",
  moNhanKhach: false,
};

describe("BookingSlotPicker", () => {
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ["Date"] });
    vi.setSystemTime(new Date("2035-01-01T01:00:00Z")); // 08:00 Asia/Ho_Chi_Minh
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it("renders shift chips per day and selects date+shift in one click", async () => {
    const rows = [
      { ngay: "2035-01-01", label: "Hôm nay 01/01", status: "ready", shifts: [openShift], open: true },
      { ngay: "2035-01-02", label: "Ngày mai 02/01", status: "ready", shifts: [openShift], open: true },
    ];
    const wrapper = mount(BookingSlotPicker, {
      props: { rows, modelValue: null, today: "2035-01-01", lastDay: "2035-04-01" },
    });

    await wrapper.get('[data-testid="slot-2035-01-02-1"]').trigger("click");
    expect(wrapper.emitted("update:modelValue")?.[0]).toEqual([{ ngay: "2035-01-02", maCa: 1 }]);

    await wrapper.setProps({ modelValue: { ngay: "2035-01-02", maCa: 1 } });
    expect(wrapper.get('[data-testid="slot-2035-01-02-1"]').attributes("aria-pressed")).toBe("true");
  });

  it("collapses closed days", () => {
    const rows = [
      { ngay: "2035-01-03", label: "T4 03/01", status: "ready", shifts: [closedShift], open: false },
    ];
    const wrapper = mount(BookingSlotPicker, {
      props: { rows, modelValue: null, today: "2035-01-01", lastDay: "2035-04-01" },
    });

    expect(wrapper.text()).toContain("Nghỉ nhận khách");
    expect(wrapper.find('[data-testid^="slot-2035-01-03-"]').exists()).toBe(false);
  });

  it("disables non-bookable chip with a text reason", () => {
    vi.setSystemTime(new Date("2035-01-01T05:30:00Z")); // 12:30 VN (Sáng hết giờ)
    const afternoonOpen = {
      maCa: 3,
      maKhungGio: 703,
      tenCa: "Tối",
      gioBatDau: "17:00:00",
      gioKetThuc: "20:00:00",
      moNhanKhach: true,
    };
    const rows = [
      {
        ngay: "2035-01-01",
        label: "Hôm nay 01/01",
        status: "ready",
        shifts: [openShift, closedShift, afternoonOpen],
        open: true,
      },
    ];
    const wrapper = mount(BookingSlotPicker, {
      props: { rows, modelValue: null, today: "2035-01-01", lastDay: "2035-04-01" },
    });

    const pastChip = wrapper.get('[data-testid="slot-2035-01-01-1"]');
    expect(pastChip.attributes("disabled")).toBeDefined();
    expect(pastChip.text()).toContain("hết giờ");

    const closedChip = wrapper.get('[data-testid="slot-2035-01-01-2"]');
    expect(closedChip.attributes("disabled")).toBeDefined();
    expect(closedChip.text()).toContain("đóng");
  });

  it("other day input emits add-day", async () => {
    const wrapper = mount(BookingSlotPicker, {
      props: { rows: [], modelValue: null, today: "2035-01-01", lastDay: "2035-04-01" },
    });

    await wrapper.get('[data-testid="slot-other-day"]').trigger("click");
    const dateInput = wrapper.get('[data-testid="date"]');
    expect(dateInput.attributes("min")).toBe("2035-01-01");
    expect(dateInput.attributes("max")).toBe("2035-04-01");

    await dateInput.setValue("2035-02-10");
    expect(wrapper.emitted("add-day")?.[0]).toEqual(["2035-02-10"]);
  });

  it("loading row keeps fixed height", () => {
    const rows = [
      { ngay: "2035-01-01", label: "Hôm nay 01/01", status: "loading", shifts: [], open: false },
    ];
    const wrapper = mount(BookingSlotPicker, {
      props: { rows, modelValue: null, today: "2035-01-01", lastDay: "2035-04-01" },
    });

    const group = wrapper.get('[role="group"]');
    expect(group.classes()).toContain("min-h-[52px]");
    expect(group.attributes("aria-busy")).toBe("true");
  });

  it("error row offers retry", async () => {
    const rows = [
      { ngay: "2035-01-03", label: "T4 03/01", status: "error", shifts: [], open: false, error: "Lỗi mạng" },
    ];
    const wrapper = mount(BookingSlotPicker, {
      props: { rows, modelValue: null, today: "2035-01-01", lastDay: "2035-04-01" },
    });

    await wrapper.get('[data-testid="slot-retry-2035-01-03"]').trigger("click");
    expect(wrapper.emitted("retry")?.[0]).toEqual(["2035-01-03"]);
  });

  it("marks first open day without preselecting", () => {
    const rows = [
      { ngay: "2035-01-01", label: "Hôm nay 01/01", status: "ready", shifts: [closedShift], open: false },
      { ngay: "2035-01-02", label: "Ngày mai 02/01", status: "ready", shifts: [openShift], open: true },
      { ngay: "2035-01-03", label: "T4 03/01", status: "ready", shifts: [openShift], open: true },
    ];
    const wrapper = mount(BookingSlotPicker, {
      props: { rows, modelValue: null, today: "2035-01-01", lastDay: "2035-04-01" },
    });

    const groups = wrapper.findAll('[role="group"]');
    expect(groups[0].attributes("data-first-open")).toBeUndefined();
    expect(groups[1].attributes("data-first-open")).toBe("true");
    expect(groups[2].attributes("data-first-open")).toBeUndefined();
    expect(wrapper.find('[aria-pressed="true"]').exists()).toBe(false);
    expect(wrapper.emitted("update:modelValue")).toBeUndefined();
  });
});
