// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { beforeEach, describe, expect, it, vi } from "vitest";

const api = vi.hoisted(() => ({ getHotelStays: vi.fn() }));
vi.mock("@/services/api/bookingService", () => ({ bookingService: api }));

import HotelStayList from "@/components/booking/HotelStayList.vue";

function makeStay(overrides = {}) {
  return {
    maDon: 31,
    maChiTietDon: 41,
    tenThuCung: "Pet QA",
    tenLoaiPhong: "Standard",
    ngayNhan: "2026-12-20",
    ngayTra: "2026-12-22",
    checkInAt: "2026-12-20T09:00:00+07:00",
    trangThai: "IN_PROGRESS",
    tenNhanVienPhuTrach: null,
    choTraLai: false,
    quaHan: false,
    ...overrides,
  };
}

describe("HotelStayList (E1 - Tab Lưu trú /internal/hotel-stays)", () => {
  let pinia;
  beforeEach(() => {
    vi.resetAllMocks();
    pinia = createPinia();
    setActivePinia(pinia);
  });

  it("queries GET /internal/hotel-stays across all 4 groups, shows overdue physical check notice, and emits open-booking", async () => {
    api.getHotelStays.mockImplementation(async ({ nhom, trang = 1, kichThuocTrang = 20 }) => {
      const byGroup = {
        DANG_O: [makeStay({ maDon: 31, maChiTietDon: 41, tenThuCung: "Pet QA" })],
        NHAN_HOM_NAY: [makeStay({ maDon: 32, maChiTietDon: 42, tenThuCung: "Bông", trangThai: "NOT_ARRIVED" })],
        TRA_HOM_NAY: [makeStay({ maDon: 33, maChiTietDon: 43, tenThuCung: "Mun", trangThai: "READY" })],
        QUA_HAN: [makeStay({ maDon: 34, maChiTietDon: 44, tenThuCung: "Sóc", quaHan: true, choTraLai: true })],
      };
      const items = byGroup[nhom] ?? [];
      return { success: true, data: { items, trang, kichThuocTrang, tongSo: items.length } };
    });

    const wrapper = mount(HotelStayList, {
      props: { today: "2026-12-26", initialGroup: "DANG_O" },
      global: { plugins: [pinia] },
    });
    await flushPromises();

    expect(api.getHotelStays).toHaveBeenCalledWith({ nhom: "DANG_O", trang: 1, kichThuocTrang: 20 });
    expect(wrapper.get('[data-testid="stay-group-DANG_O"]').text()).toContain("Pet QA");
    await wrapper.get('[data-testid="open-stay-41"]').trigger("click");
    expect(wrapper.emitted("open-booking")?.[0]).toEqual([
      { bookingId: 31, petId: 41, maDon: 31, maChiTietDon: 41 },
    ]);

    await wrapper.get('[data-testid="filter-NHAN_HOM_NAY"]').trigger("click");
    await flushPromises();
    expect(api.getHotelStays).toHaveBeenLastCalledWith({ nhom: "NHAN_HOM_NAY", trang: 1, kichThuocTrang: 20 });
    expect(wrapper.get('[data-testid="stay-group-NHAN_HOM_NAY"]').text()).toContain("Bông");

    await wrapper.get('[data-testid="filter-TRA_HOM_NAY"]').trigger("click");
    await flushPromises();
    expect(wrapper.get('[data-testid="stay-group-TRA_HOM_NAY"]').text()).toContain("Mun");

    await wrapper.get('[data-testid="filter-QUA_HAN"]').trigger("click");
    await flushPromises();
    expect(wrapper.get('[data-testid="overdue-physical-check-notice"]').text()).toContain("kiểm tra phòng thực tế");
    expect(wrapper.text()).toContain("Sóc");
    expect(wrapper.text()).toContain("Chờ trả lại");
  });

  it("shows empty state and 403 error clearly", async () => {
    api.getHotelStays.mockResolvedValueOnce({ success: true, data: { trang: 1, kichThuocTrang: 20, tongSo: 0, items: [] } });
    const wrapper = mount(HotelStayList, { global: { plugins: [pinia] } });
    await flushPromises();
    expect(wrapper.text()).toContain("Không có lượt lưu trú nào");

    api.getHotelStays.mockRejectedValueOnce({ errorCode: "FORBIDDEN", message: "Thiếu quyền BOOKING_APPROVE." });
    await wrapper.get('[data-testid="filter-NHAN_HOM_NAY"]').trigger("click");
    await flushPromises();
    expect(wrapper.get('[role="alert"]').text()).toContain("Không có quyền truy cập (403)");
    expect(wrapper.get('[role="alert"]').text()).toContain("Thiếu quyền BOOKING_APPROVE.");
  });

  it("supports pagination to page 2 pet 3, steps back on empty page, and reports when refreshed pet left filter", async () => {
    api.getHotelStays
      .mockResolvedValueOnce({
        success: true,
        data: {
          trang: 1,
          kichThuocTrang: 2,
          tongSo: 3,
          items: [
            makeStay({ maDon: 201, maChiTietDon: 901, tenThuCung: "Bi" }),
            makeStay({ maDon: 202, maChiTietDon: 902, tenThuCung: "Bơ" }),
          ],
        },
      })
      .mockResolvedValueOnce({
        success: true,
        data: {
          trang: 2,
          kichThuocTrang: 2,
          tongSo: 3,
          items: [makeStay({ maDon: 203, maChiTietDon: 903, tenThuCung: "Lu" })],
        },
      })
      .mockResolvedValueOnce({
        success: true,
        data: { trang: 2, kichThuocTrang: 2, tongSo: 2, items: [] },
      })
      .mockResolvedValueOnce({
        success: true,
        data: {
          trang: 1,
          kichThuocTrang: 2,
          tongSo: 2,
          items: [
            makeStay({ maDon: 201, maChiTietDon: 901, tenThuCung: "Bi" }),
            makeStay({ maDon: 202, maChiTietDon: 902, tenThuCung: "Bơ" }),
          ],
        },
      });

    const wrapper = mount(HotelStayList, {
      props: { pageSize: 2 },
      global: { plugins: [pinia] },
    });
    await flushPromises();

    await wrapper.get('[data-testid="stay-next-page"]').trigger("click");
    await flushPromises();
    expect(api.getHotelStays).toHaveBeenLastCalledWith({ nhom: "DANG_O", trang: 2, kichThuocTrang: 2 });
    expect(wrapper.text()).toContain("Lu");

    await wrapper.vm.refresh({ checkPetId: 903 });
    await flushPromises();
    expect(api.getHotelStays).toHaveBeenLastCalledWith({ nhom: "DANG_O", trang: 1, kichThuocTrang: 2 });
    expect(wrapper.get('[data-testid="stay-status-notice"]').text()).toContain("đã rời khỏi nhóm lọc");
  });
});
