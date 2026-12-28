// @vitest-environment jsdom
import { flushPromises, mount } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

const api = vi.hoisted(() => ({
  listCareTasks: vi.fn(),
  performCareAction: vi.fn(),
  addCareLog: vi.fn(),
}));
vi.mock("../../src/services/api/bookingService", () => ({ bookingService: api }));

import CareBoard from "../../src/components/care/CareBoard.vue";
import CarePetCard from "../../src/components/care/CarePetCard.vue";
import LiveSpaCareTasks from "../../src/components/care/LiveSpaCareTasks.vue";
import { useAuthStore } from "../../src/stores/auth";

import { localDate } from "@/utils/dates";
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
    lienHe: { hoTen: "Nguyễn Văn A", soDienThoai: "0901234567" },
    soDienThoaiCuoi4: "4567",
    tenCa: "Ca Sáng",
    gioBatDauCa: "08:00:00",
    gioKetThucCa: "12:00:00",
    mocCuoiCa: new Date(Date.now() + 45 * 60000).toISOString(),
    maNhanVienPhuTrach: 710,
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
    soDienThoaiCuoi4: "7666",
    tenLoaiPhong: "Phòng VIP",
    tenCa: "Ca Chiều",
    gioBatDauCa: "13:00:00",
    gioKetThucCa: "17:00:00",
    maNhanVienPhuTrach: 712,
    tenNhanVienPhuTrach: "KTV Minh",
    dichVu: [
      {
        tenDichVu: "Combo Toàn Diện",
        maCombo: 5,
        trangThai: "CHO_THUC_HIEN",
        thanhPhan: [{ maThanhPhan: 1, tenDichVu: "Tắm", trangThai: "CHO_THUC_HIEN" }],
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
    maNhanVienPhuTrach: 710,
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
    maNhanVienPhuTrach: 712,
    tenNhanVienPhuTrach: "KTV Minh",
    dichVu: [{ tenDichVu: "Tắm thảo dược", trangThai: "HOAN_TAT" }],
    nhatKy: [],
  },
  {
    maChiTietDon: 105,
    tenThuCung: "Cún Trùng Tên",
    loaiPet: "CHO",
    sizeChot: "S",
    trangThai: "WAITING",
    tenCa: "Ca Sáng",
    maNhanVienPhuTrach: 711,
    tenNhanVienPhuTrach: "KTV Lan",
    dichVu: [{ tenDichVu: "Tắm nhanh", trangThai: "CHO_THUC_HIEN" }],
    nhatKy: [],
  },
  {
    maChiTietDon: 106,
    tenThuCung: "Mèo Chưa Gán",
    loaiPet: "MEO",
    sizeChot: "S",
    trangThai: "WAITING",
    tenCa: "Ca Sáng",
    maNhanVienPhuTrach: null,
    tenNhanVienPhuTrach: "KTV Lan",
    dichVu: [{ tenDichVu: "Cắt móng", trangThai: "CHO_THUC_HIEN" }],
    nhatKy: [],
  },
].map(p=>({...p,dichVu:p.dichVu.map(s=>({...s,tenCa:p.tenCa,ngay:"2026-12-27"}))}));

