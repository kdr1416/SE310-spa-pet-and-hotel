// @vitest-environment jsdom
import { flushPromises, mount } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { beforeEach, expect, it, vi } from "vitest";
import Dialog from "primevue/dialog";
import AdminEmailOutboxView from "../../src/views/admin/AdminEmailOutboxView.vue";
import { useAuthStore } from "../../src/stores/auth";

const api = vi.hoisted(() => ({ list: vi.fn(), retry: vi.fn() }));
vi.mock("../../src/services/api/emailOutboxService", () => ({ emailOutboxService: api }));

const dead = {
  id: 11, loai: "BOOKING_CONFIRMED", maDon: 5, nguoiNhan: "k***@e***.com", trangThai: "DEAD", soLanThu: 5,
  guiLucSomNhat: "2026-12-10T01:00:00Z", loiCuoi: "DELIVERY_FAILED", sentAt: null,
  createdAt: "2026-12-10T01:00:00Z", choPhepGuiLai: true,
};
const sent = { ...dead, id: 12, trangThai: "SENT", soLanThu: 1, loiCuoi: null, choPhepGuiLai: false, nguoiNhan: "a***@g***.com" };
const page = (items, trang = 1, tongSo = items.length) => ({
  success: true, data: { items, trang, kichThuocTrang: 20, tongSo },
});

beforeEach(() => {
  api.list.mockReset().mockResolvedValue(page([dead, sent]));
  api.retry.mockReset().mockResolvedValue({ success: true, message: "Đã đưa email vào hàng đợi gửi lại." });
});

async function openView() {
  const pinia = createPinia();
  setActivePinia(pinia);
  useAuthStore().user = { maNhanVien: 1, vaiTro: "ADMIN", quyen: ["SYSTEM_CONFIG"], dangHoatDong: true };
  const wrapper = mount(AdminEmailOutboxView, {
    global: {
      plugins: [pinia],
      stubs: { Dialog: { props: ["visible", "closeButtonProps"], template: '<section v-if="visible"><slot /></section>' } },
    },
  });
  await flushPromises();
  return wrapper;
}

it("shows masked recipients, textual status, and a retry button only for allowed rows", async () => {
  const wrapper = await openView();
  expect(api.list).toHaveBeenCalledWith({ page: 1, size: 20 });
  const rows = wrapper.findAll("tbody tr");
  expect(rows).toHaveLength(2);
  expect(rows[0].text()).toContain("k***@e***.com");
  expect(rows[0].text()).toContain("Thất bại");
  expect(rows[1].text()).toContain("Đã gửi");
  expect(wrapper.find('[data-testid="outbox-retry-11"]').exists()).toBe(true);
  expect(wrapper.find('[data-testid="outbox-retry-12"]').exists()).toBe(false);
  expect(wrapper.find("table caption").exists()).toBe(true);
});

it("explains an empty list differently with and without filters", async () => {
  api.list.mockResolvedValue(page([]));
  const wrapper = await openView();
  expect(wrapper.text()).toContain("Chưa có email nào trong hàng đợi.");
  await wrapper.get('[data-testid="outbox-filter-status"]').setValue("DEAD");
  await wrapper.get('[data-testid="outbox-filter-form"]').trigger("submit");
  await flushPromises();
  expect(wrapper.text()).toContain("Không có email nào khớp bộ lọc.");
});

it("retries loading after a list error", async () => {
  api.list.mockRejectedValueOnce({ success: false, errorCode: "TEMPORARY_FAILURE", message: "Mất kết nối" });
  const wrapper = await openView();
  expect(wrapper.text()).toContain("Mất kết nối");
  expect(wrapper.find("table").exists()).toBe(false);
  await wrapper.get("button.btn.inline-flex").trigger("click");
  await flushPromises();
  expect(api.list).toHaveBeenCalledTimes(2);
  expect(wrapper.find("table").exists()).toBe(true);
});

it("resets to page 1 when filters change and pages with the next-page button", async () => {
  api.list.mockResolvedValueOnce(page([dead], 1, 21)).mockResolvedValue(page([dead], 2, 21));
  const wrapper = await openView();
  await wrapper.get('button[aria-label="Trang sau"]').trigger("click");
  await flushPromises();
  expect(api.list).toHaveBeenLastCalledWith({ page: 2, size: 20 });

  await wrapper.get('[data-testid="outbox-filter-status"]').setValue("DEAD");
  await wrapper.get('[data-testid="outbox-filter-loai"]').setValue("REMINDER_24H");
  await wrapper.get('[data-testid="outbox-filter-ma-don"]').setValue("5");
  await wrapper.get('[data-testid="outbox-filter-form"]').trigger("submit");
  await flushPromises();
  expect(api.list).toHaveBeenLastCalledWith({ trangThai: "DEAD", loai: "REMINDER_24H", maDon: 5, page: 1, size: 20 });
});

