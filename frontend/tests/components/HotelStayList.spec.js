// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { beforeEach, describe, expect, it, vi } from "vitest";

const api = vi.hoisted(() => ({ getHotelStays: vi.fn() }));
vi.mock("@/services/api/bookingService", () => ({ bookingService: api }));

import HotelStayList from "@/components/booking/HotelStayList.vue";

describe("HotelStayList (E1 - Tab Lưu trú)", () => {
  beforeEach(() => {
    vi.resetAllMocks();
    setActivePinia(createPinia());
  });

  it("queries GET /internal/hotel-stays by nhom and emits open-booking", async () => {
    api.getHotelStays.mockResolvedValue({
      success: true,
      data: {
        trang: 1,
        kichThuocTrang: 20,
        tongSo: 1,
        items: [{
          maDon: 31, maChiTietDon: 41, tenThuCung: "Pet QA", tenLoaiPhong: "Standard",
          ngayNhan: "2026-12-20", ngayTra: "2026-12-22", checkInAt: "2026-12-20T09:00:00+07:00",
          trangThai: "IN_PROGRESS", tenNhanVienPhuTrach: null, choTraLai: false, quaHan: false,
        }],
      },
    });
    const wrapper = mount(HotelStayList, { props: { today: "2026-12-26", initialGroup: "DANG_O" } });
    await flushPromises();
    expect(api.getHotelStays).toHaveBeenCalledWith({ nhom: "DANG_O", trang: 1, kichThuocTrang: 20 });
    expect(wrapper.get('[data-testid="stay-group-DANG_O"]').text()).toContain("Pet QA");
    await wrapper.get('[data-testid="open-stay-41"]').trigger("click");
    expect(wrapper.emitted("open-booking")?.[0]).toEqual([{ bookingId: 31, petId: 41 }]);

    api.getHotelStays.mockResolvedValueOnce({ success: true, data: { trang: 1, kichThuocTrang: 20, tongSo: 0, items: [] } });
    await wrapper.get('[data-testid="filter-QUA_HAN"]').trigger("click");
    await flushPromises();
    expect(api.getHotelStays).toHaveBeenLastCalledWith({ nhom: "QUA_HAN", trang: 1, kichThuocTrang: 20 });
  });

  it("shows empty state and 403 error", async () => {
    api.getHotelStays.mockResolvedValueOnce({ success: true, data: { trang: 1, kichThuocTrang: 20, tongSo: 0, items: [] } });
    const wrapper = mount(HotelStayList);
    await flushPromises();
    expect(wrapper.text()).toContain("Không có lượt lưu trú nào");

    api.getHotelStays.mockRejectedValueOnce({ errorCode: "FORBIDDEN", message: "Thiếu quyền BOOKING_APPROVE." });
    await wrapper.get('[data-testid="filter-NHAN_HOM_NAY"]').trigger("click");
    await flushPromises();
    expect(wrapper.get('[role="alert"]').text()).toContain("Thiếu quyền BOOKING_APPROVE.");
  });
});
