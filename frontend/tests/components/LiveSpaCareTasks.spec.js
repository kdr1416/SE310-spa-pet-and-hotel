// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { beforeEach, expect, it, vi } from "vitest";
const api = vi.hoisted(() => ({
  listCareTasks: vi.fn(),
  getWorkspace: vi.fn(),
  performCareAction: vi.fn(),
  addCareLog: vi.fn(),
  actExtraService: vi.fn(),
  completeComboComponent: vi.fn(),
}));
vi.mock("../../src/services/api/bookingService", () => ({ bookingService: api }));
import { useAuthStore } from "../../src/stores/auth";
import View from "../../src/components/care/LiveSpaCareTasks.vue";
let pinia;
const pet = (state = "WAITING") => ({ maNhanVienPhuTrach: 72, maChiTietDon: 301, tenThuCung: "Milo", trangThai: state, canNangChot: 4, dichVu: [{ tenDichVu: "Tắm", maDichVu: 8 }], nhatKy: [] });
beforeEach(() => {
  vi.setSystemTime(new Date("2026-12-28T05:00:00Z")); // dữ liệu mẫu có ngày cố định
  vi.resetAllMocks(); pinia = createPinia(); setActivePinia(pinia);
  useAuthStore().user = { maNhanVien: 72, vaiTro: "STAFF", isActive: true, quyen: ["CARE_UPDATE", "PHOTO_UPLOAD"] };
  api.listCareTasks.mockResolvedValue({ success: true, data: { items: [pet()], trang: 1, kichThuocTrang: 20, tongSo: 101 } });
  api.performCareAction.mockResolvedValue({ success: true, data: pet("IN_PROGRESS") });
  api.addCareLog.mockResolvedValue({ success: true, data: {} });
});
const testDialogStub = {
  Dialog: {
    name: "Dialog",
    props: ["visible", "header", "closable", "closeOnEscape"],
    template: '<div v-if="visible" data-testid="dialog-stub"><p>{{ header }}</p><slot/></div>',
  },
};
async function open() { const wrapper = mount(View, { global: { plugins: [pinia], stubs: testDialogStub } }); await flushPromises(); await wrapper.get('[data-testid="open-301"]').trigger("click"); return wrapper; }
it("uses E38 for care-only Staff and sends explicit pet action without a parent booking ID", async () => {
  const wrapper = await open();
  expect(wrapper.text()).toContain("101"); expect(api.getWorkspace).not.toHaveBeenCalled();
  await wrapper.get('[data-testid="act-start-301"]').trigger("click"); await flushPromises();
  expect(api.performCareAction).toHaveBeenCalledWith(expect.objectContaining({ maChiTietDon: 301, hanhDong: "START", requestId: expect.any(String) }));
  expect(api.performCareAction.mock.calls[0][0].bookingId).toBeUndefined();
});
it("requires a PAUSE reason and a positive READY photo; logs remain separate commands", async () => {
  api.listCareTasks.mockResolvedValue({ success: true, data: { items: [pet("IN_PROGRESS")], trang: 1, kichThuocTrang: 20, tongSo: 1 } });
  const wrapper = await open();
  await wrapper.get('[data-testid="act-pause-301"]').trigger("click");
  await wrapper.get('[data-testid="action-form"]').trigger("submit"); await flushPromises();
  expect(api.performCareAction).not.toHaveBeenCalled();
  await wrapper.get('[data-testid="action-form"] button[type=submit] + button').trigger("click");
  await wrapper.get('[data-testid="act-ready-301"]').trigger("click");
  await wrapper.get('[data-testid="action-form"]').trigger("submit"); await flushPromises();
  expect(api.performCareAction).not.toHaveBeenCalled();
  await wrapper.get('[data-testid="log-note"]').setValue("Bé bình tĩnh");
  await wrapper.get('[data-testid="log-form"]').trigger("submit"); await flushPromises();
  expect(api.addCareLog).toHaveBeenCalledWith(expect.objectContaining({ maChiTietDon: 301, ghiChu: "Bé bình tĩnh", requestId: expect.any(String) }));
  expect(api.performCareAction).not.toHaveBeenCalled();
});
it("retains the selected snapshot and command after an uncertain result", async () => {
  const wrapper = await open();
  api.performCareAction.mockRejectedValueOnce({ message: "Mất kết nối" });
  await wrapper.get('[data-testid="act-start-301"]').trigger("click"); await flushPromises();
  const first = api.performCareAction.mock.calls[0][0];
  await wrapper.get('[data-testid="care-retry"]').trigger("click"); await flushPromises();
  expect(api.performCareAction.mock.calls[1][0].requestId).toBe(first.requestId);
});
it("clears a previous photo after an invalid replacement and clears selection on account switch", async () => {
  api.listCareTasks.mockResolvedValue({ success: true, data: { items: [pet("IN_PROGRESS")], trang: 1, kichThuocTrang: 20, tongSo: 1 } });
  const wrapper = await open(); await wrapper.get('[data-testid="act-ready-301"]').trigger("click");
  const input = wrapper.get('[data-testid="ready-photo-input"]');
  Object.defineProperty(input.element, "files", { value: [new File(["valid"], "ready.jpg", { type: "image/jpeg" })], configurable: true }); await input.trigger("change");
  Object.defineProperty(input.element, "files", { value: [new File(["invalid"], "bad.txt", { type: "text/plain" })], configurable: true }); await input.trigger("change");
  await wrapper.get('[data-testid="action-form"]').trigger("submit"); await flushPromises(); expect(api.performCareAction).not.toHaveBeenCalled();
  useAuthStore().user = { maNhanVien: 73, vaiTro: "STAFF", isActive: true, quyen: ["CARE_UPDATE"] }; await flushPromises();
  expect(wrapper.find('[data-testid="action-form"]').exists()).toBe(false);
});