describe("S3-U1 CareBoard & CarePetCard (AC5.1, AC5.2, AC5.4)", () => {
  beforeEach(() => {
    vi.setSystemTime(new Date("2026-12-27T05:00:00Z")); // dữ liệu mẫu có ngày cố định
    vi.resetAllMocks();
    setActivePinia(createPinia());
  });
  afterEach(() => vi.useRealTimers());

  it("places each pet into its status column, filters mine strictly by maNhanVienPhuTrach, uses masked phone tail, and exposes no raw technical IDs (AC5.1, AC5.2, COR-W1-16)", async () => {
    const wrapper = mount(CareBoard, {
      props: {
        pets: samplePets,
        isAdmin: true,
        currentUserId: 710,
      },
    });

    // Mỗi pet nằm đúng cột trạng thái
    expect(wrapper.get('[data-testid="care-group-WAITING"]').text()).toContain("Milo");
    expect(wrapper.get('[data-testid="care-group-IN_PROGRESS"]').text()).toContain("Miu");
    expect(wrapper.get('[data-testid="care-group-PAUSED"]').text()).toContain("Bông");
    expect(wrapper.get('[data-testid="care-group-READY"]').text()).toContain("Lu");

    // Hiển thị đủ nhãn dịch vụ, phòng, cảnh báo, ca và 4 số cuối SĐT; không chứa #<số>, ma..., ID nhân viên hay SĐT đầy đủ
    const boardText = wrapper.text();
    expect(boardText).toContain("Spa:");
    expect(boardText).toContain("Combo:");
    expect(boardText).toContain("Hotel: Phòng VIP");
    expect(boardText).toContain("Khách cần lưu ý");
    expect(boardText).toContain("••4567");
    expect(boardText).not.toMatch(/#\d+/);
    expect(boardText).not.toMatch(/\bma[A-Z]\w*/);
    expect(boardText).not.toMatch(/0\d{8,10}/);
    expect(boardText).not.toContain("0901234567");
    expect(boardText).not.toContain("0988777666");
    for (const card of wrapper.findAll('[data-testid^="care-card-"]')) {
      const cardText = card.text();
      expect(cardText).not.toMatch(/\b(710|711|712)\b/);
      expect(cardText).not.toMatch(/\bma[A-Z]\w*/);
      expect(cardText).not.toContain("0901234567");
      expect(cardText).not.toContain("0988777666");
    }

    await wrapper.get('[data-testid="shift-Ca Sáng"]').trigger("click");
    expect(wrapper.text()).not.toContain("Miu");
    await wrapper.get('[data-testid="shift-all"]').trigger("click");
    // Lọc "Của tôi" chỉ giữ pet có maNhanVienPhuTrach === 710 (Milo, Bông), loại cả trùng tên ID 711 và ID null
    await wrapper.get('[data-testid="scope-mine"]').trigger("click");
    expect(wrapper.text()).toContain("Milo");
    expect(wrapper.text()).toContain("Bông");
    expect(wrapper.text()).not.toContain("Miu");
    expect(wrapper.text()).not.toContain("Lu");
    expect(wrapper.text()).not.toContain("Cún Trùng Tên");
    expect(wrapper.text()).not.toContain("Mèo Chưa Gán");

    expect(wrapper.text()).toContain("Milo");
    expect(wrapper.text()).toContain("Bông");
    wrapper.unmount();
  });

  it("wires ADMIN currentUserId from auth store in LiveSpaCareTasks when filtering mine (COR-W1-16)", async () => {
    useAuthStore().user = {
      maNhanVien: 710,
      tenNhanVien: "KTV Lan",
      vaiTro: "ADMIN",
      isActive: true,
      quyen: ["CARE_UPDATE", "PHOTO_UPLOAD"],
    };

    api.listCareTasks.mockResolvedValue({
      success: true,
      data: { items: samplePets, trang: 1, kichThuocTrang: 20, tongSo: samplePets.length },
    });

    const wrapper = mount(LiveSpaCareTasks);
    await flushPromises();

    // Mặc định Admin thấy tất cả
    expect(wrapper.text()).toContain("Milo");
    expect(wrapper.text()).toContain("Cún Trùng Tên");
    expect(wrapper.text()).toContain("Mèo Chưa Gán");

    // Bấm "Của tôi" -> wiring :current-user-id lọc đúng maNhanVienPhuTrach === 710
    await wrapper.get('[data-testid="scope-mine"]').trigger("click");
    expect(wrapper.text()).toContain("Milo");
    expect(wrapper.text()).toContain("Bông");
    expect(wrapper.text()).not.toContain("Miu");
    expect(wrapper.text()).not.toContain("Lu");
    expect(wrapper.text()).not.toContain("Cún Trùng Tên");
    expect(wrapper.text()).not.toContain("Mèo Chưa Gán");
    wrapper.unmount();
  });

  it("Wave2 2D shows the health note recorded at check-in on the card", () => {
    const pet = { ...samplePets[0], nhatKy: [
      { maNhatKy: 1, loaiNhatKy: "CHECK_IN", ghiChu: "Dị ứng sữa tắm có mùi" },
      { maNhatKy: 2, loaiNhatKy: "CARE", ghiChu: "Đã tắm xong" },
    ] };
    const wrapper = mount(CarePetCard, { props: { pet }, global: { plugins: [createPinia()] } });
    const note = wrapper.get('[data-testid="care-health-note"]');
    expect(note.text()).toContain("Lưu ý sức khỏe");
    expect(note.text()).toContain("Dị ứng sữa tắm có mùi");
    expect(note.text()).not.toContain("Đã tắm xong");
    wrapper.unmount();
    const plain = mount(CarePetCard, { props: { pet: { ...samplePets[0], nhatKy: [] } }, global: { plugins: [createPinia()] } });
    expect(plain.find('[data-testid="care-health-note"]').exists()).toBe(false);
    expect(plain.find('[data-testid="care-allergy-note"]').exists()).toBe(false);
    plain.unmount();
  });

  it("E2 renders E38 ghiChuSucKhoe, ghiChuDiUng (or 'Chưa ghi nhận' when null), and formatted ngayTraHotel", () => {
    const withAll = mount(CarePetCard, {
      props: {
        pet: {
          ...samplePets[1],
          ghiChuSucKhoe: "Hơi căng thẳng lúc nhận",
          ghiChuDiUng: "Dị ứng thịt gà",
          ngayTraHotel: "2026-12-28",
        },
      },
      global: { plugins: [createPinia()] },
    });
    expect(withAll.get('[data-testid="care-health-note"]').text()).toContain("Hơi căng thẳng lúc nhận");
    expect(withAll.get('[data-testid="care-allergy-note"]').text()).toContain("Dị ứng thịt gà");
    expect(withAll.get('[data-testid="care-hotel-checkout"]').text()).toContain("28/12");
    withAll.unmount();
  });

  it("humanizes overdue time — large minutes show days not raw number", () => {
    // 35188 mins overdue = 24 days 11h+ → should show "ngày" not raw mins
    const nowMs = Date.parse("2035-01-10T05:00:00Z");
    const at = (mins) => mount(CarePetCard, {
      props: { pet: { ...samplePets[0], dichVu:[{...samplePets[0].dichVu[0],ngay:localDate(new Date(nowMs+mins*60000))}], mocCuoiCa: new Date(nowMs + mins * 60000).toISOString() }, today:localDate(new Date(nowMs)), nowMs },
      global: { plugins: [createPinia()] },
    });
    const wrapper = at(-35188);
    expect(wrapper.text()).toContain("Trễ từ 17/12");
    expect(wrapper.text()).not.toMatch(/Quá hạn \d{4,} phút/);
    const hours = at(-125);
    expect(hours.text()).toContain("Quá hạn 2 giờ 5 phút");
    hours.unmount();
    wrapper.unmount();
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

    expect(wrapper.get('[data-testid="care-group-WAITING"]').text()).toContain("Milo");
    expect(wrapper.find('[data-testid="care-group-IN_PROGRESS"]').exists()).toBe(false);

    await wrapper.get('[data-testid="act-start-101"]').trigger("click");
    await flushPromises();

    expect(wrapper.find('[data-testid="care-group-WAITING"]').exists()).toBe(false);
    expect(wrapper.get('[data-testid="care-group-IN_PROGRESS"]').text()).toContain("Milo");
  });

  it("M-09 gom việc quá hạn nhiều ngày vào nhóm thu gọn Việc cũ chưa xong dưới việc hôm nay", async () => {
    const todayPet = {
      ...samplePets[0],
      maChiTietDon: 201,
      tenThuCung: "Mochi Hôm Nay",
      dichVu: [{ tenDichVu: "Tắm sấy", trangThai: "CHO_THUC_HIEN", tenCa: "Ca sáng", ngay: "2026-12-27" }],
    };
    const oldPets = [1, 2, 3].map((i) => ({
      ...samplePets[0],
      maChiTietDon: 210 + i,
      tenThuCung: `Cũ ${i}`,
      trangThai: i === 1 ? "IN_PROGRESS" : "WAITING",
      dichVu: [{ tenDichVu: "Tắm sấy", trangThai: "CHO_THUC_HIEN", tenCa: "Ca sáng", ngay: "2026-11-26" }],
    }));

    const wrapper = mount(CareBoard, {
      props: { pets: [...oldPets, todayPet], today: "2026-12-27", currentUserId: 710 },
    });

    expect(wrapper.get('[data-testid="care-summary"]').text()).toContain("1 bé cần làm");
    expect(wrapper.get('[data-testid="care-group-WAITING"]').text()).toContain("Mochi Hôm Nay");
    expect(wrapper.get('[data-testid="care-group-WAITING"]').text()).not.toContain("Cũ 1");
    expect(wrapper.find('[data-testid="care-group-IN_PROGRESS"]').exists()).toBe(false);

    const stale = wrapper.get('[data-testid="care-group-STALE"]');
    expect(stale.element.tagName).toBe("DETAILS");
    expect(stale.element.open).toBe(false);
    expect(stale.get("summary").text()).toContain("Việc cũ chưa xong (3)");

    const waitingPos = wrapper.html().indexOf('data-testid="care-group-WAITING"');
    const stalePos = wrapper.html().indexOf('data-testid="care-group-STALE"');
    expect(stalePos).toBeGreaterThan(waitingPos);
    expect(stale.text()).toContain("Cũ 1");
    expect(stale.text()).toContain("Cũ 2");
    expect(stale.text()).toContain("Cũ 3");
    wrapper.unmount();
  });

  it("M-09 bé Hotel còn đang ở dù sót buổi từ 3 ngày trước vẫn hiện ở việc hôm nay và ghi Trễ từ 24/12", () => {
    const hotelStaying = {
      ...samplePets[0],
      maChiTietDon: 220,
      tenThuCung: "Bông Hotel",
      maLoaiPhong: 2,
      tenLoaiPhong: "Phòng VIP",
      ngayTraHotel: "2026-12-30",
      dichVu: [
        { maDichVuTrongDon: 901, tenDichVu: "Tắm sấy", trangThai: "CHO_THUC_HIEN", tenCa: "Ca sáng", ngay: "2026-12-24" },
        { maDichVuTrongDon: 902, tenDichVu: "Chải lông", trangThai: "CHO_THUC_HIEN", tenCa: "Ca sáng", ngay: "2026-12-27" },
      ],
    };

    const wrapper = mount(CareBoard, {
      props: { pets: [hotelStaying], today: "2026-12-27", currentUserId: 710 },
    });

    expect(wrapper.get('[data-testid="care-summary"]').text()).toContain("1 bé cần làm");
    expect(wrapper.find('[data-testid="care-group-STALE"]').exists()).toBe(false);
    const waiting = wrapper.get('[data-testid="care-group-WAITING"]').text();
    expect(waiting).toContain("Bông Hotel");
    expect(waiting).toContain("Trễ từ 24/12");
    wrapper.unmount();
  });
});