it("requires both dates before filtering by date", async () => {
  const wrapper = await openView();
  await wrapper.get('[data-testid="outbox-filter-from"]').setValue("2026-12-01");
  await wrapper.get('[data-testid="outbox-filter-form"]').trigger("submit");
  await flushPromises();
  expect(api.list).toHaveBeenCalledTimes(1);
  expect(wrapper.get('[data-testid="outbox-filter-error"]').text()).toContain("cả hai ngày");
  await wrapper.get('[data-testid="outbox-filter-to"]').setValue("2026-12-05");
  await wrapper.get('[data-testid="outbox-filter-form"]').trigger("submit");
  await flushPromises();
  expect(api.list).toHaveBeenLastCalledWith({ tuNgay: "2026-12-01", denNgay: "2026-12-05", page: 1, size: 20 });
});

it("confirms the retry in a dialog, then refreshes with a success message", async () => {
  const wrapper = await openView();
  await wrapper.get('[data-testid="outbox-retry-11"]').trigger("click");
  const dialog = wrapper.get('[data-testid="outbox-retry-dialog"]');
  expect(dialog.text()).toContain("k***@e***.com");
  expect(dialog.text()).toContain("Xác nhận đơn");
  await dialog.get('[data-testid="outbox-retry-confirm"]').trigger("click");
  await flushPromises();
  expect(api.retry).toHaveBeenCalledWith({ id: 11, requestId: expect.any(String) });
  expect(api.list).toHaveBeenCalledTimes(2);
  expect(wrapper.find('[data-testid="outbox-retry-dialog"]').exists()).toBe(false);
  expect(wrapper.get('[role="status"]').text()).toContain("Đã đưa email vào hàng đợi gửi lại.");
});

it("reuses the same request id when confirming again after a network failure", async () => {
  api.retry.mockRejectedValueOnce({ success: false, errorCode: "TEMPORARY_FAILURE", message: "Mất kết nối" });
  const wrapper = await openView();
  await wrapper.get('[data-testid="outbox-retry-11"]').trigger("click");
  await wrapper.get('[data-testid="outbox-retry-confirm"]').trigger("click");
  await flushPromises();
  expect(wrapper.get('[data-testid="outbox-retry-dialog"]').text()).toContain("Mất kết nối");
  await wrapper.get('[data-testid="outbox-retry-confirm"]').trigger("click");
  await flushPromises();
  expect(api.retry).toHaveBeenCalledTimes(2);
  expect(api.retry.mock.calls[1][0].requestId).toBe(api.retry.mock.calls[0][0].requestId);
});

it("shows the conflict message and refreshes when a newer email exists", async () => {
  api.retry.mockRejectedValueOnce({
    success: false, errorCode: "INVALID_TRANSITION", message: "Đơn đã có email mới hơn, không thể gửi lại bản này.",
  });
  const wrapper = await openView();
  await wrapper.get('[data-testid="outbox-retry-11"]').trigger("click");
  await wrapper.get('[data-testid="outbox-retry-confirm"]').trigger("click");
  await flushPromises();
  expect(wrapper.text()).toContain("mới hơn");
  expect(api.list).toHaveBeenCalledTimes(2);
});

it("shows a no-permission state without a table or automatic reload when listing is forbidden", async () => {
  api.list.mockRejectedValue({ success: false, errorCode: "FORBIDDEN", message: "Nhân viên không có quyền cấu hình hệ thống." });
  const wrapper = await openView();
  expect(wrapper.text()).toContain("Bạn không có quyền xem hàng đợi email");
  expect(wrapper.find("table").exists()).toBe(false);
  expect(wrapper.find("button.btn.inline-flex").exists()).toBe(false);
  expect(api.list).toHaveBeenCalledTimes(1);
});

it("reports a missing permission when the retry is forbidden", async () => {
  api.retry.mockRejectedValueOnce({ success: false, errorCode: "FORBIDDEN", message: "Nhân viên không có quyền cấu hình hệ thống." });
  const wrapper = await openView();
  await wrapper.get('[data-testid="outbox-retry-11"]').trigger("click");
  await wrapper.get('[data-testid="outbox-retry-confirm"]').trigger("click");
  await flushPromises();
  expect(wrapper.get('[data-testid="outbox-retry-dialog"]').text()).toContain("không có quyền gửi lại");
});