it("sends maNgoaiLeAnh when READY has photo-exception-id and no photo (P2-60-03, COR-W1-15)", async () => {
  api.listCareTasks.mockResolvedValue({ success: true, data: { items: [pet("IN_PROGRESS")], trang: 1, kichThuocTrang: 20, tongSo: 1 } });
  api.performCareAction.mockResolvedValue({ success: true, data: pet("READY") });
  const wrapper = await open();
  await wrapper.get('[data-testid="act-ready-301"]').trigger("click");
  await wrapper.get('[data-testid="photo-exception-toggle"]').trigger("click");
  await wrapper.get('[data-testid="photo-exception-id"]').setValue("45");
  await wrapper.get('[data-testid="action-form"]').trigger("submit");
  await flushPromises();
  expect(api.performCareAction).toHaveBeenCalledTimes(1);
  expect(api.performCareAction).toHaveBeenCalledWith(
    expect.objectContaining({ maChiTietDon: 301, hanhDong: "READY", maNgoaiLeAnh: 45 }),
  );
  expect(api.performCareAction.mock.calls[0][0].anhThanhPham).toBeUndefined();
});

it("prioritizes uploaded photo over photo-exception-id when both are present on READY (P2-60-03)", async () => {
  api.listCareTasks.mockResolvedValue({ success: true, data: { items: [pet("IN_PROGRESS")], trang: 1, kichThuocTrang: 20, tongSo: 1 } });
  api.performCareAction.mockResolvedValue({ success: true, data: pet("READY") });
  const wrapper = await open();
  await wrapper.get('[data-testid="act-ready-301"]').trigger("click");
  await wrapper.get('[data-testid="photo-exception-toggle"]').trigger("click");
  await wrapper.get('[data-testid="photo-exception-id"]').setValue("45");
  const file = new File(["valid"], "ready.jpg", { type: "image/jpeg" });
  const input = wrapper.get('[data-testid="ready-photo-input"]');
  Object.defineProperty(input.element, "files", { value: [file], configurable: true });
  await input.trigger("change");
  await wrapper.get('[data-testid="action-form"]').trigger("submit");
  await flushPromises();
  expect(api.performCareAction).toHaveBeenCalledTimes(1);
  expect(api.performCareAction.mock.calls[0][0].anhThanhPham).toBe(file);
  expect(api.performCareAction.mock.calls[0][0].maNgoaiLeAnh).toBeUndefined();
});

it("blocks READY submission when photo-exception-id is 0 and no photo is uploaded (P2-60-03)", async () => {
  api.listCareTasks.mockResolvedValue({ success: true, data: { items: [pet("IN_PROGRESS")], trang: 1, kichThuocTrang: 20, tongSo: 1 } });
  const wrapper = await open();
  await wrapper.get('[data-testid="act-ready-301"]').trigger("click");
  await wrapper.get('[data-testid="photo-exception-toggle"]').trigger("click");
  await wrapper.get('[data-testid="photo-exception-id"]').setValue("0");
  await wrapper.get('[data-testid="action-form"]').trigger("submit");
  await flushPromises();
  expect(api.performCareAction).not.toHaveBeenCalled();
});

it("resets photo-exception-id when selecting a different pet (P2-60-03)", async () => {
  const pet2 = { ...pet("IN_PROGRESS"), maChiTietDon: 302, tenThuCung: "Bông" };
  api.listCareTasks.mockResolvedValue({ success: true, data: { items: [pet("IN_PROGRESS"), pet2], trang: 1, kichThuocTrang: 20, tongSo: 2 } });
  const wrapper = await open();
  await wrapper.get('[data-testid="act-ready-301"]').trigger("click");
  await wrapper.get('[data-testid="photo-exception-toggle"]').trigger("click");
  await wrapper.get('[data-testid="photo-exception-id"]').setValue("45");
  expect(wrapper.get('[data-testid="photo-exception-id"]').element.value).toBe("45");

  await wrapper.get('[data-testid="open-302"]').trigger("click");
  await wrapper.get('[data-testid="discard-confirm"]').trigger("click");
  await wrapper.get('[data-testid="act-ready-302"]').trigger("click");
  await wrapper.get('[data-testid="photo-exception-toggle"]').trigger("click");
  expect(wrapper.get('[data-testid="photo-exception-id"]').element.value).toBe("");
});

it("E2 never renders trackingCode, copy-tracking, or service price, and renders E38 health/allergy/checkout fields", async () => {
  useAuthStore().user = {
    maNhanVien: 72,
    vaiTro: "STAFF",
    isActive: true,
    quyen: ["CARE_UPDATE", "PHOTO_UPLOAD", "BOOKING_APPROVE", "INVOICE_CREATE"],
  };
  api.listCareTasks.mockResolvedValue({
    success: true,
    data: {
      items: [
        {
          ...pet("IN_PROGRESS"),
          trackingCode: "SECRET99",
          ghiChuSucKhoe: "Da hơi khô",
          ghiChuDiUng: null,
          ngayTraHotel: "2026-12-29",
          dichVu: [{ maDichVuTrongDon: 81, tenDichVu: "Tắm", trangThai: "CHO_THUC_HIEN", giaChot: 350000 }],
        },
      ],
      trang: 1,
      kichThuocTrang: 20,
      tongSo: 1,
    },
  });

  const wrapper = await open();
  expect(api.listCareTasks).toHaveBeenCalledWith(expect.objectContaining({kichThuocTrang:100,trangThai:undefined}));
  expect(wrapper.text()).not.toContain("SECRET99");
  expect(wrapper.text()).not.toContain("350.000");
  expect(wrapper.find('[data-testid="copy-tracking"]').exists()).toBe(false);
  expect(wrapper.get('[data-testid="care-selected-health"]').text()).toContain("Da hơi khô");
  expect(wrapper.get('[data-testid="care-selected-allergy"]').text()).toContain("Chưa ghi nhận");
  expect(wrapper.get('[data-testid="care-selected-checkout"]').text()).toContain("29/12/2026");
  wrapper.unmount();
});

