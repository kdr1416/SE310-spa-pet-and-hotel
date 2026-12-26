// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { beforeEach, describe, expect, it, vi } from "vitest";

const api = vi.hoisted(() => ({
  getWorkspace: vi.fn(),
}));
vi.mock("@/services/api/bookingService", () => ({ bookingService: api }));

import HotelStayList from "@/components/booking/HotelStayList.vue";

describe("HotelStayList (E1 - Tab Lưu trú)", () => {
  let pinia;
  beforeEach(() => {
    vi.resetAllMocks();
    pinia = createPinia();
    setActivePinia(pinia);
  });

  it("groups hotel stays into DANG_O, NHAN_HOM_NAY, TRA_HOM_NAY, QUA_HAN and emits open-booking with pet id", async () => {
    api.getWorkspace.mockResolvedValue({
      success: true,
      data: {
        trang: 1,
        kichThuocTrang: 20,
        tongSo: 4,
        bookings: [
          {
            maDon: 101,
            trackingCode: "STAY01",
            trangThai: "IN_PROGRESS",
            date: "2026-12-24",
            endDate: "2026-12-28",
            thuCung: [{ maChiTietDon: 501, tenThuCung: "Milo", trangThai: "IN_PROGRESS", maLoaiPhong: 2, dichVu: [] }],
          },
          {
            maDon: 102,
            trackingCode: "STAY02",
            trangThai: "CONFIRMED",
            date: "2026-12-26",
            endDate: "2026-12-29",
            thuCung: [{ maChiTietDon: 502, tenThuCung: "Bông", trangThai: "NOT_ARRIVED", maLoaiPhong: 3, dichVu: [] }],
          },
          {
            maDon: 103,
            trackingCode: "STAY03",
            trangThai: "IN_PROGRESS",
            date: "2026-12-23",
            endDate: "2026-12-26",
            thuCung: [{ maChiTietDon: 503, tenThuCung: "Mun", trangThai: "READY", maLoaiPhong: 4, dichVu: [] }],
          },
          {
            maDon: 104,
            trackingCode: "STAY04",
            trangThai: "IN_PROGRESS",
            date: "2026-12-20",
            endDate: "2026-12-25",
            thuCung: [{ maChiTietDon: 504, tenThuCung: "Sóc", trangThai: "IN_PROGRESS", maLoaiPhong: 5, dichVu: [] }],
          },
        ],
      },
    });

    const wrapper = mount(HotelStayList, {
      props: { today: "2026-12-26" },
      global: { plugins: [pinia] },
    });
    await flushPromises();

    expect(wrapper.find('[data-testid="stay-group-DANG_O"]').text()).toContain("Milo");
    expect(wrapper.find('[data-testid="stay-group-NHAN_HOM_NAY"]').text()).toContain("Bông");
    expect(wrapper.find('[data-testid="stay-group-TRA_HOM_NAY"]').text()).toContain("Mun");
    expect(wrapper.find('[data-testid="stay-group-QUA_HAN"]').text()).toContain("Sóc");

    await wrapper.get('[data-testid="open-stay-503"]').trigger("click");
    expect(wrapper.emitted("open-booking")?.[0]).toEqual([{ bookingId: 103, petId: 503 }]);
  });

  it("shows empty state when no hotel stays exist", async () => {
    api.getWorkspace.mockResolvedValue({
      success: true,
      data: { bookings: [], trang: 1, kichThuocTrang: 20, tongSo: 0 },
    });

    const wrapper = mount(HotelStayList, {
      props: { today: "2026-12-26" },
      global: { plugins: [pinia] },
    });
    await flushPromises();

    expect(wrapper.text()).toContain("Không có lượt lưu trú nào");
  });

  it("shows 403 / FORBIDDEN error clearly", async () => {
    api.getWorkspace.mockRejectedValueOnce({
      errorCode: "FORBIDDEN",
      message: "Bạn không có quyền xem danh sách lưu trú.",
    });

    const wrapper = mount(HotelStayList, {
      props: { today: "2026-12-26" },
      global: { plugins: [pinia] },
    });
    await flushPromises();

    expect(wrapper.get('[role="alert"]').text()).toContain("Bạn không có quyền xem danh sách lưu trú.");
  });

  it("supports pagination to next page when tongSo exceeds page size", async () => {
    api.getWorkspace
      .mockResolvedValueOnce({
        success: true,
        data: {
          trang: 1,
          kichThuocTrang: 1,
          tongSo: 2,
          bookings: [
            {
              maDon: 201,
              trackingCode: "STAY08",
              trangThai: "IN_PROGRESS",
              date: "2026-12-25",
              endDate: "2026-12-28",
              thuCung: [{ maChiTietDon: 900, tenThuCung: "Bi", trangThai: "IN_PROGRESS", maLoaiPhong: 1, dichVu: [] }],
            },
          ],
        },
      })
      .mockResolvedValueOnce({
        success: true,
        data: {
          trang: 2,
          kichThuocTrang: 1,
          tongSo: 2,
          bookings: [
            {
              maDon: 202,
              trackingCode: "STAY09",
              trangThai: "IN_PROGRESS",
              date: "2026-12-25",
              endDate: "2026-12-28",
              thuCung: [{ maChiTietDon: 901, tenThuCung: "Lu", trangThai: "IN_PROGRESS", maLoaiPhong: 1, dichVu: [] }],
            },
          ],
        },
      });

    const wrapper = mount(HotelStayList, {
      props: { today: "2026-12-26", pageSize: 1 },
      global: { plugins: [pinia] },
    });
    await flushPromises();

    await wrapper.get('[data-testid="stay-next-page"]').trigger("click");
    await flushPromises();

    expect(api.getWorkspace).toHaveBeenLastCalledWith(expect.objectContaining({ trang: 2 }));
    expect(wrapper.text()).toContain("Lu");
  });
});