// O1-01: the last row of the last page leaves the filtered list (DEAD → PENDING) after a retry.
const deadRows = (count, firstId = 100) => Array.from({ length: count }, (_, i) => ({ ...dead, id: firstId + i }));

async function openDeadPageTwo(afterRetryList) {
  // 21 DEAD rows, page size 20: page 1 has 20 rows, page 2 only one (id 200).
  api.list
    .mockResolvedValueOnce(page([], 1, 0))                           // initial, unfiltered load
    .mockResolvedValueOnce(page(deadRows(20), 1, 21))                // filter DEAD → page 1
    .mockResolvedValueOnce(page([{ ...dead, id: 200 }], 2, 21));     // next page → page 2
  const wrapper = await openView();
  await wrapper.get('[data-testid="outbox-filter-status"]').setValue("DEAD");
  await wrapper.get('[data-testid="outbox-filter-form"]').trigger("submit");
  await flushPromises();
  await wrapper.get('button[aria-label="Trang sau"]').trigger("click");
  await flushPromises();
  api.list.mockImplementation(afterRetryList);
  return wrapper;
}

const lastPageAfterRetry = ({ page: requested }) =>
  Promise.resolve(requested === 1 ? page(deadRows(20), 1, 20) : page([], requested, 20));

it("goes back to the last valid page, keeping the filter, when a retry empties the current page", async () => {
  const wrapper = await openDeadPageTwo(lastPageAfterRetry);
  await wrapper.get('[data-testid="outbox-retry-200"]').trigger("click");
  await wrapper.get('[data-testid="outbox-retry-confirm"]').trigger("click");
  await flushPromises();

  const calls = api.list.mock.calls.map(([args]) => args);
  expect(calls.slice(-2)).toEqual([
    { trangThai: "DEAD", page: 2, size: 20 },
    { trangThai: "DEAD", page: 1, size: 20 },
  ]);
  expect(api.list).toHaveBeenCalledTimes(5);
  expect(wrapper.findAll("tbody tr")).toHaveLength(20);
  expect(wrapper.get('nav[aria-label="Phân trang email outbox"]').text()).toContain("Trang 1 · 20 email");
  expect(wrapper.text()).not.toContain("Không có email nào khớp bộ lọc.");
  expect(wrapper.get('[role="status"]').text()).toContain("Đã đưa email vào hàng đợi gửi lại.");
});

it("also goes back to the last valid page after the conflict refresh", async () => {
  const wrapper = await openDeadPageTwo(lastPageAfterRetry);
  api.retry.mockRejectedValueOnce({
    success: false, errorCode: "INVALID_TRANSITION", message: "Đơn đã có email mới hơn, không thể gửi lại bản này.",
  });
  await wrapper.get('[data-testid="outbox-retry-200"]').trigger("click");
  await wrapper.get('[data-testid="outbox-retry-confirm"]').trigger("click");
  await flushPromises();

  expect(api.list.mock.calls.map(([args]) => args).slice(-2)).toEqual([
    { trangThai: "DEAD", page: 2, size: 20 },
    { trangThai: "DEAD", page: 1, size: 20 },
  ]);
  expect(wrapper.findAll("tbody tr")).toHaveLength(20);
  expect(wrapper.text()).toContain("mới hơn");
});

it("shows the filtered empty state, not a pagination bar, when the retry leaves no results at all", async () => {
  api.list
    .mockResolvedValueOnce(page([], 1, 0))
    .mockResolvedValueOnce(page([{ ...dead, id: 300 }], 1, 1));
  const wrapper = await openView();
  await wrapper.get('[data-testid="outbox-filter-status"]').setValue("DEAD");
  await wrapper.get('[data-testid="outbox-filter-form"]').trigger("submit");
  await flushPromises();
  api.list.mockResolvedValue(page([], 1, 0));
  await wrapper.get('[data-testid="outbox-retry-300"]').trigger("click");
  await wrapper.get('[data-testid="outbox-retry-confirm"]').trigger("click");
  await flushPromises();

  expect(api.list).toHaveBeenCalledTimes(3);
  expect(wrapper.text()).toContain("Không có email nào khớp bộ lọc.");
  expect(wrapper.find('nav[aria-label="Phân trang email outbox"]').exists()).toBe(false);
});

it("does not loop when the server keeps returning an empty page", async () => {
  const wrapper = await openDeadPageTwo(({ page: requested }) => Promise.resolve(page([], requested, 20)));
  const before = api.list.mock.calls.length;
  await wrapper.get('[data-testid="outbox-retry-200"]').trigger("click");
  await wrapper.get('[data-testid="outbox-retry-confirm"]').trigger("click");
  await flushPromises();

  // refresh of page 2, one redirect to page 1 (the last valid page), then it stops on the empty state.
  expect(api.list.mock.calls.length - before).toBe(2);
  expect(wrapper.text()).toContain("Không có email nào khớp bộ lọc.");
});