it("FR-003 unmounts BookingNotifications in AppLayout on /staff/care-tasks (no trackingCode or polling)", async () => {
  const { createRouter, createMemoryHistory } = await import("vue-router");
  const AppLayout = (await import("../../src/layouts/AppLayout.vue")).default;

  api.getWorkspace.mockResolvedValue({
    success: true,
    data: {
      bookings: [
        { id: 1, maDon: 1, trackingCode: "PEND1234", trangThai: "PENDING", date: "2026-12-26", khachHang: { tenKhachHang: "Lan" }, thuCung: [] },
      ],
      trang: 1,
      kichThuocTrang: 20,
      tongSo: 1,
    },
  });
  const auth = useAuthStore();
  auth.token = "test-token";
  auth.user = {
    maNhanVien: 72,
    tenNhanVien: "Mixed Staff",
    vaiTro: "STAFF",
    isActive: true,
    dangHoatDong: true,
    quyen: ["CARE_UPDATE", "BOOKING_APPROVE"],
  };
  vi.spyOn(auth, "initAuth").mockResolvedValue(true);

  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: "/", component: { template: "<div>Home</div>" } },
      { path: "/login", component: { template: "<div>Login</div>" } },
      {
        path: "/staff",
        component: AppLayout,
        children: [
          { path: "overview", component: { template: "<div>Overview</div>" }, meta: { title: "Tổng quan" } },
          { path: "bookings", component: { template: "<div>Desk</div>" }, meta: { title: "Lịch hẹn" } },
          { path: "care-tasks", component: View, meta: { title: "Chăm sóc" } },
          { path: "settings", component: { template: "<div>Settings</div>" }, meta: { title: "Tài khoản" } },
        ],
      },
    ],
  });
  await router.push("/staff/bookings");
  await router.isReady();

  const wrapper = mount({ template: "<RouterView />" }, { global: { plugins: [pinia, router] } });
  await flushPromises();
  expect(api.getWorkspace).toHaveBeenCalled();

  const bellButton = wrapper.findAll("button").find((b) => b.text().includes("Đơn mới"));
  expect(bellButton).toBeTruthy();
  await bellButton.trigger("click");
  await flushPromises();
  expect(wrapper.html()).toContain("PEND1234");

  const callsOnDesk = api.getWorkspace.mock.calls.length;
  await router.push("/staff/care-tasks");
  await flushPromises();

  expect(wrapper.html()).not.toContain("PEND1234");
  expect(wrapper.find("#new-bookings").exists()).toBe(false);
  expect(wrapper.findAll("button").some((b) => b.text().includes("Đơn mới"))).toBe(false);
  window.dispatchEvent(new Event("petspa-workspace-updated"));
  await flushPromises();
  expect(api.getWorkspace).toHaveBeenCalledTimes(callsOnDesk);
  wrapper.unmount();
});

it("E18 earlyProof excludes laPhatSinh lines, requires CARE_EARLY_PROOF response, labels proof log, and resets file input", async () => {
  api.listCareTasks.mockResolvedValue({
    success: true,
    data: {
      items: [
        {
          ...pet("IN_PROGRESS"),
          maLoaiPhong: 2,
          dichVu: [
            { maDichVuTrongDon: 401, tenDichVu: "Tắm gốc", trangThai: "CHO_THUC_HIEN", laPhatSinh: false, ngay: "2026-12-26", tenCa: "Ca sáng", thanhPhan: [] },
            { maDichVuTrongDon: 402, tenDichVu: "Cắt móng phát sinh", trangThai: "CHO_THUC_HIEN", laPhatSinh: true, ngay: "2026-12-26", tenCa: "Ca sáng", thanhPhan: [] },
          ],
          nhatKy: [{ maNhatKy: 77, loaiNhatKy: "CARE_EARLY_PROOF", ghiChu: "", ghiNhanAt: "2026-12-26T09:00:00Z" }],
        },
      ],
      trang: 1,
      kichThuocTrang: 20,
      tongSo: 1,
    },
  });
  api.addCareLog
    .mockResolvedValueOnce({ success: true, data: { maNhatKy: 1, loaiNhatKy: "CARE" } })
    .mockResolvedValueOnce({ success: true, data: { maNhatKy: 2, loaiNhatKy: "CARE_EARLY_PROOF" } });

  const wrapper = await open();
  expect(wrapper.get('[data-testid="early-proof-badge"]').text()).toContain("Bằng chứng đón sớm");
  expect(wrapper.text()).toContain("Chứng từ hoàn tất sớm");

  await wrapper.get('[data-testid="early-proof-toggle"]').trigger("click");
  expect(wrapper.find('[data-testid="early-done-401"]').exists()).toBe(true);
  expect(wrapper.find('[data-testid="early-done-402"]').exists()).toBe(false);

  const input = wrapper.get('[data-testid="log-photo-input"]');
  Object.defineProperty(input.element, "files", { value: [new File(["img"], "proof.jpg", { type: "image/jpeg" })], configurable: true });
  await input.trigger("change");
  await wrapper.get('[data-testid="early-done-401"]').setValue(true);
  await wrapper.get('[data-testid="log-form"]').trigger("submit");
  await flushPromises();
  expect(wrapper.text()).toContain("Máy chủ chưa xác nhận bằng chứng đón sớm");
  expect(wrapper.text()).not.toContain("Đã gửi xác nhận đón sớm.");

  await wrapper.get('[data-testid="log-form"]').trigger("submit");
  await flushPromises();
  expect(api.addCareLog).toHaveBeenLastCalledWith(
    expect.objectContaining({ xacNhanHoanTatSom: true, maDichVuDaLam: [401] }),
  );
  expect(wrapper.text()).toContain("Đã gửi xác nhận đón sớm.");
  expect(input.element.value).toBe("");
  wrapper.unmount();
});

