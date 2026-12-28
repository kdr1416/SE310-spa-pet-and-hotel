import { readFileSync } from "node:fs";
import { resolve } from "node:path";
import { expect, it } from "vitest";
import config from "../../tailwind.config.js";

const read = path => readFileSync(resolve(__dirname, "../../src", path), "utf8");
it("nút chính và menu đang chọn dùng cam sáng, đậm hơn khi rê chuột", () => {
  const main = read("assets/main.css");
  expect(config.theme.extend.colors.primary[500]).toBe("#ea580c");
  for (const name of [".btn-primary", ".btn-accent"]) {
    const rule = main.split(name + " {")[1].split("}")[0];
    expect(rule).toContain("bg-primary-500");
    expect(rule).toContain("hover:bg-primary-600");
    expect(rule).not.toContain("bg-sunset");
  }
  const booking = read("assets/booking.css");
  expect(booking).not.toContain("backgroundImage.sunset");
  expect(booking.split(".bk .btn.pri {")[1].split("}")[0]).toContain("colors.primary.500");
  expect(booking.split(".bk .btn.pri:hover:enabled {")[1].split("}")[0]).toContain("colors.primary.600");
  const layout = read("layouts/AppLayout.vue");
  expect(layout).not.toContain("bg-sunset");
  expect(layout).toContain("bg-primary-500 text-white");
  const theme = read("main.js");
  expect(theme).toContain('color: "{primary.500}"');
  expect(theme).toContain('hoverColor: "{primary.600}"');
  for (const file of ["LiveScheduleWorkspace", "AdminRosterMatrix", "StaffShiftGrid"]) {
    expect(read(`components/schedule/${file}.vue`)).not.toContain("#c2410c");
  }
});
