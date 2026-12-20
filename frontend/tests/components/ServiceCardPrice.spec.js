// @vitest-environment jsdom
import { mount } from "@vue/test-utils";
import { expect, it } from "vitest";
import ServiceCard from "../../src/components/public/ServiceCard.vue";
it.each([null, undefined, NaN])("shows unavailable price for %s instead of a fabricated zero", price => {
  const wrapper = mount(ServiceCard, { props: { item: { title: "Tắm", category: "Spa", price } } });
  expect(wrapper.text()).toContain("Chưa có giá");
  expect(wrapper.text()).not.toContain("0 ₫");
});

// ---- Wave 2 / T9: dialog price + CTA carries the selection ----
import { flushPromises } from "@vue/test-utils";
import { vi } from "vitest";
import { createPinia, setActivePinia } from "pinia";
import { createRouter, createMemoryHistory } from "vue-router";
const catalogApi = vi.hoisted(() => ({ catalog: vi.fn() }));
vi.mock("../../src/services/api/catalogService", () => ({ catalogService: catalogApi }));
import CustomerServicesView from "../../src/views/customer/CustomerServicesView.vue";

const DialogStub = { props: ["visible", "header"], template: '<section v-if="visible" data-testid="service-dialog"><slot /></section>' };
async function mountServices() {
  catalogApi.catalog.mockResolvedValue({ success: true, data: {
    services: [
      { id: 1, tenDichVu: "Tắm sấy", isActive: true, loaiDichVu: "SPA_BASIC", giaCoBan: 150000 },
      { id: 2, tenDichVu: "Cắt tỉa", isActive: true, loaiDichVu: "SPA_ADVANCED", giaCoBan: 200000 },
    ],
    combos: [{ id: 5, tenCombo: "Combo", isActive: true, giaCombo: 300000 }],
    rooms: [{ id: 7, tenPhong: "VIP", isActive: true, giaTheoNgay: 450000 }],
  } });
  const pinia = createPinia(); setActivePinia(pinia);
  const router = createRouter({ history: createMemoryHistory(), routes: [{ path: "/", component: { template: "<div/>" } }, { path: "/booking", component: { template: "<div/>" } }] });
  const wrapper = mount(CustomerServicesView, { global: { plugins: [pinia, router], stubs: { Dialog: DialogStub, StoredPhoto: true } } });
  await flushPromises();
  return wrapper;
}
async function openDetail(wrapper, title) {
  const card = wrapper.findAll("article").find(a => a.text().includes(title));
  const price = card.find("span.font-bold").text();
  await card.get("button").trigger("click");
  return { card, price, dialog: wrapper.get('[data-testid="service-dialog"]') };
}

it.each([
  ["Tắm sấy", "dichVu=1"],
  ["Combo", "combo=5"],
  ["VIP", "phong=7"],
])("dialog for %s shows the card's price string and books with %s", async (title, query) => {
  const wrapper = await mountServices();
  const { price, dialog } = await openDetail(wrapper, title);
  expect(dialog.text().replace(/\s+/g, " ")).toContain(price.replace(/\s+/g, " "));
  expect(dialog.get("a").attributes("href")).toContain(query);
});

it("does not preselect SPA_ADVANCED on its own", async () => {
  const wrapper = await mountServices();
  const { dialog } = await openDetail(wrapper, "Cắt tỉa");
  expect(dialog.get("a").attributes("href")).toBe("/booking");
});