it("P2 hides early-proof checkbox for Spa-only pet and shows it for Hotel pet", async () => {
  const spaOnlyPet = { ...pet("IN_PROGRESS"), maChiTietDon: 301, tenThuCung: "Milo Spa", maLoaiPhong: null };
  const hotelPet = { ...pet("IN_PROGRESS"), maChiTietDon: 302, tenThuCung: "Bông Hotel", maLoaiPhong: 4 };
  api.listCareTasks.mockResolvedValue({
    success: true,
    data: { items: [spaOnlyPet, hotelPet], trang: 1, kichThuocTrang: 20, tongSo: 2 },
  });

  const wrapper = await open();
  expect(wrapper.find('[data-testid="early-proof-toggle"]').exists()).toBe(false);

  await wrapper.get('[data-testid="open-302"]').trigger("click");
  expect(wrapper.find('[data-testid="early-proof-toggle"]').exists()).toBe(true);
  wrapper.unmount();
});

it("P1 clears selected pet and sensitive health/allergy info immediately on 403 FORBIDDEN even when subsequent reload fails", async () => {
  const sensitivePet = {
    ...pet("IN_PROGRESS"),
    ghiChuSucKhoe: "Tiền sử động kinh cần theo dõi sát",
    ghiChuDiUng: "Dị ứng kháng sinh nhóm Beta",
  };
  api.listCareTasks
    .mockResolvedValueOnce({ success: true, data: { items: [sensitivePet], trang: 1, kichThuocTrang: 20, tongSo: 1 } })
    .mockRejectedValueOnce({ errorCode: "TEMPORARY_FAILURE", message: "Mất kết nối mạng khi tải lại" });
  api.performCareAction.mockRejectedValueOnce({
    status: 403,
    errorCode: "FORBIDDEN",
    message: "Bạn không còn phụ trách thú cưng này.",
  });

  const wrapper = await open();
  expect(wrapper.text()).toContain("Tiền sử động kinh cần theo dõi sát");
  expect(wrapper.text()).toContain("Dị ứng kháng sinh nhóm Beta");

  await wrapper.get('[data-testid="act-pause-301"]').trigger("click");
  await wrapper.get('[data-testid="action-form"] textarea').setValue("Tạm nghỉ");
  await wrapper.get('[data-testid="action-form"]').trigger("submit");
  await flushPromises();

  expect(api.performCareAction).toHaveBeenCalledTimes(1);
  expect(wrapper.find('[data-testid="action-form"]').exists()).toBe(false);
  expect(wrapper.text()).not.toContain("Tiền sử động kinh cần theo dõi sát");
  expect(wrapper.text()).not.toContain("Dị ứng kháng sinh nhóm Beta");
  wrapper.unmount();
});

it("P1 allows retrying timed-out E21 actExtraService with exact same requestId while locking other actions", async () => {
  const multiSvcPet = {
    ...pet("IN_PROGRESS"),
    dichVu: [
      { maDichVuTrongDon: 501, tenDichVu: "Tắm sấy", trangThai: "CHO_THUC_HIEN", laPhatSinh: true, thanhPhan: [] },
      { maDichVuTrongDon: 502, tenDichVu: "Cắt móng", trangThai: "CHO_THUC_HIEN", laPhatSinh: true, thanhPhan: [] },
    ],
  };
  api.listCareTasks.mockResolvedValue({
    success: true,
    data: { items: [multiSvcPet], trang: 1, kichThuocTrang: 20, tongSo: 1 },
  });
  api.actExtraService
    .mockRejectedValueOnce({ errorCode: "TEMPORARY_FAILURE", message: "Timeout E21" })
    .mockResolvedValueOnce({ success: true, data: {} });

  const wrapper = await open();
  await wrapper.get('[data-testid="complete-extra-501"]').trigger("click");
  await flushPromises();

  expect(api.actExtraService).toHaveBeenCalledTimes(1);
  const firstPayload = api.actExtraService.mock.calls[0][0];
  expect(firstPayload).toMatchObject({ maDichVuTrongDon: 501, hanhDong: "COMPLETE", requestId: expect.any(String) });

  // Only the explicit retry button can resend this command.
  expect(wrapper.get('[data-testid="care-retry"]').attributes("disabled")).toBeUndefined();
  expect(wrapper.get('[data-testid="care-retry"]').text()).toContain("Thử lại");
  expect(wrapper.get('[data-testid="complete-extra-502"]').attributes("disabled")).toBeDefined();
  expect(wrapper.get('[data-testid="act-pause-301"]').attributes("disabled")).toBeDefined();
  expect(wrapper.get('[data-testid="log-form"] button').attributes("disabled")).toBeDefined();

  // Retry reuses exact same requestId and payload
  await wrapper.get('[data-testid="care-retry"]').trigger("click");
  await flushPromises();
  expect(api.actExtraService).toHaveBeenCalledTimes(2);
  expect(api.actExtraService.mock.calls[1][0]).toEqual(firstPayload);
  expect(wrapper.text()).toContain("Đã hoàn tất Tắm sấy.");
  wrapper.unmount();
});