const reminder = { ...dead, id: 21, loai: "REMINDER_24H" };

it("offers no retry for a reminder the backend marks as no longer appropriate", async () => {
  api.list.mockResolvedValue(page([{ ...reminder, choPhepGuiLai: false }, { ...reminder, id: 22, choPhepGuiLai: true }]));
  const wrapper = await openView();
  expect(wrapper.find('[data-testid="outbox-retry-21"]').exists()).toBe(false);
  expect(wrapper.find('[data-testid="outbox-retry-22"]').exists()).toBe(true);
});

it("shows the reminder rejection and refreshes the list, which then drops the retry button", async () => {
  api.list
    .mockResolvedValueOnce(page([reminder]))
    .mockResolvedValueOnce(page([{ ...reminder, choPhepGuiLai: false }]));
  api.retry.mockRejectedValueOnce({
    success: false, errorCode: "INVALID_TRANSITION",
    message: "Không thể gửi lại email nhắc lịch vì lịch hẹn đã qua hoặc không còn phù hợp.",
  });
  const wrapper = await openView();
  await wrapper.get('[data-testid="outbox-retry-21"]').trigger("click");
  await wrapper.get('[data-testid="outbox-retry-confirm"]').trigger("click");
  await flushPromises();
  expect(wrapper.text()).toContain("lịch hẹn đã qua hoặc không còn phù hợp");
  expect(api.list).toHaveBeenCalledTimes(2);
  expect(wrapper.find('[data-testid="outbox-retry-21"]').exists()).toBe(false);
});

// QA-W3-02: the layout already renders the page <h1> from route.meta.title.
it("renders no h1 of its own and keeps a heading hierarchy under the layout title", async () => {
  const wrapper = await openView();
  expect(wrapper.findAll("h1")).toHaveLength(0);
  expect(wrapper.findAll("h2").length).toBeGreaterThan(0);
});

// QA-W3-01: key facts stay visible without a separate narrow column.
it("does not say Chưa thử for a sent email with zero attempts", async () => {
  api.list.mockResolvedValue(page([{ ...sent, soLanThu: 0 }]));
  const wrapper = await openView();
  const row = wrapper.get("tbody tr");
  expect(row.text()).toContain("Đã gửi");
  expect(row.text()).not.toMatch(/Chưa thử|Đã thử 0 lần/);
  wrapper.unmount();
});

it("shows the email type with its order, a Vietnamese error message with the technical code, and the attempts", async () => {
  api.list.mockResolvedValue(page([dead, { ...dead, id: 13, maDon: null, loiCuoi: "SMTP_X", soLanThu: 0, trangThai: "PENDING", choPhepGuiLai: false }, sent]));
  const wrapper = await openView();
  const rows = wrapper.findAll("tbody tr");
  expect(rows[0].text()).toContain("Xác nhận đặt lịch");
  expect(rows[0].text()).toContain("Đơn #5");
  expect(rows[0].text()).toContain("Không gửi được email tới hộp thư người nhận");
  expect(rows[0].text()).toContain("DELIVERY_FAILED");
  expect(rows[0].text()).toContain("Đã thử 5 lần");
  expect(rows[1].text()).not.toContain("Đơn #");
  expect(rows[1].text()).toContain("Chưa thử");
  expect(rows[1].text()).toContain("Lỗi gửi email chưa xác định");
  expect(rows[1].text()).toContain("SMTP_X");
  expect(rows[2].text()).not.toContain("DELIVERY_FAILED");
  expect(wrapper.get('[data-testid="outbox-retry-11"]').attributes("aria-label")).toBe("Gửi lại email Xác nhận đặt lịch tới k***@e***.com");
});

it("marks each status with a text label and a decorative icon, never colour alone", async () => {
  const wrapper = await openView();
  const badge = wrapper.get('[data-testid="outbox-status-11"]');
  expect(badge.text()).toBe("Thất bại");
  expect(badge.get("svg").attributes("aria-hidden")).toBe("true");
});

// QA-W3-03: inline, field-linked date validation that keeps the last applied results.
async function submitDates(wrapper, from, to) {
  await wrapper.get('[data-testid="outbox-filter-from"]').setValue(from);
  await wrapper.get('[data-testid="outbox-filter-to"]').setValue(to);
  await wrapper.get('[data-testid="outbox-filter-form"]').trigger("submit");
  await flushPromises();
}

