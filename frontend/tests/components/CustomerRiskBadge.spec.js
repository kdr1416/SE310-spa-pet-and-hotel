// @vitest-environment jsdom
import { mount } from "@vue/test-utils";
import { expect, it } from "vitest";
import CustomerRiskBadge from "../../src/components/booking/CustomerRiskBadge.vue";

it.each([
  ["WARNING", "Khách cần lưu ý"],
  ["BLOCKED", "Chặn đặt online"],
])("renders the internal label and reason for %s", (muc, label) => {
  const wrapper = mount(CustomerRiskBadge, {
    props: { warning: { muc, lyDo: "Đã có hai lần vắng mặt" } },
  });

  expect(wrapper.text()).toContain(label);
  expect(wrapper.text()).toContain("Đã có hai lần vắng mặt");
  expect(wrapper.text()).not.toContain(muc);
});

it("shows no badge when there is no warning", () => {
  expect(mount(CustomerRiskBadge, { props: { warning: null } }).text()).toBe("");
});
