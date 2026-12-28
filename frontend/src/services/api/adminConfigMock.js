/**
 * In-memory mock for adminConfigService (mock mode only). Shapes follow docs/design/api-contract.md
 * (CatalogDto, CapacitySettingsDto, SlotDto). State lives in this module, never in localStorage.
 */
const SIZES = ["S", "M", "L", "XL"];
const ok = (data, message = "Thao tác thành công") => Promise.resolve({ success: true, data, message });
const fail = (errorCode, message, errors = []) => Promise.reject({ success: false, errorCode, message, errors });
const prices = (base) => SIZES.map((maSize, i) => ({ maSize, donGia: base * (i + 1) }));
const clone = (value) => JSON.parse(JSON.stringify(value));

function initialState() {
  const dichVu = [
    { maDichVu: 1, tenDichVu: "Tắm vệ sinh", loaiDichVu: "SPA", thoiLuongPhut: 60, yeuCauTiemChung: false, bangGia: prices(100000), moTa: "Tắm cơ bản", dangHoatDong: true },
    { maDichVu: 2, tenDichVu: "Cắt tỉa cũ", loaiDichVu: "SPA", thoiLuongPhut: 90, yeuCauTiemChung: false, bangGia: prices(80000), moTa: null, dangHoatDong: false },
  ];
  return {
    dichVu,
    combo: [
      { maCombo: 1, tenCombo: "Combo cơ bản", thanhPhan: [clone(dichVu[0])], bangGia: prices(90000), moTa: null, dangHoatDong: true },
    ],
    khoangSize: [
      { maSize: "S", tuKg: 0, denKg: 5 },
      { maSize: "M", tuKg: 5, denKg: 15 },
      { maSize: "L", tuKg: 15, denKg: 25 },
      { maSize: "XL", tuKg: 25, denKg: null },
    ],
    loaiPhong: [{ maLoaiPhong: 1, tenPhong: "Phòng thường", giaMoiDem: 200000, soLuongPhong: 5, dangHoatDong: true }],
    ca: [
      { maCa: 1, tenCa: "Ca sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00", sucChuaPet: 6, tranPhut: 360, dangHoatDong: true },
      { maCa: 2, tenCa: "Ca chiều", gioBatDau: "13:00:00", gioKetThuc: "17:00:00", sucChuaPet: 6, tranPhut: 360, dangHoatDong: true },
    ],
    ngayNghi: [],
    extension: { otpEmail: true, cocHotel: false, giuCho: false, phienBan: 1 },
    slots: new Map(),
    nextId: 100,
  };
}

let state = initialState();

/** Test helper: reset the in-memory state. */
export function resetAdminConfigMock() {
  state = initialState();
}

function eachDay(from, to) {
  const days = [];
  const cursor = new Date(`${from}T00:00:00Z`);
  const end = new Date(`${to}T00:00:00Z`);
  while (cursor <= end && days.length < 31) {
    days.push(cursor.toISOString().slice(0, 10));
    cursor.setUTCDate(cursor.getUTCDate() + 1);
  }
  return days;
}

function slotFor(ngay, ca) {
  const key = `${ngay}:${ca.maCa}`;
  if (!state.slots.has(key)) {
    state.slots.set(key, {
      maKhungGio: state.nextId++, ngay, maCa: ca.maCa, moNhanKhach: true,
      tongSlot: ca.sucChuaPet, slotDaDat: 0, phutDaGiu: 0, tranPhut: ca.tranPhut,
    });
  }
  return state.slots.get(key);
}

const withoutRequestId = ({ requestId: _ignored, ...rest }) => rest;
const byService = (ids) => ids.map((id) => clone(state.dichVu.find((s) => s.maDichVu === id))).filter(Boolean);