it("flags a missing end date on the field and keeps the table", async () => {
  const wrapper = await openView();
  await submitDates(wrapper, "2026-12-01", "");
  const error = wrapper.get('[data-testid="outbox-filter-error"]');
  expect(error.text()).toContain("cả hai ngày");
  expect(wrapper.get('[data-testid="outbox-filter-to"]').attributes("aria-invalid")).toBe("true");
  expect(wrapper.get('[data-testid="outbox-filter-from"]').attributes("aria-invalid")).toBeUndefined();
  expect(wrapper.get('[data-testid="outbox-filter-to"]').attributes("aria-describedby")).toContain(error.attributes("id"));
  expect(api.list).toHaveBeenCalledTimes(1);
  expect(wrapper.find("table").exists()).toBe(true);
});

it("rejects a reversed range inline without calling the API or replacing the last results", async () => {
  const wrapper = await openView();
  await submitDates(wrapper, "2026-12-10", "2026-12-01");
  expect(wrapper.get('[data-testid="outbox-filter-error"]').text()).toContain("Ngày bắt đầu phải trước hoặc bằng ngày kết thúc");
  expect(wrapper.get('[data-testid="outbox-filter-to"]').attributes("aria-invalid")).toBe("true");
  expect(api.list).toHaveBeenCalledTimes(1);
  expect(wrapper.findAll("tbody tr")).toHaveLength(2);
  expect(wrapper.text()).not.toContain("Khoảng ngày không hợp lệ.");
});

it("accepts exactly 90 inclusive days and rejects 91", async () => {
  const wrapper = await openView();
  await submitDates(wrapper, "2026-10-01", "2026-12-30");
  expect(wrapper.get('[data-testid="outbox-filter-error"]').text()).toContain("tối đa 90 ngày");
  expect(api.list).toHaveBeenCalledTimes(1);
  await submitDates(wrapper, "2026-10-01", "2026-12-29");
  expect(wrapper.find('[data-testid="outbox-filter-error"]').exists()).toBe(false);
  expect(api.list).toHaveBeenLastCalledWith({ tuNgay: "2026-10-01", denNgay: "2026-12-29", page: 1, size: 20 });
  expect(wrapper.get('[data-testid="outbox-filter-to"]').attributes("aria-invalid")).toBeUndefined();
});

it("clears the inline date error as soon as the range becomes valid", async () => {
  const wrapper = await openView();
  await submitDates(wrapper, "2026-12-10", "2026-12-01");
  expect(wrapper.find('[data-testid="outbox-filter-error"]').exists()).toBe(true);
  await wrapper.get('[data-testid="outbox-filter-to"]').setValue("2026-12-12");
  expect(wrapper.find('[data-testid="outbox-filter-error"]').exists()).toBe(false);
});

it("keeps the last results and reverts the applied filters when the server rejects the range", async () => {
  api.list.mockResolvedValue(page([dead, sent], 1, 45));
  const wrapper = await openView();
  api.list.mockRejectedValueOnce({
    success: false, errorCode: "INVALID_DATE_RANGE", message: "Khoảng ngày không hợp lệ.",
    errors: [{ field: "denNgay", message: "Khoảng ngày tối đa 90 ngày." }],
  });
  await submitDates(wrapper, "2026-12-01", "2026-12-05");
  expect(wrapper.get('[data-testid="outbox-filter-error"]').text()).toContain("Khoảng ngày tối đa 90 ngày.");
  expect(wrapper.findAll("tbody tr")).toHaveLength(2);
  expect(wrapper.find('[data-testid="outbox-list-error"]').exists()).toBe(false);
  expect(api.list).toHaveBeenCalledTimes(2);
  expect(wrapper.get('[data-testid="outbox-filter-from"]').element.value).toBe("2026-12-01");
  // the rejected range is no longer the applied filter: reloading the page uses the previous (empty) filter set.
  await wrapper.get('button[aria-label="Trang sau"]').trigger("click");
  expect(api.list).toHaveBeenLastCalledWith({ page: 2, size: 20 });
});

// Extra UX: clear-filters shortcut in the filtered empty state, loading, dialog label.
it("offers a clear-filters action in the filtered empty state and none when nothing is filtered", async () => {
  api.list.mockResolvedValue(page([]));
  const wrapper = await openView();
  expect(wrapper.find('[data-testid="outbox-empty-clear"]').exists()).toBe(false);
  await wrapper.get('[data-testid="outbox-filter-status"]').setValue("DEAD");
  await wrapper.get('[data-testid="outbox-filter-form"]').trigger("submit");
  await flushPromises();
  await wrapper.get('[data-testid="outbox-empty-clear"]').trigger("click");
  await flushPromises();
  expect(api.list).toHaveBeenLastCalledWith({ page: 1, size: 20 });
  expect(wrapper.get('[data-testid="outbox-filter-status"]').element.value).toBe("");
});

