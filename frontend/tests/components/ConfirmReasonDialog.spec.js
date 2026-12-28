// @vitest-environment jsdom
import { mount } from "@vue/test-utils";
import PrimeVue from "primevue/config";
import { expect, it } from "vitest";
import { nextTick } from "vue";
import ConfirmReasonDialog from "../../src/components/shared/ConfirmReasonDialog.vue";

it("M2-03 moves focus into the reason box at once, so Tab cannot reach the buttons behind it", async () => {
  const opener = document.body.appendChild(document.createElement("button"));
  opener.focus();
  const wrapper = mount(ConfirmReasonDialog, {
    attachTo: document.body, props: { visible: true, title: "Từ chối yêu cầu" }, global: { plugins: [PrimeVue], stubs: { transition: false } },
  });
  await nextTick();
  await nextTick();
  expect(document.activeElement.tagName).toBe("TEXTAREA");
  wrapper.unmount();
  opener.remove();
});
