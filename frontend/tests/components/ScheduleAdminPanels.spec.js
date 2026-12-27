// @vitest-environment jsdom
import { mount } from "@vue/test-utils";
import { expect, it } from "vitest";
import ShiftApprovalQueue from "@/components/schedule/ShiftApprovalQueue.vue";
import ShiftDetail from "@/components/schedule/ShiftDetail.vue";
import ShiftWindowForm from "@/components/schedule/ShiftWindowForm.vue";

const today = "2026-12-28";
const shift = { maCa: 1, tenCa: "Ca Sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00" };
const inactive = { maCa: 9, tenCa: "Ca đã ngừng", inactive: true };
const shifts = [shift, { ...shift, maCa: 2, tenCa: "Ca Chiều" }, inactive];
const reg = { maDangKy: 11, maNhanVien: 845, ngay: today, maCa: 1, trangThai: "PENDING" };
const stopped = { ...reg, maCa: 9 };
const approved = { ...reg, trangThai: "APPROVED", lyDoDieuChuyen: "Bận học" };
const rejected = [{ ...reg, maDangKy: 12, trangThai: "REJECTED" }];
const detail = (row, extra = {}) => mount(ShiftDetail, {
  props: { reg: row, shift, shifts, slot: null, coworkers: [], canApprove: true, ...extra },
});
const queue = (regs, extra = {}) => mount(ShiftApprovalQueue, {
  props: { regs, rejected, shifts, uncovered: [{ ngay: today, maCa: 1, slotDaDat: 3 }], ...extra },
});

it("shows demand, hides IDs and keeps rejected rows read-only even with no pending requests", async () => {
  const q = queue([reg]);
  expect(q.text()).toContain("3 bé đã đặt, chưa ai được duyệt");
  expect(q.text()).toContain("Nhân viên");
  expect(q.text()).not.toContain("845");
  await q.get('[data-testid="approve-11"]').trigger("click");
  expect(q.emitted("approve")).toEqual([[reg]]);
  await q.setProps({ regs: [] });
  const list = q.get("details");
  expect(list.element.open).toBe(false);
  expect(list.text()).toContain("Đã từ chối (1)");
  expect(list.find("button").exists()).toBe(false);
  await q.setProps({ failed: true });
  expect(q.text()).toContain("Chưa tải được danh sách chờ duyệt");
  expect(q.get("button").text()).toBe("Tải lại");
  await q.get("button").trigger("click");
  expect(q.emitted("retry")).toHaveLength(1);
});

it("AC19 stopped shift allows rejection and cancellation only", async () => {
  const q = queue([stopped]);
  expect(q.text()).toContain("ca đã ngừng");
  expect(q.find('[data-testid="approve-11"]').exists()).toBe(false);
  await q.get('[data-testid="reject-11"]').trigger("click");
  expect(q.emitted("reject")).toEqual([[stopped]]);
  const panel = detail(stopped, { shift: inactive });
  expect(panel.text()).toContain("Từ chối");
  expect(panel.text()).toContain("Hủy yêu cầu");
  expect(panel.text()).not.toContain("Duyệt ca");
});

it("pending detail separates uncommon cancellation and handles a removed registration", async () => {
  const panel = detail(reg);
  expect(panel.text()).toContain("Duyệt ca");
  expect(panel.text()).toContain("Từ chối");
  expect(panel.get("details").element.open).toBe(false);
  expect(panel.get("details").text()).toContain("Hủy yêu cầu");
  expect(panel.text()).not.toContain("Chuyển ca");
  await panel.setProps({ reg: null });
  expect(panel.text()).toContain("Ca này không còn trong lịch.");
});

it("AC15 validates transfers and preserves edits only for the same registration", async () => {
  const panel = detail(approved);
  expect(panel.text()).toContain("Bận học");
  expect(panel.text()).toContain("Hủy ca này");
  expect(panel.text()).not.toMatch(/Duyệt|bé đã đặt/);
  await panel.get('[data-testid="open-transfer-11"]').trigger("click");
  const form = panel.get("form");
  expect(form.text()).not.toContain("Ca đã ngừng");
  for (const [id, reason] of [["1", "Bận"], ["2", ""], ["2", "   "], ["2", "a".repeat(1001)]]) {
    await form.get("select").setValue(id);
    await form.get("textarea").setValue(reason);
    expect(form.get("button[type=submit]").element.disabled).toBe(true);
    await form.trigger("submit");
    expect(panel.emitted("transfer")).toBeUndefined();
  }
  await form.get("textarea").setValue("  Bận  ");
  await panel.setProps({ reg: { ...approved, soPetDuocGan: 2 } });
  expect(form.get("textarea").element.value).toBe("  Bận  ");
  await form.trigger("submit");
  expect(panel.emitted("transfer")).toEqual([[{ maDangKy: 11, ngay: today, maCa: 2, lyDo: "Bận" }]]);
  await panel.setProps({ reg: { ...approved, maDangKy: 12 } });
  expect(panel.find("form").exists()).toBe(false);
  await panel.get('[data-testid="open-transfer-12"]').trigger("click");
  expect(panel.get("textarea").element.value).toBe("");
});

it("window form describes invalid ranges, submits Vietnam times and locks controls", async () => {
  const panel = mount(ShiftWindowForm, { props: { today } });
  const [from, to, start, end] = panel.findAll("input");
  expect([from, to].map(i => i.element.value)).toEqual(["2027-01-04", "2027-01-10"]);
  await to.setValue(today);
  await end.setValue(start.element.value);
  await panel.get("form").trigger("submit");
  for (const field of [to, end]) expect(panel.get("#" + field.attributes("aria-describedby")).text()).toBeTruthy();
  expect(panel.emitted("submit")).toBeUndefined();
  await to.setValue("2027-01-10");
  await end.setValue("2027-01-02T18:00");
  await panel.get("form").trigger("submit");
  expect(panel.emitted("submit")).toEqual([[{ tuNgay: "2027-01-04", denNgay: "2027-01-10",
    moAt: "2026-12-28T08:00:00+07:00", dongAt: "2027-01-02T18:00:00+07:00" }]]);
  await panel.setProps({ locked: true });
  expect(panel.findAll("input,button").every(el => el.element.disabled)).toBe(true);
});
