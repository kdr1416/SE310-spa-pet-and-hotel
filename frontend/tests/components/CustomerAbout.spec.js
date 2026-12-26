// @vitest-environment jsdom
import { createPinia } from "pinia";
import { mount, flushPromises } from "@vue/test-utils";
import { it, expect, vi } from "vitest";
import About from "../../src/views/customer/CustomerAboutView.vue";
import { localDate } from "../../src/utils/dates";

const api = vi.hoisted(() => ({ getBookingOptions: vi.fn(), catalog: vi.fn() }));
vi.mock("../../src/services/api/catalogService", () => ({ catalogService: api }));
vi.mock("../../src/services/api/httpClient", () => ({ IS_MOCK_ENABLED: false }));

it.each([true, false])("uses only real shift hours when available (%s)", async available => {
  if (available) api.getBookingOptions.mockResolvedValueOnce({ data: { ca: [
    { maCa: 1, tenCa: "Ca sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00" },
    { maCa: 2, tenCa: "Ca chiều", gioBatDau: "13:00:00" },
  ] } });
  else api.getBookingOptions.mockRejectedValueOnce(new Error("Không tải được giờ nhận bé."));
  const w = mount(About, { global: { plugins: [createPinia()], stubs: { RouterLink: true } } });
  await flushPromises();
  expect(api.getBookingOptions).toHaveBeenCalledWith({ ngay: localDate() });
  expect(api.catalog).not.toHaveBeenCalled();
  expect(w.text()).not.toMatch(/demo|HTML|13:00/i);
  expect(w.text()).toContain("liên hệ PetSpa");
  if (available) {
    expect(w.text()).toContain("08:00–12:00");
    expect(w.text().match(/–/g)).toHaveLength(1);
  } else expect(w.text()).not.toContain("–");
  w.unmount();
});