it("P1 allows retrying timed-out E61 completeComboComponent with exact same requestId while locking other actions", async () => {
  const comboPet = {
    ...pet("IN_PROGRESS"),
    dichVu: [
      {
        maDichVuTrongDon: 601,
        maCombo: 3,
        tenDichVu: "Combo Spa",
        trangThai: "CHO_THUC_HIEN",
        thanhPhan: [
          { maThanhPhan: 701, tenDichVu: "Tắm", trangThai: "CHO_THUC_HIEN" },
          { maThanhPhan: 702, tenDichVu: "Sấy", trangThai: "CHO_THUC_HIEN" },
        ],
      },
    ],
  };
  api.listCareTasks.mockResolvedValue({
    success: true,
    data: { items: [comboPet], trang: 1, kichThuocTrang: 20, tongSo: 1 },
  });
  api.completeComboComponent
    .mockRejectedValueOnce({ errorCode: "TEMPORARY_FAILURE", message: "Timeout E61" })
    .mockResolvedValueOnce({ success: true, data: {} });

  const wrapper = await open();
  await wrapper.get('[data-testid="complete-comp-701"]').trigger("click");
  await flushPromises();

  expect(api.completeComboComponent).toHaveBeenCalledTimes(1);
  const firstPayload = api.completeComboComponent.mock.calls[0][0];
  expect(firstPayload).toMatchObject({ maDichVuTrongDon: 601, maThanhPhan: 701, requestId: expect.any(String) });

  // Only the explicit retry button can resend this command.
  expect(wrapper.get('[data-testid="care-retry"]').attributes("disabled")).toBeUndefined();
  expect(wrapper.get('[data-testid="care-retry"]').text()).toContain("Thử lại");
  expect(wrapper.get('[data-testid="complete-comp-702"]').attributes("disabled")).toBeDefined();
  expect(wrapper.get('[data-testid="act-pause-301"]').attributes("disabled")).toBeDefined();
  expect(wrapper.get('[data-testid="log-form"] button').attributes("disabled")).toBeDefined();

  // Retry reuses exact same requestId and payload
  await wrapper.get('[data-testid="care-retry"]').trigger("click");
  await flushPromises();
  expect(api.completeComboComponent).toHaveBeenCalledTimes(2);
  expect(api.completeComboComponent.mock.calls[1][0]).toEqual(firstPayload);
  expect(wrapper.text()).toContain("Đã hoàn tất bước Tắm.");
  wrapper.unmount();
});
import { afterEach } from "vitest";
import { enableAutoUnmount } from "@vue/test-utils";
enableAutoUnmount(afterEach);
afterEach(() => { vi.useRealTimers(); vi.unstubAllGlobals() });
const byId = (w,id) => w.get('[data-testid="'+id+'"]');
const click = async (w,id) => { await byId(w,id).trigger("click"); await flushPromises() };
const page = items => ({success:true,data:{items,trang:1,kichThuocTrang:100,tongSo:items.length}});
const row = (id,more={}) => ({...pet(),maChiTietDon:id,tenThuCung:"Bé "+id,
  dichVu:[{tenDichVu:"Tắm",ngay:"2026-12-28",tenCa:id===1?"Ca sáng":"Ca chiều"}],...more});
