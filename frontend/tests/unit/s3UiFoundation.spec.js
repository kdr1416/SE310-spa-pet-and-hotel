// @vitest-environment jsdom
import { mount } from "@vue/test-utils";
import PrimeVue from "primevue/config";
import { describe, expect, it } from "vitest";
import ConfirmReasonDialog from "../../src/components/shared/ConfirmReasonDialog.vue";
import EmptyState from "../../src/components/shared/EmptyState.vue";
import ErrorState from "../../src/components/shared/ErrorState.vue";
import LoadingState from "../../src/components/shared/LoadingState.vue";
import StatusBadge from "../../src/components/shared/StatusBadge.vue";
import {
  ENUM_BADGES,
  formatEnumLabel,
  getBookingStatusBadge,
  getCareStatusBadge,
  getEnumBadge,
} from "../../src/utils/formatters";

describe("S3-U0 formatters enum mapping (AC6.2)", () => {
  const expectedBackendEnums = {
    BookingState: ["PENDING", "CONFIRMED", "IN_PROGRESS", "READY", "COMPLETED", "CANCELLED"],
    PetCareState: ["NOT_ARRIVED", "WAITING", "IN_PROGRESS", "PAUSED", "READY", "DONE", "CANCELLED"],
    InvoiceState: ["UNPAID", "PAID", "REVOKED"],
    ShiftRegistrationState: ["PENDING", "APPROVED", "REJECTED"],
    OrderServiceState: ["CHO_THUC_HIEN", "HOAN_TAT", "HUY"],
    DepositRequestState: ["CHO_THU", "DA_DAP_UNG", "HET_HAN", "HUY"],
    RefundState: ["CHO_HOAN", "DA_HOAN"],
    CancellationType: ["CUSTOMER_CANCELLED", "STAFF_REJECTED", "NO_SHOW", "STAFF_CANCELLED"],
    EmailDelivery: ["QUEUED", "SENT", "FAILED"],
    CustomerRiskLevel: ["NONE", "WARNING", "BLOCKED"],
    PetType: ["CHO", "MEO"],
    SizeBand: ["S", "M", "L", "XL"],
    Role: ["ADMIN", "STAFF"],
    PaymentMethod: ["CASH", "BANK_TRANSFER"],
    PriceDecision: ["SIZE_THUC_TE", "THU_GON"],
    FurCondition: ["BINH_THUONG", "ROI_NHE", "ROI_NANG", "RUNG_NHIEU", "NHAY_CAM"],
    InvoiceLineType: ["SPA", "HOTEL", "PHU_PHI"],
    ServiceType: ["SPA", "SPA_BASIC", "SPA_ADVANCED", "HEALTHCARE"],
  };

  it("maps every backend enum member to a Vietnamese label without leaking raw codes", () => {
    for (const [domain, values] of Object.entries(expectedBackendEnums)) {
      expect(ENUM_BADGES[domain]).toBeDefined();
      for (const value of values) {
        const badge = getEnumBadge(domain, value);
        expect(badge.label).toBeTruthy();
        expect(badge.label).not.toBe("Không xác định");
        expect(badge.label).not.toBe(value);
        expect(formatEnumLabel(domain, value)).toBe(badge.label);
      }
    }
  });

  it("returns 'Không xác định' for unknown or missing enum values", () => {
    expect(formatEnumLabel("BookingState", "MYSTERY_STATE")).toBe("Không xác định");
    expect(formatEnumLabel("UnknownDomain", "ANYTHING")).toBe("Không xác định");
    expect(formatEnumLabel("BookingState", "")).toBe("Không xác định");
    expect(formatEnumLabel("BookingState", null)).toBe("Không xác định");
    expect(getCareStatusBadge("UNKNOWN_CARE").label).toBe("Không xác định");
    expect(getBookingStatusBadge("UNKNOWN_BOOKING").label).toBe("Không xác định");
  });
});