it("keeps the previous rows visible while reloading and blocks retry until the list is back", async () => {
  const wrapper = await openView();
  let release;
  api.list.mockReturnValueOnce(new Promise((resolve) => { release = resolve; }));
  await wrapper.get('[data-testid="outbox-filter-status"]').setValue("DEAD");
  await wrapper.get('[data-testid="outbox-filter-form"]').trigger("submit");
  await flushPromises();
  expect(wrapper.findAll("tbody tr")).toHaveLength(2);
  expect(wrapper.get("section").attributes("aria-busy")).toBe("true");
  expect(wrapper.get('[data-testid="outbox-retry-11"]').attributes("disabled")).toBeDefined();
  expect(wrapper.get('[data-testid="outbox-loading"]').text()).toContain("Đang tải");
  release(page([dead]));
  await flushPromises();
  expect(wrapper.find('[data-testid="outbox-loading"]').exists()).toBe(false);
  expect(wrapper.get('[data-testid="outbox-retry-11"]').attributes("disabled")).toBeUndefined();
});

it("labels the dialog close button in Vietnamese", async () => {
  const wrapper = await openView();
  expect(wrapper.findComponent(Dialog).props("closeButtonProps")).toMatchObject({ "aria-label": "Đóng" });
});

// QA-W3-09: Mã đơn must be a positive Int32; invalid input never reaches the API, the error sits on the Mã đơn
// control, and the table is explicitly marked as not reflecting the rejected filter.
async function submitMaDon(wrapper, value) {
  await wrapper.get('[data-testid="outbox-filter-ma-don"]').setValue(value);
  await wrapper.get('[data-testid="outbox-filter-form"]').trigger("submit");
  await flushPromises();
}

it.each(["0", "-1", "1.5", "2147483648", "99999999999999999999"])(
  "rejects Mã đơn %s on the Mã đơn field without calling the API and marks the table as unfiltered",
  async (value) => {
    const wrapper = await openView();
    await submitMaDon(wrapper, value);
    expect(api.list).toHaveBeenCalledTimes(1);
    const input = wrapper.get('[data-testid="outbox-filter-ma-don"]');
    const error = wrapper.get('[data-testid="outbox-ma-don-error"]');
    expect(error.text()).toContain("số nguyên dương");
    expect(error.attributes("role")).toBe("alert");
    expect(input.attributes("aria-invalid")).toBe("true");
    expect(input.attributes("aria-describedby")).toContain(error.attributes("id"));
    expect(input.classes()).toContain("border-red-500");
    expect(wrapper.get('[data-testid="outbox-filter-to"]').attributes("aria-invalid")).toBeUndefined();
    expect(wrapper.get('[data-testid="outbox-filter-from"]').attributes("aria-invalid")).toBeUndefined();
    expect(wrapper.find('[data-testid="outbox-filter-error"]').exists()).toBe(false);
    expect(wrapper.findAll("tbody tr")).toHaveLength(2);
    expect(wrapper.get('[data-testid="outbox-filter-not-applied"]').text()).toContain("chưa được áp dụng");
  },
);

it("accepts a positive Int32 Mã đơn including the maximum 2147483647", async () => {
  const wrapper = await openView();
  await submitMaDon(wrapper, "2147483647");
  expect(api.list).toHaveBeenLastCalledWith({ maDon: 2147483647, page: 1, size: 20 });
  expect(wrapper.find('[data-testid="outbox-ma-don-error"]').exists()).toBe(false);
  expect(wrapper.get('[data-testid="outbox-filter-ma-don"]').attributes("aria-invalid")).toBeUndefined();
  expect(wrapper.find('[data-testid="outbox-filter-not-applied"]').exists()).toBe(false);
});

it("treats a blank Mã đơn as no filter", async () => {
  const wrapper = await openView();
  await submitMaDon(wrapper, "");
  expect(api.list).toHaveBeenLastCalledWith({ page: 1, size: 20 });
  expect(wrapper.find('[data-testid="outbox-ma-don-error"]').exists()).toBe(false);
});

it("rejects a number input holding text the browser cannot parse instead of dropping it silently", async () => {
  const wrapper = await openView();
  const input = wrapper.get('[data-testid="outbox-filter-ma-don"]');
  Object.defineProperty(input.element, "validity", { value: { badInput: true }, configurable: true });
  await wrapper.get('[data-testid="outbox-filter-form"]').trigger("submit");
  await flushPromises();
  expect(api.list).toHaveBeenCalledTimes(1);
  expect(wrapper.get('[data-testid="outbox-ma-don-error"]').text()).toContain("số nguyên dương");
});