async function screen(items,options={}) {
  if(items) api.listCareTasks.mockResolvedValue(page(items));
  const w=mount(View,{attachTo:document.body,global:{plugins:[pinia],...options}});
  await flushPromises();
  return w;
}
function clock() {
  vi.useFakeTimers({toFake:["Date","setInterval","clearInterval"]});
  vi.setSystemTime(new Date("2026-12-28T16:59:50Z"));
}
it("AC2 AC3 AC4 AC11 qua nửa đêm Việt Nam, trễ trước, chăm riêng không phí",async()=>{
  clock();
  const chamSocRieng={viec:["UONG_THUOC"],phiMoiDem:50000};
  const w=await screen([row(1),row(2,{maLoaiPhong:1,ngayTraHotel:"2026-12-30",chamSocRieng,
    dichVu:[{ngay:"2026-12-29",tenCa:"Ca sáng"}]}),row(3,{dichVu:[{ngay:"2026-12-26"}]}),
    row(4,{trangThai:"PAUSED",chamSocRieng,nhatKy:[{loaiNhatKy:"CARE_PAUSE",ghiChu:"Lông rối nặng"}]})]);
  const stay=byId(w,"care-group-STAYING").text();
  expect(stay).toContain("Uống thuốc");
  expect(stay).not.toMatch(/Quá hạn|Trễ từ/);
  expect(byId(w,"care-group-PAUSED").text()).toContain("Đang dừng vì: Lông rối nặng");
  expect(byId(w,"care-group-PAUSED").text()).toContain("Uống thuốc");
  expect(w.text()).not.toMatch(/50\.?000/);
  expect(byId(w,"care-group-WAITING").findAll("article")[0].text()).toContain("Trễ từ 26/12");
  await vi.advanceTimersByTimeAsync(60000);
  expect(byId(w,"care-group-WAITING").text()).toContain("Bé 2");
  expect(api.listCareTasks).toHaveBeenCalledTimes(1);
});
it("AC8 khóa trang, không tự tải đến khi thử lại xong",async()=>{
  api.performCareAction.mockRejectedValueOnce(new Error());
  const w=await screen([row(1),row(2)]);
  await click(w,"act-start-1");
  for(const id of ["act-start-2","open-2","shift-all","care-reload"]) expect(byId(w,id).element.disabled).toBe(true);
  document.dispatchEvent(new Event("visibilitychange"));
  expect(api.listCareTasks).toHaveBeenCalledTimes(1);
  await click(w,"care-retry");
  expect(api.performCareAction.mock.calls[1][0]).toEqual(api.performCareAction.mock.calls[0][0]);
});
it("AC8 giữ nguyên file và requestId nhật ký",async()=>{
  api.addCareLog.mockRejectedValueOnce(new Error());
  const w=await open();
  const file=new File(["img"],"test.jpg",{type:"image/jpeg"});
  const input=byId(w,"log-photo-input");
  Object.defineProperty(input.element,"files",{value:[file]});
  await input.trigger("change"); await flushPromises();
  await byId(w,"log-form").trigger("submit"); await flushPromises();
  expect(byId(w,"care-detail-close").element.disabled).toBe(true);
  await click(w,"care-retry");
  expect(api.addCareLog.mock.calls[1][0].anh).toBe(file);
  expect(api.addCareLog.mock.calls[1][0]).toEqual(api.addCareLog.mock.calls[0][0]);
});
it("AC9 403 ngay trên thẻ, xóa trước khi tải lại trả lỗi",async()=>{
  const w=await screen([row(1,{ghiChuDiUng:"Gà",ghiChuSucKhoe:"Ho nhẹ"}),row(2)]);
  expect(w.text()).toContain("Ho nhẹ");
  let reject;
  api.listCareTasks.mockImplementationOnce(()=>new Promise((_,r)=>reject=r));
  api.performCareAction.mockRejectedValueOnce({status:403});
  await click(w,"act-start-1");
  expect(w.text()).not.toMatch(/Bé 1|Gà|Ho nhẹ/);
  reject(new Error("Lỗi tải")); await flushPromises();
  expect(w.text()).toContain("Bạn chỉ thao tác được trong ca đã duyệt và với bé được giao cho mình.");
  expect(w.text()).not.toMatch(/Bé 1|Gà|Ho nhẹ/);
  expect(w.text()).toContain("Bé 2");
});
it("lọc ca không giấu bé tới ngày trả, vẫn thoát được khi hết ca",async()=>{
  clock();
  const w=await screen([row(1),row(2),row(3,{maLoaiPhong:1,ngayTraHotel:"2026-12-28",dichVu:[]})]);
  await click(w,"shift-Ca sáng");
  expect(w.text()).toContain("Bé 3");
  api.listCareTasks.mockResolvedValue(page([row(2)]));
  await click(w,"care-reload");
  expect(w.text()).toContain("Ca này chưa có bé nào.");
  await click(w,"shift-all");
  expect(w.text()).toContain("Bé 2");
});
it("lỗi tải khác danh sách trống",async()=>{
  api.listCareTasks.mockRejectedValueOnce(new Error("Lỗi đọc"));
  const w=await screen();
  expect(w.text()).toContain("Lỗi đọc");
  expect(w.text()).not.toContain("Chưa có bé nào");
  await click(w,"care-reload");
  expect(w.text()).toContain("Milo");
});
it("đổi tab, sự kiện cập nhật, một form và bảo vệ nháp",async()=>{
  clock();
  const w=await screen([row(1,{trangThai:"IN_PROGRESS"}),row(2,{trangThai:"IN_PROGRESS"})]);
  const refresh=async()=>{document.dispatchEvent(new Event("visibilitychange"));await flushPromises();
    window.dispatchEvent(new Event("petspa-workspace-updated"));await flushPromises()};
  await refresh();
  expect(api.listCareTasks).toHaveBeenCalledTimes(3);
  await click(w,"act-pause-1");await click(w,"act-ready-2");
  expect(w.findAll("form")).toHaveLength(1);
  await refresh();
  expect(api.listCareTasks).toHaveBeenCalledTimes(3);
  // Mở bé 1 đóng form trống của bé 2, nên lần tải đang hoãn chạy bù.
  await click(w,"open-1");
  expect(w.find("form[data-testid=action-form]").exists()).toBe(false);
  expect(api.listCareTasks).toHaveBeenCalledTimes(4);
  await byId(w,"log-note").setValue("nháp");
  await refresh();
  expect(api.listCareTasks).toHaveBeenCalledTimes(4);
  expect(byId(w,"log-note").element.value).toBe("nháp");
});
it("đổi tài khoản bỏ lệnh đang chờ",async()=>{
  let fail;
  api.performCareAction.mockImplementationOnce(()=>new Promise((_,reject)=>fail=reject));
  const w=await screen([row(1)]);
  await click(w,"open-1"); await click(w,"act-start-1");
  useAuthStore().user={maNhanVien:73,vaiTro:"STAFF",isActive:true,quyen:["CARE_UPDATE"]};
  fail(new Error("lỗi cũ"));await flushPromises();
  expect(w.text()).not.toMatch(/Bé 1|lỗi cũ|Phiên thao tác/);
  expect(w.find("form").exists()).toBe(false);
});
it("Admin xem tất cả và Esc trả focus",async()=>{
  useAuthStore().user.vaiTro="ADMIN";
  const w=await screen([row(1,{tenNhanVienPhuTrach:"KTV Minh"})]);
  expect(byId(w,"care-card-1").text()).toContain("KTV Minh");
  await click(w,"open-1");
  await w.get("h2[tabindex]").trigger("keydown",{key:"Escape"});
  await flushPromises();
  expect(document.activeElement).toBe(byId(w,"open-1").element);
});
it("Dialog hẹp khóa đóng kể cả Esc khi chưa rõ",async()=>{
  vi.stubGlobal("matchMedia",()=>({matches:false}));
  const w=await screen([row(1)],{stubs:{Dialog:{name:"Dialog",props:["visible","closable","closeOnEscape"],template:'<div v-if="visible"><slot/></div>'}}});
  await click(w,"open-1");
  api.addCareLog.mockRejectedValueOnce(new Error());
  await byId(w,"log-note").setValue("a");
  await byId(w,"log-form").trigger("submit"); await flushPromises();
  expect(w.getComponent({name:"Dialog"}).props()).toMatchObject({closable:false,closeOnEscape:false});
  expect(byId(w,"care-detail-close").element.disabled).toBe(true);
});
const hotel = (more={}) => row(3,{maLoaiPhong:1,ngayTraHotel:"2026-12-30",
  dichVu:[{ngay:"2026-12-29",tenCa:"Ca chiều",maDichVuTrongDon:33,tenDichVu:"Tắm"}],...more});
