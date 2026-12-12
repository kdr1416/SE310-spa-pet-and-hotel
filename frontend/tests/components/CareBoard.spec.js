// @vitest-environment jsdom
import { flushPromises, mount } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { beforeEach, describe, expect, it, vi } from "vitest";

const api = vi.hoisted(() => ({
  listCareTasks: vi.fn(),
  performCareAction: vi.fn(),
  addCareLog: vi.fn(),
}));
vi.mock("../../src/services/api/bookingService", () => ({ bookingService: api }));

import CareBoard from "../../src/components/care/CareBoard.vue";
import LiveSpaCareTasks from "../../src/components/care/LiveSpaCareTasks.vue";
import { useAuthStore } from "../../src/stores/auth";

const samplePets = [
  {
    maChiTietDon: 101,
    tenThuCung: "Milo",
    loaiPet: "CHO",
    sizeChot: "M",
    trangThai: "WAITING",
    canNangChot: 8.5,
    tenKhachHang: "Nguyễn Văn A",
    soDienThoai: "0901234567",
    tenCa: "Ca Sáng",
    gioBatDauCa: "08:00:00",
    gioKetThucCa: "12:00:00",
    mocCuoiCa: new Date(Date.now() + 45 * 60000).toISOString(),
    tenNhanVienPhuTrach: "KTV Lan",
    canhBao: { muc: "WARNING", lyDo: "Bé nhát người lạ" },
    dichVu: [{ tenDichVu: "Tắm sấy", trangThai: "CHO_THUC_HIEN" }],
    nhatKy: [],
  },
  {
    maChiTietDon: 102,
    tenThuCung: "Miu",
    loaiPet: "MEO",
    sizeChot: "S",
    trangThai: "IN_PROGRESS",
    canNangChot: 4.2,
    tenKhachHang: "Trần Thị B",
    soDienThoai: "0988777666",
    tenLoaiPhong: "Phòng VIP",
    tenCa: "Ca Chiều",
    gioBatDauCa: "13:00:00",
    gioKetThucCa: "17:00:00",
    tenNhanVienPhuTrach: "KTV Minh",
    dichVu: [
      {
        tenDichVu: "Combo Toàn Diện",
        maCombo: 5,
        trangThai: "CHO_THUC_HIEN",
        thanhPhan: [{ maThanhPhan: 1, tenDichVu: "Tắm", trangThai: "HOAN_TAT" }],
      },
    ],
    nhatKy: [],
  },
  {
    maChiTietDon: 103,
    tenThuCung: "Bông",
    loaiPet: "CHO",
    sizeChot: "L",
    trangThai: "PAUSED",
    tenCa: "Ca Sáng",
    tenNhanVienPhuTrach: "KTV Lan",
    dichVu: [{ tenDichVu: "Cắt tỉa", trangThai: "CHO_THUC_HIEN" }],
    nhatKy: [],
  },
  {
    maChiTietDon: 104,
    tenThuCung: "Lu",
    loaiPet: "CHO",
    sizeChot: "XL",
    trangThai: "READY",
    tenCa: "Ca Chiều",
    tenNhanVienPhuTrach: "KTV Minh",
    dichVu: [{ tenDichVu: "Tắm thảo dược", trangThai: "HOAN_TAT" }],
    nhatKy: [],
  },
];

describe("S3-U1 CareBoard & CarePetCard (AC5.1, AC5.2, AC5.4)", () => {
  beforeEach(() => {
    vi.resetAllMocks();
    setActivePinia(createPinia());
  });

  it("places each pet into its status column, supports scope/shift filters, and exposes no raw technical IDs (AC5.1, AC5.2)", async () => {
    const wrapper = mount(CareBoard, {
      props: {
        pets: samplePets,
        isAdmin: true,
        currentUserName: "KTV Lan",
      },
    });

    // Mỗi pet nằm đúng cột trạng thái
    expect(wrapper.get('[data-testid="board-col-WAITING"]').text()).toContain("Milo");
    expect(wrapper.get('[data-testid="board-col-IN_PROGRESS"]').text()).toContain("Miu");
    expect(wrapper.get('[data-testid="board-col-PAUSED"]').text()).toContain("Bông");
    expect(wrapper.get('[data-testid="board-col-READY"]').text()).toContain("Lu");

    // Hiển thị đủ nhãn dịch vụ, phòng, cảnh báo, ca và 4 số cuối SĐT; không chứa #<số> hay ma...
    const boardText = wrapper.text();
    expect(boardText).toContain("Spa:");
    expect(boardText).toContain("Combo:");
    expect(boardText).toContain("Hotel:Phòng VIP");
    expect(boardText).toContain("Khách cần lưu ý");
    expect(boardText).toContain("••4567");
    expect(boardText).not.toMatch(/#\d+/);
    expect(boardText).not.toMatch(/\bma(ChiTietDon|LoaiPhong|Ca|DichVu)\b/);

    // Lọc "Của tôi" chỉ còn pet của KTV Lan (Milo, Bông)
    await wrapper.get('[data-testid="scope-mine"]').trigger("click");
    expect(wrapper.text()).toContain("Milo");
    expect(wrapper.text()).toContain("Bông");
    expect(wrapper.text()).not.toContain("Miu");
    expect(wrapper.text()).not.toContain("Lu");

    // Lọc thêm theo Ca Sáng
    await wrapper.get('[data-testid="filter-shift"]').setValue("Ca Sáng");
    expect(wrapper.text()).toContain("Milo");
    expect(wrapper.text()).toContain("Bông");
  });

  it("moves pet card to the new status column after executing a care action without page reload (AC5.4)", async () => {
    useAuthStore().user = {
      maNhanVien: 72,
      tenNhanVien: "KTV Lan",
      vaiTro: "STAFF",
      isActive: true,
      quyen: ["CARE_UPDATE", "PHOTO_UPLOAD"],
    };

    const waitingMilo = { ...samplePets[0], trangThai: "WAITING" };
    const inProgressMilo = { ...samplePets[0], trangThai: "IN_PROGRESS" };

    api.listCareTasks
      .mockResolvedValueOnce({ success: true, data: { items: [waitingMilo], trang: 1, kichThuocTrang: 20, tongSo: 1 } })
      .mockResolvedValueOnce({ success: true, data: { items: [inProgressMilo], trang: 1, kichThuocTrang: 20, tongSo: 1 } });
    api.performCareAction.mockResolvedValue({ success: true, data: inProgressMilo });

    const wrapper = mount(LiveSpaCareTasks);
    await flushPromises();

    expect(wrapper.get('[data-testid="board-col-WAITING"]').text()).toContain("Milo");
    expect(wrapper.get('[data-testid="board-col-IN_PROGRESS"]').text()).not.toContain("Milo");

    await wrapper.get('[data-testid="open-101"]').trigger("click");
    await wrapper.get('[data-testid="action-form"]').trigger("submit");
    await flushPromises();

    expect(wrapper.get('[data-testid="board-col-WAITING"]').text()).not.toContain("Milo");
    expect(wrapper.get('[data-testid="board-col-IN_PROGRESS"]').text()).toContain("Milo");
  });
});
