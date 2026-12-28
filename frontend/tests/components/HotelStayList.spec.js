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
    tenKhachHang: "Khách A",
    soDienThoai: "0901234567",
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

function deferred() {
  let resolve, reject;
  const promise = new Promise((res, rej) => { resolve = res; reject = rej; });
  return { promise, resolve, reject };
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
      return { success: true, data: { items: items.slice(0, kichThuocTrang), trang, kichThuocTrang, tongSo: items.length } };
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
    expect(api.getHotelStays).toHaveBeenCalledWith({ nhom: "NHAN_HOM_NAY", trang: 1, kichThuocTrang: 20 });
    expect(wrapper.get('[data-testid="stay-group-NHAN_HOM_NAY"]').text()).toContain("Bông");

    await wrapper.get('[data-testid="filter-TRA_HOM_NAY"]').trigger("click");
    await flushPromises();
    expect(wrapper.get('[data-testid="stay-group-TRA_HOM_NAY"]').text()).toContain("Mun");

    await wrapper.get('[data-testid="filter-QUA_HAN"]').trigger("click");
    await flushPromises();
    expect(wrapper.get('[data-testid="filter-QUA_HAN"]').text()).toContain("Quá hạn trả");
    expect(wrapper.get('[data-testid="overdue-physical-check-notice"]').text()).toContain("kiểm tra phòng thực tế");
    expect(wrapper.text()).toContain("Sóc");
    expect(wrapper.text()).toContain("Chờ trả lại");
  });

  it("shows empty state and 403 error clearly", async () => {
    api.getHotelStays.mockResolvedValue({ success: true, data: { trang: 1, kichThuocTrang: 20, tongSo: 0, items: [] } });
    const wrapper = mount(HotelStayList, { global: { plugins: [pinia] } });
    await flushPromises();
    expect(wrapper.text()).toContain("Không có lượt lưu trú nào");

    api.getHotelStays.mockImplementation(async ({ nhom, kichThuocTrang }) => {
      if (nhom === "NHAN_HOM_NAY" && kichThuocTrang === 20) {
        throw { errorCode: "FORBIDDEN", message: "Thiếu quyền BOOKING_APPROVE." };
      }
      return { success: true, data: { trang: 1, kichThuocTrang, tongSo: 0, items: [] } };
    });
    await wrapper.get('[data-testid="filter-NHAN_HOM_NAY"]').trigger("click");
    await flushPromises();
    expect(wrapper.get('[role="alert"]').text()).toContain("Không có quyền truy cập (403)");
    expect(wrapper.get('[role="alert"]').text()).toContain("Thiếu quyền BOOKING_APPROVE.");
  });

  it("supports pagination to page 2 pet 3, steps back on empty page, and reports when refreshed pet left filter", async () => {
    let mainCalls = 0;
    api.getHotelStays.mockImplementation(async ({ nhom, trang = 1, kichThuocTrang = 2 }) => {
      if (nhom !== "DANG_O" || kichThuocTrang === 1) {
        return { success: true, data: { trang: 1, kichThuocTrang: 1, tongSo: 0, items: [] } };
      }
      mainCalls++;
      if (mainCalls === 1) {
        return {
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
        };
      }
      if (mainCalls === 2) {
        return {
          success: true,
          data: {
            trang: 2,
            kichThuocTrang: 2,
            tongSo: 3,
            items: [makeStay({ maDon: 203, maChiTietDon: 903, tenThuCung: "Lu" })],
          },
        };
      }
      if (mainCalls === 3) {
        return { success: true, data: { trang: 2, kichThuocTrang: 2, tongSo: 2, items: [] } };
      }
      return {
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
      };
    });

    const wrapper = mount(HotelStayList, {
      props: { pageSize: 2 },
      global: { plugins: [pinia] },
    });
    await flushPromises();

    await wrapper.get('[data-testid="stay-next-page"]').trigger("click");
    await flushPromises();
    expect(api.getHotelStays).toHaveBeenCalledWith({ nhom: "DANG_O", trang: 2, kichThuocTrang: 2 });
    expect(wrapper.text()).toContain("Lu");

    await wrapper.vm.refresh({ checkPetId: 903 });
    await flushPromises();
    expect(api.getHotelStays).toHaveBeenCalledWith({ nhom: "DANG_O", trang: 1, kichThuocTrang: 2 });
    expect(wrapper.get('[data-testid="stay-status-notice"]').text()).toContain("đã rời khỏi nhóm lọc");
  });

  it("Task 8: tải số lượng 4 nhóm (3 nhóm phụ kichThuocTrang=1) và ghi – khi một nhóm phụ lỗi", async () => {
    api.getHotelStays.mockImplementation(async ({ nhom, kichThuocTrang }) => {
      if (nhom === "DANG_O") {
        return { success: true, data: { trang: 1, kichThuocTrang, tongSo: 4, items: [makeStay()] } };
      }
      if (nhom === "NHAN_HOM_NAY") {
        return { success: true, data: { trang: 1, kichThuocTrang, tongSo: 2, items: [] } };
      }
      if (nhom === "TRA_HOM_NAY") {
        throw new Error("timeout");
      }
      return { success: true, data: { trang: 1, kichThuocTrang, tongSo: 1, items: [] } };
    });

    const wrapper = mount(HotelStayList, {
      props: { today: "2026-12-27", initialGroup: "DANG_O" },
      global: { plugins: [pinia] },
    });
    await flushPromises();

    expect(api.getHotelStays).toHaveBeenCalledWith({ nhom: "DANG_O", trang: 1, kichThuocTrang: 20 });
    expect(api.getHotelStays).toHaveBeenCalledWith({ nhom: "NHAN_HOM_NAY", trang: 1, kichThuocTrang: 1 });
    expect(api.getHotelStays).toHaveBeenCalledWith({ nhom: "TRA_HOM_NAY", trang: 1, kichThuocTrang: 1 });
    expect(api.getHotelStays).toHaveBeenCalledWith({ nhom: "QUA_HAN", trang: 1, kichThuocTrang: 1 });

    expect(wrapper.get('[data-testid="stay-count-DANG_O"]').text()).toBe("4");
    expect(wrapper.get('[data-testid="stay-count-NHAN_HOM_NAY"]').text()).toBe("2");
    expect(wrapper.get('[data-testid="stay-count-TRA_HOM_NAY"]').text()).toBe("–");
    expect(wrapper.get('[data-testid="stay-count-QUA_HAN"]').text()).toBe("1");
    expect(wrapper.get('[data-testid="stay-group-DANG_O"]').text()).toContain("Pet QA");
    wrapper.unmount();
  });

  it("Task 8 (AC17): hiển thị tên chủ, link gọi tel:, vạch đêm, trễ ngày với nút gọi và trạng thái Sẵn sàng đón", async () => {
    api.getHotelStays.mockImplementation(async ({ nhom, kichThuocTrang }) => {
      if (nhom === "DANG_O" && kichThuocTrang === 20) {
        return {
          success: true,
          data: {
            trang: 1,
            kichThuocTrang,
            tongSo: 3,
            items: [
              makeStay({
                maDon: 51,
                maChiTietDon: 501,
                tenThuCung: "Bông",
                tenKhachHang: "Trần Lan",
                soDienThoai: "0901234567",
                ngayNhan: "2026-12-25",
                ngayTra: "2026-12-30",
                trangThai: "IN_PROGRESS",
              }),
              makeStay({
                maDon: 52,
                maChiTietDon: 502,
                tenThuCung: "Mun",
                tenKhachHang: "Khách A",
                soDienThoai: "0909998877",
                ngayNhan: "2026-12-23",
                ngayTra: "2026-12-25",
                trangThai: "READY",
                quaHan: true,
              }),
              makeStay({
                maDon: 53,
                maChiTietDon: 503,
                tenThuCung: "Mít",
                tenKhachHang: "Lê Minh",
                soDienThoai: "0901112233",
                ngayNhan: "2026-12-27",
                ngayTra: "2026-12-27",
                trangThai: "IN_PROGRESS",
              }),
            ],
          },
        };
      }
      return { success: true, data: { trang: 1, kichThuocTrang, tongSo: 0, items: [] } };
    });

    const wrapper = mount(HotelStayList, {
      props: { today: "2026-12-27", initialGroup: "DANG_O" },
      global: { plugins: [pinia] },
    });
    await flushPromises();

    const row1 = wrapper.get('[data-testid="stay-row-501"]');
    expect(row1.text()).toContain("Trần Lan");
    expect(row1.get('a[href="tel:0901234567"]').text()).toContain("0901234567");
    expect(row1.text()).toContain("Đã ở 2 trên 5 đêm");
    expect(row1.find('[data-testid="stay-nights-bar-501"]').attributes("aria-hidden")).toBe("true");

    const row2 = wrapper.get('[data-testid="stay-row-502"]');
    expect(row2.text()).toContain("Trễ 2 ngày");
    expect(row2.text()).toContain("Sẵn sàng đón");
    const callBtn = row2.get('[data-testid="stay-call-502"]');
    expect(callBtn.text()).toContain("Gọi Khách A");
    expect(callBtn.attributes("href")).toBe("tel:0909998877");

    // Nhận và trả cùng ngày (total=0) không vẽ vạch đêm
    const row3 = wrapper.get('[data-testid="stay-row-503"]');
    expect(row3.find('[data-testid="stay-nights-bar-503"]').exists()).toBe(false);
    wrapper.unmount();
  });

  it("Task 8: đổi nhóm nhanh không để số đếm của lần đọc cũ về muộn đè lên số mới", async () => {
    const slowOldCount = deferred();
    let switched = false;
    api.getHotelStays.mockImplementation(({ nhom, kichThuocTrang }) => {
      if (!switched && nhom === "QUA_HAN" && kichThuocTrang === 1) return slowOldCount.promise;
      if (switched && nhom === "QUA_HAN" && kichThuocTrang === 1) {
        return Promise.resolve({ success: true, data: { trang: 1, kichThuocTrang: 1, tongSo: 9, items: [] } });
      }
      return Promise.resolve({ success: true, data: { trang: 1, kichThuocTrang, tongSo: 1, items: [] } });
    });

    const wrapper = mount(HotelStayList, {
      props: { today: "2026-12-27", initialGroup: "DANG_O" },
      global: { plugins: [pinia] },
    });
    await flushPromises();

    switched = true;
    await wrapper.get('[data-testid="filter-NHAN_HOM_NAY"]').trigger("click");
    await flushPromises();
    expect(wrapper.get('[data-testid="stay-count-QUA_HAN"]').text()).toBe("9");

    slowOldCount.resolve({ success: true, data: { trang: 1, kichThuocTrang: 1, tongSo: 1, items: [] } });
    await flushPromises();
    expect(wrapper.get('[data-testid="stay-count-QUA_HAN"]').text()).toBe("9");
    wrapper.unmount();
  });
});
