// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { beforeEach, describe, expect, it, vi } from "vitest";

const api = vi.hoisted(() => ({
  listCareTasks: vi.fn(),
  completeComboComponent: vi.fn(),
  actExtraService: vi.fn(),
  performCareAction: vi.fn(),
  addCareLog: vi.fn(),
  lookupCustomer: vi.fn(),
  updatePet: vi.fn(),
}));
vi.mock("@/services/api/bookingService", () => ({ bookingService: api }));

import { useAuthStore } from "@/stores/auth";
import LiveSpaCareTasks from "@/components/care/LiveSpaCareTasks.vue";
import CustomerLookupPanel from "@/components/booking/CustomerLookupPanel.vue";

describe("Cụm 2 components — Combo Care & CustomerLookupPanel", () => {
  let pinia;
  beforeEach(() => {
    vi.resetAllMocks();
    pinia = createPinia();
    setActivePinia(pinia);
    useAuthStore().user = {
      maNhanVien: 2,
      vaiTro: "STAFF",
      dangHoatDong: true,
      quyen: ["CARE_UPDATE", "PHOTO_UPLOAD", "CUSTOMER_LOOKUP"],
    };
  });

  it("disables READY until all combo components are HOAN_TAT, then enables READY after E61", async () => {
    const comboPet = {
      maChiTietDon: 10,
      tenThuCung: "Milo",
      trangThai: "IN_PROGRESS",
      canNangChot: 5,
      maLoaiPhong: 1,
      tenNhanVienPhuTrach: "Staff1",
      nhatKy: [],
      dichVu: [
        {
          maDichVuTrongDon: 20,
          maCombo: 3,
          tenDichVu: "Combo Tắm Cắt",
          trangThai: "CHO_THUC_HIEN",
          thanhPhan: [
            { maThanhPhan: 31, tenDichVu: "Tắm", trangThai: "CHO_THUC_HIEN" },
            { maThanhPhan: 32, tenDichVu: "Cắt tỉa", trangThai: "HOAN_TAT" },
          ],
        },
      ],
    };
    api.listCareTasks.mockResolvedValueOnce({
      success: true,
      data: { items: [comboPet], trang: 1, kichThuocTrang: 20, tongSo: 1 },
    });
    api.completeComboComponent.mockResolvedValueOnce({ success: true, data: {} });
    api.listCareTasks.mockResolvedValueOnce({
      success: true,
      data: {
        items: [
          {
            ...comboPet,
            dichVu: [
              {
                ...comboPet.dichVu[0],
                thanhPhan: [
                  { maThanhPhan: 31, tenDichVu: "Tắm", trangThai: "HOAN_TAT" },
                  { maThanhPhan: 32, tenDichVu: "Cắt tỉa", trangThai: "HOAN_TAT" },
                ],
              },
            ],
          },
        ],
        trang: 1,
        kichThuocTrang: 20,
        tongSo: 1,
      },
    });

    const wrapper = mount(LiveSpaCareTasks, { global: { plugins: [pinia] } });
    await flushPromises();

    await wrapper.get('[data-testid="open-10"]').trigger("click");
    expect(wrapper.get('[data-testid="act-ready-10"]').attributes("disabled")).toBeDefined();
    expect(wrapper.find('[data-testid="ready-blocked-hint"]').exists()).toBe(true);

    await wrapper.get('[data-testid="complete-comp-31"]').trigger("click");
    await flushPromises();

    expect(api.completeComboComponent).toHaveBeenCalledWith(
      expect.objectContaining({ maDichVuTrongDon: 20, maThanhPhan: 31, requestId: expect.any(String) }),
    );
    expect(wrapper.get('[data-testid="act-ready-10"]').attributes("disabled")).toBeUndefined();
    wrapper.unmount();
  });

  it("shows ngay/tenCa and allows completing both regular and extra single services via E21", async ({ onTestFinished }) => {
    vi.useFakeTimers({toFake:["Date"]});
    vi.setSystemTime(new Date("2026-12-27T00:00:00Z"));
    onTestFinished(()=>vi.useRealTimers());
    const pet = {
      maChiTietDon: 11,
      tenThuCung: "Mun",
      trangThai: "IN_PROGRESS",
      canNangChot: 4,
      tenNhanVienPhuTrach: "Staff1",
      nhatKy: [],
      dichVu: [
        {
          maDichVuTrongDon: 201,
          tenDichVu: "Tắm cơ bản",
          trangThai: "CHO_THUC_HIEN",
          laPhatSinh: false,
          ngay: "2026-12-26",
          tenCa: "Ca sáng",
          thanhPhan: [],
        },
        {
          maDichVuTrongDon: 202,
          tenDichVu: "Gỡ rối phát sinh",
          trangThai: "CHO_THUC_HIEN",
          laPhatSinh: true,
          ngay: "2026-12-26",
          tenCa: "Ca chiều",
          thanhPhan: [],
        },
      ],
    };
    api.listCareTasks.mockResolvedValue({
      success: true,
      data: { items: [pet], trang: 1, kichThuocTrang: 20, tongSo: 1 },
    });
    api.actExtraService.mockResolvedValue({ success: true, data: {} });

    const wrapper = mount(LiveSpaCareTasks, { global: { plugins: [pinia] } });
    await flushPromises();
    await wrapper.get('[data-testid="open-11"]').trigger("click");

    expect(wrapper.text()).toContain("26/12");
    expect(wrapper.text()).toContain("Ca sáng");
    expect(wrapper.text()).toContain("Ca chiều");
    expect(wrapper.find('[data-testid="complete-extra-201"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="complete-extra-202"]').exists()).toBe(true);

    await wrapper.get('[data-testid="complete-extra-201"]').trigger("click");
    await flushPromises();
    expect(api.actExtraService).toHaveBeenCalledWith(
      expect.objectContaining({ maDichVuTrongDon: 201, hanhDong: "COMPLETE" }),
    );
    wrapper.unmount();
  });

  it("shows exact server message when READY returns 409 conflict", async () => {
    const pet = {
      maChiTietDon: 12,
      tenThuCung: "Bơ",
      trangThai: "IN_PROGRESS",
      canNangChot: 6,
      tenNhanVienPhuTrach: "Staff1",
      nhatKy: [],
      dichVu: [
        {
          maDichVuTrongDon: 301,
          tenDichVu: "Tắm",
          trangThai: "HOAN_TAT",
          laPhatSinh: false,
          ngay: "2026-12-26",
          tenCa: "Ca sáng",
          thanhPhan: [],
        },
      ],
    };
    api.listCareTasks.mockResolvedValue({
      success: true,
      data: { items: [pet], trang: 1, kichThuocTrang: 20, tongSo: 1 },
    });
    api.performCareAction.mockRejectedValueOnce({
      errorCode: "INVALID_TRANSITION",
      message: "Còn buổi ở ca khác chưa hoàn tất: Tắm ca chiều.",
    });

    const wrapper = mount(LiveSpaCareTasks, { global: { plugins: [pinia] } });
    await flushPromises();
    await wrapper.get('[data-testid="open-12"]').trigger("click");

    await wrapper.get('[data-testid="act-ready-12"]').trigger("click");
    await wrapper.get('[data-testid="photo-exception-toggle"]').trigger("click");
    await wrapper.get('[data-testid="photo-exception-id"]').setValue("99");
    await wrapper.get('[data-testid="action-form"]').trigger("submit");
    await flushPromises();

    expect(wrapper.text()).toContain("Còn buổi ở ca khác chưa hoàn tất: Tắm ca chiều.");
    wrapper.unmount();
  });

  it("looks up customer by phone (E06) and updates pet details (E07)", async () => {
    api.lookupCustomer.mockResolvedValue({
      success: true,
      data: [
        {
          maKhachHang: 9,
          hoTen: "Lan",
          soDienThoai: "0912345678",
          email: "lan@test.vn",
          thuCung: [{ maThuCung: 5, tenThuCung: "Bông", loaiPet: "CHO", canNang: 4, ghiChuDiUng: "" }],
        },
      ],
    });
    api.updatePet.mockResolvedValue({
      success: true,
      data: { maThuCung: 5, tenThuCung: "Bông", loaiPet: "CHO", canNang: 4.5, ghiChuDiUng: "Dị ứng phấn" },
    });

    const wrapper = mount(CustomerLookupPanel, { global: { plugins: [pinia] } });
    await wrapper.get('[data-testid="lookup-phone"]').setValue("0912345678");
    await wrapper.get('[data-testid="customer-lookup-form"]').trigger("submit");
    await flushPromises();

    await wrapper.get('[data-testid="edit-pet-5"]').trigger("click");
    await wrapper.get('[data-testid="edit-pet-allergy"]').setValue("Dị ứng phấn");
    await wrapper.get('[data-testid="edit-pet-form"]').trigger("submit");
    await flushPromises();

    expect(api.updatePet).toHaveBeenCalledWith(
      expect.objectContaining({ petId: 5, ghiChuDiUng: "Dị ứng phấn", requestId: expect.any(String) }),
    );
    expect(wrapper.text()).toContain("Dị ứng phấn");
    wrapper.unmount();
  });
});
