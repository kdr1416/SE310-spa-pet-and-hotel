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
const pet = (state = "WAITING") => ({ maChiTietDon: 301, tenThuCung: "Milo", trangThai: state, canNangChot: 4, dichVu: [{ tenDichVu: "Tắm", maDichVu: 8 }], nhatKy: [] });
beforeEach(() => {
  vi.resetAllMocks(); pinia = createPinia(); setActivePinia(pinia);
  useAuthStore().user = { maNhanVien: 72, vaiTro: "STAFF", isActive: true, quyen: ["CARE_UPDATE", "PHOTO_UPLOAD"] };
  api.listCareTasks.mockResolvedValue({ success: true, data: { items: [pet()], trang: 1, kichThuocTrang: 20, tongSo: 101 } });
  api.performCareAction.mockResolvedValue({ success: true, data: pet("IN_PROGRESS") });
  api.addCareLog.mockResolvedValue({ success: true, data: {} });
});
async function open() { const wrapper = mount(View, { global: { plugins: [pinia] } }); await flushPromises(); await wrapper.get('[data-testid="open-301"]').trigger("click"); return wrapper; }
it("uses E38 for care-only Staff and sends explicit pet action without a parent booking ID", async () => {
  const wrapper = await open();
  expect(wrapper.text()).toContain("101"); expect(api.getWorkspace).not.toHaveBeenCalled();
  await wrapper.get('[data-testid="action-form"]').trigger("submit"); await flushPromises();
  expect(api.performCareAction).toHaveBeenCalledWith(expect.objectContaining({ maChiTietDon: 301, hanhDong: "START", requestId: expect.any(String) }));
  expect(api.performCareAction.mock.calls[0][0].bookingId).toBeUndefined();
});
it("requires a PAUSE reason and a positive READY photo; logs remain separate commands", async () => {
  api.listCareTasks.mockResolvedValue({ success: true, data: { items: [pet("IN_PROGRESS")], trang: 1, kichThuocTrang: 20, tongSo: 1 } });
  const wrapper = await open();
  await wrapper.get('[data-testid="action"]').setValue("PAUSE");
  await wrapper.get('[data-testid="action-form"]').trigger("submit"); await flushPromises();
  expect(api.performCareAction).not.toHaveBeenCalled();
  await wrapper.get('[data-testid="action"]').setValue("READY");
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
  await wrapper.get('[data-testid="action-form"]').trigger("submit"); await flushPromises();
  const first = api.performCareAction.mock.calls[0][0];
  await wrapper.get('[data-testid="action-form"]').trigger("submit"); await flushPromises();
  expect(api.performCareAction.mock.calls[1][0].requestId).toBe(first.requestId);
});
it("clears a previous photo after an invalid replacement and clears selection on account switch", async () => {
  api.listCareTasks.mockResolvedValue({ success: true, data: { items: [pet("IN_PROGRESS")], trang: 1, kichThuocTrang: 20, tongSo: 1 } });
  const wrapper = await open(); await wrapper.get('[data-testid="action"]').setValue("READY");
  const input = wrapper.get('input[type="file"]');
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
  await wrapper.get('[data-testid="action"]').setValue("READY");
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
  await wrapper.get('[data-testid="action"]').setValue("READY");
  await wrapper.get('[data-testid="photo-exception-id"]').setValue("45");
  const file = new File(["valid"], "ready.jpg", { type: "image/jpeg" });
  const input = wrapper.get('input[type="file"]');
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
  await wrapper.get('[data-testid="action"]').setValue("READY");
  await wrapper.get('[data-testid="photo-exception-id"]').setValue("0");
  await wrapper.get('[data-testid="action-form"]').trigger("submit");
  await flushPromises();
  expect(api.performCareAction).not.toHaveBeenCalled();
});

it("resets photo-exception-id when selecting a different pet (P2-60-03)", async () => {
  const pet2 = { ...pet("IN_PROGRESS"), maChiTietDon: 302, tenThuCung: "Bông" };
  api.listCareTasks.mockResolvedValue({ success: true, data: { items: [pet("IN_PROGRESS"), pet2], trang: 1, kichThuocTrang: 20, tongSo: 2 } });
  const wrapper = await open();
  await wrapper.get('[data-testid="action"]').setValue("READY");
  await wrapper.get('[data-testid="photo-exception-id"]').setValue("45");
  expect(wrapper.get('[data-testid="photo-exception-id"]').element.value).toBe("45");

  await wrapper.get('[data-testid="open-302"]').trigger("click");
  await wrapper.get('[data-testid="action"]').setValue("READY");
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

  await wrapper.get('[data-testid="early-proof-toggle"]').setValue(true);
  expect(wrapper.find('[data-testid="early-done-401"]').exists()).toBe(true);
  expect(wrapper.find('[data-testid="early-done-402"]').exists()).toBe(false);

  const input = wrapper.get('[data-testid="log-photo-input"]');
  Object.defineProperty(input.element, "files", { value: [new File(["img"], "proof.jpg", { type: "image/jpeg" })], configurable: true });
  await input.trigger("change");
  await wrapper.get('[data-testid="early-done-401"]').setValue(true);
  await wrapper.get('[data-testid="log-form"]').trigger("submit");
  await flushPromises();
  expect(wrapper.text()).toContain("CARE_EARLY_PROOF");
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

  await wrapper.get('[data-testid="action"]').setValue("PAUSE");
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
      { maDichVuTrongDon: 501, tenDichVu: "Tắm sấy", trangThai: "CHO_THUC_HIEN", laPhatSinh: false, thanhPhan: [] },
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

  // Failed E21 button remains enabled for retry; sibling E21 & action/log submits are disabled
  expect(wrapper.get('[data-testid="complete-extra-501"]').attributes("disabled")).toBeUndefined();
  expect(wrapper.get('[data-testid="complete-extra-501"]').text()).toContain("Thử lại");
  expect(wrapper.get('[data-testid="complete-extra-502"]').attributes("disabled")).toBeDefined();
  expect(wrapper.get('[data-testid="action-form"] button').attributes("disabled")).toBeDefined();
  expect(wrapper.get('[data-testid="log-form"] button').attributes("disabled")).toBeDefined();

  // Retry reuses exact same requestId and payload
  await wrapper.get('[data-testid="complete-extra-501"]').trigger("click");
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

  // Failed E61 button remains enabled for retry; sibling component & other actions are locked
  expect(wrapper.get('[data-testid="complete-comp-701"]').attributes("disabled")).toBeUndefined();
  expect(wrapper.get('[data-testid="complete-comp-701"]').text()).toContain("Thử lại");
  expect(wrapper.get('[data-testid="complete-comp-702"]').attributes("disabled")).toBeDefined();
  expect(wrapper.get('[data-testid="action-form"] button').attributes("disabled")).toBeDefined();
  expect(wrapper.get('[data-testid="log-form"] button').attributes("disabled")).toBeDefined();

  // Retry reuses exact same requestId and payload
  await wrapper.get('[data-testid="complete-comp-701"]').trigger("click");
  await flushPromises();
  expect(api.completeComboComponent).toHaveBeenCalledTimes(2);
  expect(api.completeComboComponent.mock.calls[1][0]).toEqual(firstPayload);
  expect(wrapper.text()).toContain("Đã hoàn tất bước Tắm.");
  wrapper.unmount();
});
