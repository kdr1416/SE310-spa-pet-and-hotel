import { readFileSync } from "node:fs";
import { resolve } from "node:path";
import { expect, it } from "vitest";
import config from "../../tailwind.config.js";

const read = path => readFileSync(resolve(__dirname, "../../src", path), "utf8");
it("nút chính và menu đang chọn dùng cam đậm, vẫn rõ khi rê chuột", () => {
  const main = read("assets/main.css");
  expect(config.theme.extend.colors.primary[600]).toBe("#c2410c");
  for (const name of [".btn-primary", ".btn-accent"]) {
    const rule = main.split(name + " {")[1].split("}")[0];
    expect(rule).toContain("bg-primary-600");
    expect(rule).toContain("hover:bg-primary-700");
    expect(rule).not.toContain("bg-sunset");
  }
  const booking = read("assets/booking.css");
  expect(booking).not.toContain("backgroundImage.sunset");
  expect(booking.split(".bk .btn.pri {")[1].split("}")[0]).toContain("colors.primary.600");
  expect(booking.split(".bk .btn.pri:hover:enabled {")[1].split("}")[0]).toContain("colors.primary.700");
  const layout = read("layouts/AppLayout.vue");
  expect(layout).not.toContain("bg-sunset");
  expect(layout).toContain("bg-primary-600 text-white");
});