it("AC8 qua nửa đêm thẻ bị lọc vẫn thử lại được trong chi tiết",async()=>{
  clock();
  const w=await screen([row(1),row(2),hotel()]);
  await click(w,"shift-Ca sáng");
  await click(w,"open-3");
  api.performCareAction.mockRejectedValueOnce(new Error());
  await click(w,"act-start-3");
  await vi.advanceTimersByTimeAsync(60000);
  expect(w.find("[data-testid=care-card-3]").exists()).toBe(false);
  await click(w,"care-retry");
  expect(api.performCareAction.mock.calls[1][0]).toEqual(api.performCareAction.mock.calls[0][0]);
});
it("không tích bước cuối làm mất nháp tạm dừng",async()=>{
  clock();
  const w=await screen([hotel({trangThai:"IN_PROGRESS",dichVu:[{...hotel().dichVu[0],ngay:"2026-12-28"}]})]);
  await click(w,"act-pause-3");
  await byId(w,"pause-note").setValue("chờ");
  expect(byId(w,"complete-extra-33").element.disabled).toBe(true);
  expect(byId(w,"pause-note").element.value).toBe("chờ");
  await byId(w,"pause-note").trigger("keydown",{key:"Escape"});
  expect(byId(w,"complete-extra-33").element.disabled).toBe(false);
});
it("AC13 Esc tìm lại nút mở khi bé đổi nhóm",async()=>{
  clock();
  const w=await screen([hotel()]);
  await click(w,"open-3");
  api.listCareTasks.mockResolvedValue(page([hotel({trangThai:"IN_PROGRESS"})]));
  await click(w,"act-start-3");
  await click(w,"act-pause-3");
  await byId(w,"pause-note").setValue("chờ");
  api.listCareTasks.mockResolvedValue(page([hotel({trangThai:"PAUSED"})]));
  await byId(w,"action-form").trigger("submit"); await flushPromises();
  await byId(w,"care-detail-close").trigger("keydown",{key:"Escape"});await flushPromises();
  expect(document.activeElement).toBe(byId(w,"open-3").element);
});
it("AC6 AC13 trả focus về đúng nút đón sớm",async()=>{
  clock();
  const w=await screen([hotel({trangThai:"IN_PROGRESS",dichVu:[{...hotel().dichVu[0],ngay:"2026-12-28"}]})]);
  byId(w,"early-open").element.focus();
  await click(w,"early-open");
  expect(w.get("details").element.open).toBe(true);
  await byId(w,"early-proof-toggle").trigger("keydown",{key:"Escape"});await flushPromises();
  expect(document.activeElement).toBe(byId(w,"early-open").element);
});
it("qua nửa đêm giữ lý do tạm dừng đang nhập trong chi tiết",async()=>{
  clock();
  const w=await screen([hotel({trangThai:"IN_PROGRESS"})]);
  await click(w,"open-3");
  await click(w,"act-pause-3");
  await byId(w,"pause-note").setValue("giữ nháp");
  await vi.advanceTimersByTimeAsync(60000);
  expect(w.findAll("textarea[data-testid=pause-note]")).toHaveLength(1);
  expect(w.get("aside [data-testid=pause-note]").element.value).toBe("giữ nháp");
});
it("A1 INVALID_TRANSITION hiện lỗi qua notice khi bé thành dòng gọn READY hoặc STAYING và chi tiết đóng",async()=>{
  clock();
  api.listCareTasks
    .mockResolvedValueOnce(page([row(1,{trangThai:"WAITING"})]))
    .mockResolvedValueOnce(page([row(1,{trangThai:"READY"})]));
  api.performCareAction.mockRejectedValueOnce({errorCode:"INVALID_TRANSITION",message:"Bé đã sang chờ bàn giao."});
  const w=await screen();
  await click(w,"act-start-1");
  expect(w.get('[role="alert"]').text()).toContain("Bé đã sang chờ bàn giao.");
  w.unmount();

  api.listCareTasks
    .mockResolvedValueOnce(page([hotel({trangThai:"PAUSED"})]))
    .mockResolvedValueOnce(page([hotel({trangThai:"IN_PROGRESS"})]));
  api.performCareAction.mockRejectedValueOnce({errorCode:"INVALID_TRANSITION",message:"Bé đang lưu trú chưa tới lịch."});
  const w2=await screen();
  await click(w2,"act-start-3");
  expect(w2.get('[role="alert"]').text()).toContain("Bé đang lưu trú chưa tới lịch.");
});
it("A2 đổi quyền khi đang đăng nhập tải lại 100 bé trang 1; 403 không lặp vô hạn",async()=>{
  const auth = useAuthStore();
  auth.token = "tok";
  auth.sessionStatus = "ready";
  const w = await screen([row(1)]);
  expect(api.listCareTasks).toHaveBeenCalledTimes(1);
  auth.user = { ...auth.user, quyen: ["CARE_UPDATE"] };
  await flushPromises();
  expect(api.listCareTasks).toHaveBeenCalledTimes(2);
  expect(api.listCareTasks).toHaveBeenLastCalledWith(expect.objectContaining({ kichThuocTrang: 100, trang: 1 }));
  expect(w.text()).toContain("Bé 1");
  w.unmount();

  api.listCareTasks.mockReset();
  api.listCareTasks.mockRejectedValue({ status: 403, errorCode: "FORBIDDEN", message: "Ngoài ca" });
  const w403 = await screen();
  expect(api.listCareTasks).toHaveBeenCalledTimes(1);
  expect(w403.get('[role="alert"]').text()).toContain("Bạn chỉ thao tác được trong ca đã duyệt");
});
it("A5 giữ form khi bấm lại cùng bé; hỏi xác nhận khi đổi bé, đóng chi tiết (cả Esc), đổi lọc, đổi trang; 403/đổi tài khoản xóa ngay",async()=>{
  const items = [row(1,{trangThai:"IN_PROGRESS"}), row(2,{trangThai:"IN_PROGRESS"})];
  api.listCareTasks.mockResolvedValue({ success: true, data: { items, trang: 1, kichThuocTrang: 100, tongSo: 101 } });
  const w = await screen(null, { stubs: testDialogStub });

  await click(w,"act-pause-1");
  await byId(w,"pause-note").setValue("Bé căng thẳng");
  await click(w,"open-1");
  expect(w.text()).not.toContain("Bỏ nội dung đang viết?");
  expect(byId(w,"pause-note").element.value).toBe("Bé căng thẳng");

  await byId(w,"log-note").setValue("Nháp nhật ký");
  const photo = new File(["img"], "keep.jpg", { type: "image/jpeg" });
  const input = byId(w,"log-photo-input");
  Object.defineProperty(input.element, "files", { value: [photo], configurable: true });
  await input.trigger("change"); await flushPromises();

  for (const attempt of [
    () => click(w,"open-2"),
    () => click(w,"care-detail-close"),
    () => w.get("h2[tabindex]").trigger("keydown",{key:"Escape"}),
    () => click(w,"shift-Ca sáng"),
    () => w.findAll("button").find(b => /Sau|Trang sau/.test(b.text())).trigger("click"),
  ]) {
    await attempt();
    await flushPromises();
    expect(w.text()).toContain("Bỏ nội dung đang viết?");
    await click(w,"discard-cancel");
    expect(w.text()).not.toContain("Bỏ nội dung đang viết?");
    expect(byId(w,"log-note").element.value).toBe("Nháp nhật ký");
    expect(w.text()).toContain("keep.jpg");
    expect(byId(w,"shift-all").attributes("aria-pressed")).toBe("true");
  }
  expect(api.listCareTasks).toHaveBeenCalledTimes(1);

  await click(w,"open-2");
  await click(w,"discard-confirm");
  expect(w.get("h2[tabindex]").text()).toBe("Bé 2");

  await byId(w,"log-note").setValue("Sắp mất vì đổi tài khoản");
  useAuthStore().user = { maNhanVien: 73, vaiTro: "STAFF", isActive: true, quyen: ["CARE_UPDATE"] };
  await flushPromises();
  expect(w.text()).not.toContain("Bỏ nội dung đang viết?");
  expect(w.find('[data-testid="log-note"]').exists()).toBe(false);
});
it("A5 403 khi đang viết nháp xóa ngay không hỏi; Dialog hẹp giữ nguyên nháp khi Hủy",async()=>{
  vi.stubGlobal("matchMedia",()=>({matches:false}));
  const w = await screen([row(1,{trangThai:"IN_PROGRESS"}), row(2,{trangThai:"IN_PROGRESS"})], {
    stubs: {
      Dialog: {
        name: "Dialog",
        props: ["visible", "header", "closable", "closeOnEscape"],
        emits: ["update:visible"],
        template: '<div v-if="visible" data-testid="dialog-stub"><p>{{ header }}</p><slot/></div>',
      },
    },
  });
  await click(w,"open-1");
  await byId(w,"log-note").setValue("Đang viết trên điện thoại");
  w.findAllComponents({ name: "Dialog" })[0].vm.$emit("update:visible", false);
  await flushPromises();
  expect(w.text()).toContain("Bỏ nội dung đang viết?");
  await click(w,"discard-cancel");
  expect(byId(w,"log-note").element.value).toBe("Đang viết trên điện thoại");

  api.addCareLog.mockRejectedValueOnce({ status: 403, errorCode: "FORBIDDEN" });
  await byId(w,"log-form").trigger("submit"); await flushPromises();
  expect(w.text()).not.toContain("Bỏ nội dung đang viết?");
  expect(w.find('[data-testid="log-note"]').exists()).toBe(false);
});
it("B2 cập nhật đến lúc đang viết dở sẽ tải bù một lần khi viết xong",async()=>{
  const w = await screen([row(1,{trangThai:"IN_PROGRESS"})]);
  expect(api.listCareTasks).toHaveBeenCalledTimes(1);
  await click(w,"act-pause-1");
  window.dispatchEvent(new Event("petspa-workspace-updated"));
  document.dispatchEvent(new Event("visibilitychange"));
  await flushPromises();
  expect(api.listCareTasks).toHaveBeenCalledTimes(1);
  await w.get('[data-testid="action-form"] button[type=submit] + button').trigger("click");
  await flushPromises();
  expect(api.listCareTasks).toHaveBeenCalledTimes(2);
});
it("Esc trong aside desktop khi đang viết nháp không bubble lên document để làm Dialog xác nhận tự đóng",async()=>{
  const bubbled = vi.fn();
  document.addEventListener("keydown", bubbled);
  try {
    const w = await screen([row(1,{trangThai:"IN_PROGRESS"})], { stubs: testDialogStub });
    await click(w,"open-1");
    await byId(w,"log-note").setValue("Nháp desktop");
    await byId(w,"log-note").trigger("keydown", { key: "Escape", code: "Escape" });
    await flushPromises();
    expect(bubbled).not.toHaveBeenCalled();
    expect(w.text()).toContain("Bỏ nội dung đang viết?");
  } finally {
    document.removeEventListener("keydown", bubbled);
  }
});
it("không gọi E38 hai lần khi mutation phát sự kiện petspa-workspace-updated",async()=>{
  api.performCareAction.mockImplementationOnce(async () => {
    window.dispatchEvent(new Event("petspa-workspace-updated"));
    return { success: true, data: row(1, { trangThai: "IN_PROGRESS" }) };
  });
  const w = await screen([row(1)]);
  expect(api.listCareTasks).toHaveBeenCalledTimes(1);
  await click(w,"act-start-1");
  expect(api.listCareTasks).toHaveBeenCalledTimes(2);
});