export const adminConfigMock = {
  getCatalog: () =>
    ok(clone({ dichVu: state.dichVu, combo: state.combo, loaiPhong: state.loaiPhong, khoangSize: state.khoangSize })),

  createService(body) {
    const item = { maDichVu: state.nextId++, moTa: null, ...withoutRequestId(body) };
    state.dichVu.push(item);
    return ok(clone(item), "Tạo dịch vụ thành công.");
  },

  patchService(id, body) {
    const item = state.dichVu.find((s) => s.maDichVu === Number(id));
    if (!item) return fail("NOT_FOUND", "Không tìm thấy dịch vụ.");
    Object.assign(item, withoutRequestId(body));
    return ok(clone(item), "Cập nhật dịch vụ thành công.");
  },

  createCombo(body) {
    const { maDichVu = [], ...rest } = withoutRequestId(body);
    const item = { maCombo: state.nextId++, moTa: null, ...rest, thanhPhan: byService(maDichVu) };
    state.combo.push(item);
    return ok(clone(item), "Tạo combo thành công.");
  },

  patchCombo(id, body) {
    const item = state.combo.find((c) => c.maCombo === Number(id));
    if (!item) return fail("NOT_FOUND", "Không tìm thấy combo.");
    const { maDichVu, ...rest } = withoutRequestId(body);
    Object.assign(item, rest);
    if (maDichVu) item.thanhPhan = byService(maDichVu);
    return ok(clone(item), "Cập nhật combo thành công.");
  },

  putWeightBands(body) {
    state.khoangSize = clone(body.khoangSize);
    return ok(clone(state.khoangSize), "Cập nhật khoảng cân nặng thành công.");
  },

  getCapacitySettings: () =>
    ok(clone({ ca: state.ca, loaiPhong: state.loaiPhong, ngayNghi: state.ngayNghi, extension: state.extension })),

  getSlots({ tuNgay, denNgay }) {
    const out = [];
    for (const ngay of eachDay(tuNgay, denNgay)) {
      for (const ca of [...state.ca].sort((a, b) => a.gioBatDau.localeCompare(b.gioBatDau))) out.push(clone(slotFor(ngay, ca)));
    }
    return ok(out);
  },

  putShift(id, body) {
    const ca = state.ca.find((c) => c.maCa === Number(id));
    if (!ca) return fail("NOT_FOUND", "Không tìm thấy ca.");
    Object.assign(ca, withoutRequestId(body));
    return ok(clone(ca), "Cập nhật ca thành công.");
  },

  putSlot(date, shiftId, body) {
    const ca = state.ca.find((c) => c.maCa === Number(shiftId));
    if (!ca) return fail("NOT_FOUND", "Không tìm thấy ca.");
    if (body.moNhanKhach && state.ngayNghi.some((h) => h.ngay === date))
      return fail("CONFLICT", "Ngày nghỉ không thể mở nhận khách.");
    const slot = slotFor(date, ca);
    if (body.tongSlot < slot.slotDaDat)
      return fail("VALIDATION_FAILED", "Tổng slot không được nhỏ hơn số đã đặt.", [{ field: "tongSlot", message: "Tổng slot không được nhỏ hơn số đã đặt." }]);
    Object.assign(slot, withoutRequestId(body));
    return ok(clone(slot), "Cập nhật khung giờ đặt lịch thành công.");
  },

  putHoliday(date, body) {
    state.ngayNghi = state.ngayNghi.filter((h) => h.ngay !== date);
    if (body.nghiNhanKhach) state.ngayNghi.push({ ngay: date, nghiNhanKhach: true, lyDo: body.lyDo });
    return ok({ ngay: date, nghiNhanKhach: !!body.nghiNhanKhach, lyDo: body.lyDo }, "Cập nhật ngày nghỉ thành công.");
  },

  patchRoomType(id, body) {
    const room = state.loaiPhong.find((r) => r.maLoaiPhong === Number(id));
    if (!room) return fail("NOT_FOUND", "Không tìm thấy loại phòng.");
    Object.assign(room, withoutRequestId(body));
    return ok(clone(room), "Cập nhật loại phòng thành công.");
  },
};
