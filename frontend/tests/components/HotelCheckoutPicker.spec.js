// @vitest-environment jsdom
import { mount } from "@vue/test-utils";
import { describe, expect, it } from "vitest";
import HotelCheckoutPicker from "@/components/booking/HotelCheckoutPicker.vue";

const sampleRows = [
  { ngay: "2035-01-01", label: "Hôm nay 01/01", status: "ready", open: true },
  { ngay: "2035-01-02", label: "Ngày mai 02/01", status: "ready", open: true },
  { ngay: "2035-01-03", label: "T4 03/01", status: "ready", open: true },
  { ngay: "2035-01-04", label: "T5 04/01", status: "ready", open: false },
  { ngay: "2035-01-05", label: "T6 05/01", status: "ready", open: true },
];

describe("HotelCheckoutPicker", () => {
  it("lists days after intake with night counts", () => {
    const wrapper = mount(HotelCheckoutPicker, {
      props: {
        rows: sampleRows,
        intakeDate: "2035-01-02",
        modelValue: "2035-01-03",
        lastDay: "2035-04-01",
      },
    });

    expect(wrapper.find('[data-testid="checkout-2035-01-01"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="checkout-2035-01-02"]').exists()).toBe(false);
    expect(wrapper.get('[data-testid="checkout-2035-01-03"]').text()).toContain("1 đêm");
    expect(wrapper.get('[data-testid="checkout-2035-01-05"]').text()).toContain("3 đêm");
  });

  it("disables closed checkout days", () => {
    const wrapper = mount(HotelCheckoutPicker, {
      props: {
        rows: sampleRows,
        intakeDate: "2035-01-02",
        modelValue: "2035-01-03",
        lastDay: "2035-04-01",
      },
    });

    const closedChip = wrapper.get('[data-testid="checkout-2035-01-04"]');
    expect(closedChip.attributes("disabled")).toBeDefined();
    expect(closedChip.text()).toContain("nghỉ");
  });

  it("shows pickup note", () => {
    const wrapper = mount(HotelCheckoutPicker, {
      props: {
        rows: sampleRows,
        intakeDate: "2035-01-02",
        modelValue: "2035-01-03",
        lastDay: "2035-04-01",
      },
    });

    expect(wrapper.text()).toContain("Giờ trả cụ thể: nhân viên sẽ liên hệ xác nhận.");
  });

  it("moves checkout when intake passes it", async () => {
    const wrapper = mount(HotelCheckoutPicker, {
      props: {
        rows: sampleRows,
        intakeDate: "2035-01-02",
        modelValue: "2035-01-03",
        lastDay: "2035-04-01",
      },
    });

    await wrapper.setProps({ intakeDate: "2035-01-04" });
    expect(wrapper.emitted("update:modelValue")?.[0]).toEqual(["2035-01-05"]);
    expect(wrapper.emitted("adjusted")?.[0]).toEqual(["2035-01-05"]);
    expect(wrapper.get('[role="status"]').text()).toContain("Đã dời ngày trả sang");
  });

  it("other day for checkout", async () => {
    const wrapper = mount(HotelCheckoutPicker, {
      props: {
        rows: sampleRows,
        intakeDate: "2035-01-02",
        modelValue: "2035-01-03",
        lastDay: "2035-04-01",
      },
    });

    await wrapper.get('[data-testid="checkout-other-day"]').trigger("click");
    const input = wrapper.get('[data-testid="checkout-date"]');
    expect(input.attributes("min")).toBe("2035-01-03");
    expect(input.attributes("max")).toBe("2035-04-01");

    await input.setValue("2035-01-20");
    expect(wrapper.emitted("add-day")?.[0]).toEqual(["2035-01-20"]);
  });
});
