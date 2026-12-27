// @vitest-environment jsdom
import { mount } from "@vue/test-utils";
import { expect, it } from "vitest";
import StaffShiftGrid from "@/components/schedule/StaffShiftGrid.vue";

const day = "2027-01-04";
const shift = { maCa: 1, tenCa: "Ca Sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00" };
const reg = { ngay: day, maCa: 1, maDangKy: 10, trangThai: "PENDING" };
function grid(kind, extra = {}) {
  const cell = { kind, label: kind === "REGISTER" ? "+ Đăng ký" : kind, reg };
  return mount(StaffShiftGrid, { props: {
    mode: "week", days: [day], shifts: [shift], cells: { [day]: { 1: cell } },
    regs: [reg], today: day, locked: false, sendingKey: "", ...extra,
  } });
}
const selector = '[data-testid="cell-2027-01-04-1"]';

it("AC6 registers directly with a named button and table headers", async () => {
  const wrapper = grid("REGISTER");
  expect(wrapper.get("th[scope=col]").exists()).toBe(true);
  expect(wrapper.get("th[scope=row]").text()).toContain("08:00–12:00");
  const button = wrapper.get("button" + selector);
  expect(button.attributes("aria-label")).toBe("Đăng ký ca sáng thứ Hai 04/01");
  await button.trigger("click");
  expect(wrapper.emitted("register")).toEqual([[day, 1]]);
});

it.each([["PENDING", "withdraw"], ["REJECTED", "explain"]])("AC13 %s emits only %s", async (kind, event) => {
  const wrapper = grid(kind);
  await wrapper.get("button" + selector).trigger("click");
  expect(wrapper.emitted(event)).toEqual([[reg]]);
  expect(wrapper.emitted("register")).toBeUndefined();
});

it.each(["PAST", "CLOSED", "HOLIDAY", "OVERLAP", "APPROVED"])("%s is read only", kind => {
  expect(grid(kind).get(selector).element.tagName).not.toBe("BUTTON");
});

it("locks all actions and identifies the pending command", () => {
  const wrapper = grid("REGISTER", { locked: true, sendingKey: day + "-1" });
  expect(wrapper.get(selector).text()).toContain("Đang gửi");
  expect(wrapper.findAll("button").every(b => b.element.disabled)).toBe(true);
});

it("month shows status in text and opens the selected week", async () => {
  const wrapper = grid("PENDING", { mode: "month", regs: [reg, { ...reg, maDangKy: 11, trangThai: "APPROVED" }] });
  expect(wrapper.text()).toContain("Chọn ngày để xem tuần và đăng ký ca");
  expect(wrapper.text()).toContain("Chờ duyệt");
  expect(wrapper.text()).toContain("Đã chốt");
  await wrapper.get("button").trigger("click");
  expect(wrapper.emitted("open-day")).toEqual([[day]]);
});
