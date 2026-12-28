// @vitest-environment jsdom
import { mount } from "@vue/test-utils";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import StayCalendar from "@/components/booking/StayCalendar.vue";
import { addDays } from "@/utils/dates";
import { stayDays } from "../fixtures/stayBooking";

const TODAY = "2035-01-01", LAST = addDays(TODAY, 90);
const daysOf = (options) => new Map(stayDays({ tuNgay: TODAY, denNgay: LAST }, options).map((day) => [day.ngay, day]));
function mountCalendar({ days = {}, ...props } = {}) {
  const map = daysOf(days);
  return mount(StayCalendar, { props: { hotel: true, picking: "from", from: "", to: "", today: TODAY, lastDay: LAST, dayFor: (ngay) => map.get(ngay), ...props } });
}
const day = (wrapper, ngay) => wrapper.get(`[data-testid="day-${ngay}"]`);
const isOff = (wrapper, ngay) => day(wrapper, ngay).attributes("disabled") !== undefined;

describe("StayCalendar", () => {
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ["Date"] });
    vi.setSystemTime(new Date("2035-01-01T01:00:00Z")); // 08:00 Asia/Ho_Chi_Minh
  });
  afterEach(() => vi.useRealTimers());

  it("shows two months and says what to pick next", async () => {
    const wrapper = mountCalendar();
    expect(wrapper.findAll("h3").map((h) => h.text())).toEqual(["Tháng 1, 2035", "Tháng 2, 2035"]);
    expect(wrapper.text()).toContain("Chọn ngày nhận bé");
    await wrapper.setProps({ picking: "to", from: "2035-01-02" });
    expect(wrapper.get('[aria-live="polite"]').text()).toBe("Nhận 02/01. Giờ chọn ngày trả bé");
    await wrapper.setProps({ hotel: false, picking: "from" });
    expect(wrapper.text()).toContain("Chọn ngày mang bé đến");
    await day(wrapper, "2035-01-03").trigger("click");
    expect(wrapper.emitted("pick")).toEqual([["2035-01-03"]]);
  });

  it("moves between the months the service covers", async () => {
    const wrapper = mountCalendar();
    expect(wrapper.get('[data-testid="calendar-prev-month"]').attributes("disabled")).toBeDefined();
    const next = wrapper.get('[data-testid="calendar-next-month"]');
    for (let i = 0; i < 3; i++) await next.trigger("click");
    expect(wrapper.get("h3").text()).toBe("Tháng 4, 2035");
    expect(next.attributes("disabled")).toBeDefined();
    expect(isOff(wrapper, "2035-04-01")).toBe(false);
    expect(isOff(wrapper, "2035-04-02")).toBe(true); // past today + 90
  });

  it("labels holidays, sold-out days and the last rooms in words", () => {
    const wrapper = mountCalendar({ days: { closed: ["2035-01-04"], rooms: { "2035-01-05": 0, "2035-01-06": 2 } } });
    expect(day(wrapper, "2035-01-04").text()).toContain("Nghỉ");
    expect(day(wrapper, "2035-01-05").text()).toContain("Hết");
    expect(day(wrapper, "2035-01-06").text()).toContain("Còn 2");
    expect(day(wrapper, "2035-01-07").text()).toBe("7");
    expect(day(wrapper, "2035-01-07").attributes("aria-label")).toBe("CN 07/01, còn 3 phòng");
    expect([isOff(wrapper, "2035-01-04"), isOff(wrapper, "2035-01-05"), isOff(wrapper, "2035-01-06")]).toEqual([true, true, false]);
  });

  it("lets the return day follow a holiday but not a sold-out night", () => {
    const wrapper = mountCalendar({ picking: "to", from: "2035-01-03", days: { closed: ["2035-01-04"], rooms: { "2035-01-06": 0 } } });
    expect(isOff(wrapper, "2035-01-03")).toBe(false); // same day
    expect(isOff(wrapper, "2035-01-04")).toBe(true); // closed for returns, fine inside the stay
    expect(isOff(wrapper, "2035-01-05")).toBe(false);
    expect(isOff(wrapper, "2035-01-06")).toBe(false); // leaves before the sold-out night
    expect(isOff(wrapper, "2035-01-07")).toBe(true);
  });

  it("marks the whole stay", () => {
    const wrapper = mountCalendar({ from: "2035-01-02", to: "2035-01-05" });
    expect(day(wrapper, "2035-01-02").attributes("aria-pressed")).toBe("true");
    expect(day(wrapper, "2035-01-02").attributes("aria-label")).toContain("ngày nhận");
    expect(day(wrapper, "2035-01-05").attributes("aria-label")).toContain("ngày trả");
    expect(wrapper.findAll(".rng").map((d) => d.attributes("data-testid"))).toEqual(["day-2035-01-03", "day-2035-01-04"]);
  });

  it("counts Spa places instead of rooms for a Spa-only booking", () => {
    const wrapper = mountCalendar({
      hotel: false,
      days: { rooms: { "2035-01-02": 0 }, shifts: { "2035-01-03-1": { slotConLai: 0 }, "2035-01-03-2": { phutConLai: 0 } } },
    });
    expect(isOff(wrapper, "2035-01-02")).toBe(false);
    expect(isOff(wrapper, "2035-01-03")).toBe(true);
    expect(day(wrapper, "2035-01-03").text()).toContain("Hết");
  });

  it("closes a day whose shifts are over", () => {
    vi.setSystemTime(new Date("2035-01-01T10:30:00Z")); // 17:30, both shifts have ended
    const wrapper = mountCalendar();
    expect(isOff(wrapper, "2035-01-01")).toBe(true);
    expect(day(wrapper, "2035-01-01").attributes("aria-label")).toContain("hết ca nhận");
  });

  it("says when the days are loading and offers a retry when they fail", async () => {
    const wrapper = mountCalendar({ dayFor: () => undefined, loading: true });
    expect(wrapper.get('[role="status"]').text()).toBe("Đang tải lịch…");
    expect(isOff(wrapper, "2035-01-02")).toBe(true);
    await wrapper.setProps({ loading: false, error: "Mất kết nối." });
    expect(wrapper.get('[role="alert"]').text()).toContain("Mất kết nối.");
    await wrapper.get('[data-testid="calendar-retry"]').trigger("click");
    expect(wrapper.emitted("retry")).toHaveLength(1);
  });
});