it("clears the Mã đơn error and the not-applied notice once a valid filter is applied", async () => {
  const wrapper = await openView();
  await submitMaDon(wrapper, "0");
  expect(wrapper.find('[data-testid="outbox-filter-not-applied"]').exists()).toBe(true);
  await wrapper.get('[data-testid="outbox-filter-ma-don"]').setValue("7");
  // the error follows the input, but the table is still the previous result until the filter is submitted
  expect(wrapper.find('[data-testid="outbox-ma-don-error"]').exists()).toBe(false);
  expect(wrapper.find('[data-testid="outbox-filter-not-applied"]').exists()).toBe(true);
  await wrapper.get('[data-testid="outbox-filter-form"]').trigger("submit");
  await flushPromises();
  expect(api.list).toHaveBeenLastCalledWith({ maDon: 7, page: 1, size: 20 });
  expect(wrapper.find('[data-testid="outbox-filter-not-applied"]').exists()).toBe(false);
});

it("clears the Mã đơn error and notice with Xóa lọc", async () => {
  const wrapper = await openView();
  await submitMaDon(wrapper, "-1");
  await wrapper.findAll("button").find((button) => button.text() === "Xóa lọc").trigger("click");
  await flushPromises();
  expect(wrapper.find('[data-testid="outbox-ma-don-error"]').exists()).toBe(false);
  expect(wrapper.find('[data-testid="outbox-filter-not-applied"]').exists()).toBe(false);
  expect(wrapper.get('[data-testid="outbox-filter-ma-don"]').element.value).toBe("");
});

it("keeps the date error and the Mã đơn error independent when both are wrong", async () => {
  const wrapper = await openView();
  await wrapper.get('[data-testid="outbox-filter-ma-don"]').setValue("0");
  await submitDates(wrapper, "2026-12-10", "2026-12-01");
  expect(api.list).toHaveBeenCalledTimes(1);
  expect(wrapper.get('[data-testid="outbox-ma-don-error"]').exists()).toBe(true);
  expect(wrapper.get('[data-testid="outbox-filter-error"]').text()).toContain("trước hoặc bằng");
  expect(wrapper.get('[data-testid="outbox-filter-ma-don"]').attributes("aria-invalid")).toBe("true");
  expect(wrapper.get('[data-testid="outbox-filter-to"]').attributes("aria-invalid")).toBe("true");
});

it("maps a server maDon validation error to the Mã đơn field, keeps rows and reverts the applied filters", async () => {
  api.list.mockResolvedValue(page([dead, sent], 1, 45));
  const wrapper = await openView();
  api.list.mockRejectedValueOnce({
    success: false, errorCode: "VALIDATION_FAILED", message: "Tham số truy vấn không hợp lệ.",
    errors: [{ field: "maDon", message: "maDon phải là số nguyên dương." }],
  });
  await submitMaDon(wrapper, "5");
  const input = wrapper.get('[data-testid="outbox-filter-ma-don"]');
  expect(wrapper.get('[data-testid="outbox-ma-don-error"]').text()).toContain("maDon phải là số nguyên dương.");
  expect(input.attributes("aria-invalid")).toBe("true");
  expect(wrapper.get('[data-testid="outbox-filter-to"]').attributes("aria-invalid")).toBeUndefined();
  expect(wrapper.find('[data-testid="outbox-filter-error"]').exists()).toBe(false);
  expect(wrapper.get('[data-testid="outbox-filter-not-applied"]').text()).toContain("chưa được áp dụng");
  expect(wrapper.findAll("tbody tr")).toHaveLength(2);
  expect(wrapper.find('[data-testid="outbox-list-error"]').exists()).toBe(false);
  await wrapper.get('button[aria-label="Trang sau"]').trigger("click");
  expect(api.list).toHaveBeenLastCalledWith({ page: 2, size: 20 });
});

it("shows a server rejection of an unrelated field in the general filter message without blaming a date field", async () => {
  const wrapper = await openView();
  api.list.mockRejectedValueOnce({
    success: false, errorCode: "VALIDATION_FAILED", message: "Tham số truy vấn không hợp lệ.",
    errors: [{ field: "loai", message: "loai không hợp lệ." }],
  });
  await wrapper.get('[data-testid="outbox-filter-status"]').setValue("DEAD");
  await wrapper.get('[data-testid="outbox-filter-form"]').trigger("submit");
  await flushPromises();
  expect(wrapper.get('[data-testid="outbox-filter-error"]').text()).toContain("loai không hợp lệ.");
  expect(wrapper.get('[data-testid="outbox-filter-to"]').attributes("aria-invalid")).toBeUndefined();
  expect(wrapper.get('[data-testid="outbox-filter-not-applied"]').exists()).toBe(true);
});