describe("S3-U0 shared UI components (AC6.3, AC6.4)", () => {
  it("renders StatusBadge with Vietnamese label and fallback for unknown enum", () => {
    const valid = mount(StatusBadge, {
      props: { domain: "InvoiceState", value: "REVOKED" },
    });
    expect(valid.text()).toContain("Đã thu hồi");
    expect(valid.text()).not.toContain("REVOKED");

    const unknown = mount(StatusBadge, {
      props: { domain: "InvoiceState", value: "ALIEN_CODE" },
    });
    expect(unknown.text()).toContain("Không xác định");
    expect(unknown.text()).not.toContain("ALIEN_CODE");
  });

  it("renders EmptyState, LoadingState and ErrorState with retry emission", async () => {
    const empty = mount(EmptyState, {
      props: { title: "Không có lịch hẹn", description: "Thử chọn ngày khác." },
    });
    expect(empty.text()).toContain("Không có lịch hẹn");
    expect(empty.text()).toContain("Thử chọn ngày khác.");

    const loading = mount(LoadingState, {
      props: { message: "Đang tải danh sách..." },
    });
    expect(loading.attributes("role")).toBe("status");
    expect(loading.text()).toContain("Đang tải danh sách...");

    const error = mount(ErrorState, {
      props: { message: "Lỗi kết nối máy chủ", retryable: true },
    });
    expect(error.text()).toContain("Lỗi kết nối máy chủ");
    await error.get("button").trigger("click");
    expect(error.emitted("retry")).toHaveLength(1);
  });

  it("disables ConfirmReasonDialog submission when reason is empty or whitespace and emits trimmed reason when valid", async () => {
    const wrapper = mount(ConfirmReasonDialog, {
      props: {
        visible: true,
        title: "Từ chối đăng ký ca",
        confirmLabel: "Xác nhận từ chối",
      },
      global: {
        plugins: [PrimeVue],
        stubs: {
          Dialog: {
            props: ["visible", "header"],
            template: `<div v-if="visible" role="dialog"><h2>{{ header }}</h2><slot /></div>`,
          },
        },
      },
    });

    const submitBtn = wrapper.get('button[type="submit"]');
    expect(submitBtn.attributes("disabled")).toBeDefined();

    const textarea = wrapper.get("textarea");
    await textarea.setValue("   ");
    expect(submitBtn.attributes("disabled")).toBeDefined();

    await wrapper.get("form").trigger("submit");
    expect(wrapper.emitted("confirm")).toBeUndefined();

    await textarea.setValue("  Ca sáng đã đủ nhân sự chăm sóc  ");
    expect(submitBtn.attributes("disabled")).toBeUndefined();

    await wrapper.get("form").trigger("submit");
    expect(wrapper.emitted("confirm")).toEqual([["Ca sáng đã đủ nhân sự chăm sóc"]]);
  });

  it("supports optional reasonRequired=false, error alert, and uncertain lock on ConfirmReasonDialog", async () => {
    const wrapper = mount(ConfirmReasonDialog, {
      props: {
        visible: true,
        title: "Xác nhận vắng hẹn",
        reasonRequired: false,
        error: "Mất kết nối tạm thời",
        uncertain: true,
      },
      global: {
        plugins: [PrimeVue],
        stubs: {
          Dialog: {
            props: ["visible", "header"],
            template: `<div v-if="visible" role="dialog"><h2>{{ header }}</h2><slot /></div>`,
          },
        },
      },
    });

    expect(wrapper.get('[role="alert"]').text()).toContain("Mất kết nối tạm thời");
    expect(wrapper.get("textarea").attributes("disabled")).toBeDefined();
    expect(wrapper.get('button[type="submit"]').attributes("disabled")).toBeUndefined();
    await wrapper.get("form").trigger("submit");
    expect(wrapper.emitted("confirm")?.[0]).toEqual([""]);
  });
});