// Phase 6: the reason a DEAD email cannot be retried comes from E65 (`lyDoKhongChoGuiLai`), never from `loiCuoi`.
const blocked = (id, code, extra = {}) => ({ ...dead, id, loai: "REMINDER_24H", choPhepGuiLai: false, lyDoKhongChoGuiLai: code, ...extra });

it.each([
  ["APPOINTMENT_PASSED", "Lịch hẹn đã qua"],
  ["APPOINTMENT_CHANGED", "Lịch hẹn đã thay đổi"],
  ["BOOKING_CANCELLED", "Đơn đã hủy"],
  ["BOOKING_STATE_INVALID", "Trạng thái đơn không phù hợp để gửi lại"],
  ["NEWER_EMAIL_EXISTS", "Đã có email mới hơn cho cùng đơn"],
  ["EMAIL_EXPIRED", "Email quá hạn gửi lại"],
])("shows the Vietnamese reason for %s in the action cell instead of a retry button", async (code, text) => {
  api.list.mockResolvedValue(page([blocked(31, code)]));
  const wrapper = await openView();
  const reason = wrapper.get('[data-testid="outbox-retry-blocked-31"]');
  expect(reason.text()).toContain(text);
  expect(wrapper.find('[data-testid="outbox-retry-31"]').exists()).toBe(false);
  expect(reason.element.closest("td")).toBe(wrapper.get("tbody tr").findAll("td").at(-1).element);
});

it("shows the demo set as Gửi lại / Lịch hẹn đã qua / Lịch hẹn đã thay đổi / Đơn đã hủy from the data alone", async () => {
  api.list.mockResolvedValue(page([
    { ...dead, id: 1, loai: "REMINDER_24H", lyDoKhongChoGuiLai: null },
    blocked(2, "APPOINTMENT_PASSED"), blocked(3, "APPOINTMENT_CHANGED"), blocked(4, "BOOKING_CANCELLED"),
  ]));
  const wrapper = await openView();
  const rows = wrapper.findAll("tbody tr");
  const action = (i) => rows[i].findAll("td").at(-1).text();
  expect(action(0)).toBe("Gửi lại");
  expect(action(1)).toBe("Lịch hẹn đã qua");
  expect(action(2)).toBe("Lịch hẹn đã thay đổi");
  expect(action(3)).toBe("Đơn đã hủy");
});

it("keeps the retry button and shows no reason for a retryable row, and shows no reason for rows without one", async () => {
  api.list.mockResolvedValue(page([{ ...dead, lyDoKhongChoGuiLai: null }, sent, { ...sent, id: 13, trangThai: "PENDING" }]));
  const wrapper = await openView();
  expect(wrapper.find('[data-testid="outbox-retry-11"]').exists()).toBe(true);
  expect(wrapper.find('[data-testid="outbox-retry-blocked-11"]').exists()).toBe(false);
  expect(wrapper.find('[data-testid="outbox-retry-blocked-12"]').exists()).toBe(false);
  expect(wrapper.find('[data-testid="outbox-retry-blocked-13"]').exists()).toBe(false);
});

it("falls back to a generic reason for an unknown code and never uses the last error as the reason", async () => {
  api.list.mockResolvedValue(page([blocked(41, "SOMETHING_NEW", { loiCuoi: "DELIVERY_FAILED" })]));
  const wrapper = await openView();
  const reason = wrapper.get('[data-testid="outbox-retry-blocked-41"]');
  expect(reason.text()).toContain("Không thể gửi lại email này");
  expect(reason.text()).not.toContain("DELIVERY_FAILED");
  expect(reason.text()).not.toContain("SOMETHING_NEW");
});

it("does not invent a reason from loiCuoi when E65 sends none", async () => {
  api.list.mockResolvedValue(page([{ ...dead, id: 51, choPhepGuiLai: false, lyDoKhongChoGuiLai: null }]));
  const wrapper = await openView();
  expect(wrapper.find('[data-testid="outbox-retry-blocked-51"]').exists()).toBe(false);
});

it("keeps the reason visible in the mobile layout (the action cell is not hidden for a blocked row)", async () => {
  api.list.mockResolvedValue(page([blocked(61, "BOOKING_CANCELLED"), sent]));
  const wrapper = await openView();
  const rows = wrapper.findAll("tbody tr");
  expect(rows[0].findAll("td").at(-1).classes()).not.toContain("max-md:hidden");
  expect(rows[1].findAll("td").at(-1).classes()).toContain("max-md:hidden");
});
