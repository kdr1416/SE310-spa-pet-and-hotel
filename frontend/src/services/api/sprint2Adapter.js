import httpClient from "./httpClient";
import {
  buildMultipartFormData,
  ensureRequestId,
  hasText,
  normalizeLookupPhone,
  normalizePhone,
  requirePositiveInt,
  validationError,
} from "./adapterHelpers";

function toServiceSelectionDto(selection, defaultSlotId, field) {
  const { maDichVu, maCombo } = selection;
  const maKhungGio = selection.maKhungGio ?? defaultSlotId;
  requirePositiveInt(maKhungGio, `${field}.maKhungGio`, "Cần mã khung giờ hợp lệ.");
  if ((maDichVu == null) === (maCombo == null)) {
    throw validationError(field, "Chọn đúng một dịch vụ hoặc combo.");
  }
  return { maDichVu, maCombo, maKhungGio };
}

function buildBookingCreateForm(payload) {
  const maKhungGio = requirePositiveInt(
    payload.maKhungGio,
    "maKhungGio",
    "Cần mã khung giờ đặt lịch hợp lệ.",
  );
  if (!hasText(payload.ngayTra)) {
    throw validationError("ngayTra", "Cần ngày trả hợp lệ.");
  }
  const lienHe = {
    hoTen: payload.lienHe?.hoTen,
    soDienThoai: normalizePhone(payload.lienHe?.soDienThoai),
    email: payload.lienHe?.email,
  };
  const pets = payload.thuCung ?? [];
  if (!Array.isArray(pets) || pets.length === 0) {
    throw validationError("thuCung", "Cần ít nhất một thú cưng.");
  }

  const files = new Map();
  const explicitKeys = new Set(pets.map((pet) => pet.vaccinationFileKey));
  const thuCung = pets.map((pet, index) => {
    const selections = (pet.dichVu ?? []).map((selection, sIdx) =>
      toServiceSelectionDto(selection, maKhungGio, `thuCung[${index}].dichVu[${sIdx}]`),
    );
    const dto = {
      maThuCung: pet.maThuCung,
      tenThuCung: pet.tenThuCung,
      loaiPet: pet.loaiPet,
      giong: pet.giong,
      canNangKhaiBao: pet.canNangKhaiBao,
      loaiLong: pet.loaiLong,
      ghiChuDiUng: pet.ghiChuDiUng,
      maLoaiPhong: pet.maLoaiPhong,
      dichVu: selections,
      maHoSoTiemChung: pet.maHoSoTiemChung,
      chamSocRieng: pet.chamSocRieng,
    };

    const file = pet.vaccinationFile;
    if (file == null && pet.vaccinationFileKey == null) return dto;
    if (!(file instanceof File)) {
      throw validationError(`thuCung[${index}].vaccinationFileKey`, "Ảnh giấy tiêm chủng không hợp lệ.");
    }
    let fileKey = pet.vaccinationFileKey;
    if (fileKey == null) {
      fileKey = `vaccination-${index}`;
      while (explicitKeys.has(fileKey)) fileKey += "-file";
    }
    files.set(fileKey, file);
    return { ...dto, vaccinationFileKey: fileKey };
  });

  const dto = {
    requestId: ensureRequestId(payload),
    lienHe,
    maKhungGio,
    ngayTra: payload.ngayTra,
    maKhungGioTra: payload.maKhungGioTra,
    thuCung,
    ghiChu: payload.ghiChu,
    maKhachHang: payload.maKhachHang,
  };
  return buildMultipartFormData(dto, files);
}

// =========================================================================
// Cụm 1: Đơn tại quầy (E05), Chi tiết đơn (E10b), Hủy tracking (E09),
//        Dời lịch (E13), Gửi lại mã tracking (E50)
// =========================================================================
function createInternalBooking(payload) {
  return httpClient.post("/internal/bookings", buildBookingCreateForm(payload));
}

function getBookingDetail(payload) {
  const bookingId = requirePositiveInt(
    payload.bookingId ?? payload.maDon ?? payload.id,
    "bookingId",
    "Cần mã đơn hợp lệ.",
  );
  return httpClient.get(`/internal/bookings/${bookingId}`);
}

function cancelTrackingBooking(payload) {
  const soDienThoai = normalizePhone(payload.soDienThoai ?? payload.phone);
  const trackingCode = typeof payload.trackingCode === "string"
    ? payload.trackingCode.trim().toUpperCase()
    : "";
  if (!trackingCode) {
    throw validationError("trackingCode", "Cần mã tra cứu hợp lệ.");
  }
  const lyDo = payload.lyDo ?? payload.reason;
  if (!hasText(lyDo)) {
    throw validationError("lyDo", "Cần lý do hủy đơn.");
  }
  return httpClient.post("/tracking/cancel", {
    soDienThoai,
    trackingCode,
    requestId: ensureRequestId(payload),
    lyDo: lyDo.trim(),
  });
}

function rescheduleBooking(payload) {
  const bookingId = requirePositiveInt(
    payload.bookingId ?? payload.maDon ?? payload.id,
    "bookingId",
    "Cần mã đơn hợp lệ.",
  );
  const maKhungGio = requirePositiveInt(
    payload.maKhungGio,
    "maKhungGio",
    "Cần mã khung giờ mới hợp lệ.",
  );
  if (!hasText(payload.ngayTra)) {
    throw validationError("ngayTra", "Cần ngày trả mới hợp lệ.");
  }
  if (!hasText(payload.lyDo)) {
    throw validationError("lyDo", "Cần lý do dời lịch.");
  }
  return httpClient.post(`/internal/bookings/${bookingId}/reschedule`, {
    requestId: ensureRequestId(payload),
    maKhungGio,
    ngayTra: payload.ngayTra,
    lyDo: payload.lyDo.trim(),
  });
}

function resendTracking(payload) {
  const soDienThoai = normalizePhone(payload.soDienThoai ?? payload.phone);
  const email = typeof payload.email === "string" ? payload.email.trim() : "";
  if (!email) {
    throw validationError("email", "Cần email đã dùng khi đặt lịch.");
  }
  return httpClient.post("/tracking/resend", {
    soDienThoai,
    email,
    ngayHen: hasText(payload.ngayHen) ? payload.ngayHen.trim() : undefined,
  });
}

// E39, E40: email code for a public booking.
function sendBookingOtp(payload) {
  return httpClient.post("/otp/challenges", {
    requestId: ensureRequestId(payload),
    mucDich: "BOOKING",
    soDienThoai: normalizePhone(payload.soDienThoai),
    email: payload.email.trim(),
  });
}

function verifyBookingOtp({ challengeId, maOtp }) {
  return httpClient.post("/otp/verify", { challengeId, maOtp });
}

// =========================================================================
// Cụm 2: Tra cứu khách (E06), Sửa thú cưng (E07), Phân công lại KTV (E16),
//        Hoàn tất thành phần Combo (E61), Dịch vụ phát sinh (E20, E21)
// =========================================================================
function lookupCustomer(payload) {
  const soDienThoai = normalizeLookupPhone(payload.soDienThoai ?? payload.phone);
  return httpClient.get("/internal/customers/lookup", { params: { soDienThoai } });
}

function updatePet(payload) {
  const petId = requirePositiveInt(payload.petId ?? payload.maThuCung, "petId", "Cần mã thú cưng hợp lệ.");
  return httpClient.patch(`/internal/pets/${petId}`, {
    requestId: ensureRequestId(payload),
    tenThuCung: hasText(payload.tenThuCung) ? payload.tenThuCung.trim() : undefined,
    giong: hasText(payload.giong) ? payload.giong.trim() : undefined,
    canNang: Number.isFinite(payload.canNang) && payload.canNang > 0 ? payload.canNang : undefined,
    ghiChuDiUng: payload.ghiChuDiUng !== undefined ? payload.ghiChuDiUng : undefined,
    loaiLong: hasText(payload.loaiLong) ? payload.loaiLong.trim() : undefined,
    ngaySinh: hasText(payload.ngaySinh) ? payload.ngaySinh.trim() : undefined,
  });
}

function reassignPet(payload) {
  const petDetailId = requirePositiveInt(
    payload.maChiTietDon ?? payload.id,
    "maChiTietDon",
    "Cần mã chi tiết thú cưng hợp lệ.",
  );
  const maNhanVien = requirePositiveInt(payload.maNhanVien, "maNhanVien", "Cần chọn nhân viên phụ trách.");
  if (!hasText(payload.lyDo)) {
    throw validationError("lyDo", "Cần lý do phân công lại.");
  }
  return httpClient.put(`/internal/booking-pets/${petDetailId}/assignment`, {
    requestId: ensureRequestId(payload),
    maNhanVien,
    lyDo: payload.lyDo.trim(),
  });
}

function completeComboComponent(payload) {
  const orderServiceId = requirePositiveInt(
    payload.maDichVuTrongDon ?? payload.orderServiceId,
    "maDichVuTrongDon",
    "Cần mã dịch vụ trong đơn hợp lệ.",
  );
  const componentId = requirePositiveInt(
    payload.maThanhPhan ?? payload.componentId,
    "maThanhPhan",
    "Cần mã thành phần combo hợp lệ.",
  );
  return httpClient.post(
    `/internal/order-services/${orderServiceId}/components/${componentId}/complete`,
    { requestId: ensureRequestId(payload) },
  );
}

function addExtraService(payload) {
  const petDetailId = requirePositiveInt(
    payload.maChiTietDon ?? payload.id,
    "maChiTietDon",
    "Cần mã chi tiết thú cưng hợp lệ.",
  );
  const maKhungGio = requirePositiveInt(payload.maKhungGio, "maKhungGio", "Cần mã khung giờ hợp lệ.");
  const { maDichVu, maCombo } = payload;
  if ((maDichVu == null) === (maCombo == null)) {
    throw validationError("maDichVu", "Chọn đúng một dịch vụ hoặc combo phát sinh.");
  }
  if (!hasText(payload.lyDo)) {
    throw validationError("lyDo", "Cần lý do thêm dịch vụ phát sinh.");
  }
  return httpClient.post(`/internal/booking-pets/${petDetailId}/extra-services`, {
    requestId: ensureRequestId(payload),
    maDichVu,
    maCombo,
    maKhungGio,
    lyDo: payload.lyDo.trim(),
  });
}

function actExtraService(payload) {
  const extraId = requirePositiveInt(
    payload.maDichVuTrongDon ?? payload.id,
    "maDichVuTrongDon",
    "Cần mã dịch vụ phát sinh hợp lệ.",
  );
  if (!["COMPLETE", "CANCEL"].includes(payload.hanhDong)) {
    throw validationError("hanhDong", "Hành động phải là COMPLETE hoặc CANCEL.");
  }
  return httpClient.post(`/internal/extra-services/${extraId}/actions`, {
    requestId: ensureRequestId(payload),
    hanhDong: payload.hanhDong,
    lyDo: hasText(payload.lyDo) ? payload.lyDo.trim() : undefined,
  });
}

// =========================================================================
// Cụm 3: Cọc 30% (E42, E43), Hoàn cọc (E44, E45, E46),
//        Ngoại lệ bàn giao (E47, E48, E49)
// =========================================================================
function listDeposits(payload = {}) {
  const { trang, kichThuocTrang, tuNgay, denNgay, trangThai } = payload;
  return httpClient.get("/internal/deposits", {
    params: { trang, kichThuocTrang, tuNgay, denNgay, trangThai },
  });
}

function confirmDepositReceipt(payload) {
  const depositId = requirePositiveInt(
    payload.depositId ?? payload.maTienCoc ?? payload.id,
    "depositId",
    "Cần mã yêu cầu cọc hợp lệ.",
  );
  if (!Number.isFinite(payload.soTien) || payload.soTien <= 0) {
    throw validationError("soTien", "Số tiền thu cọc phải lớn hơn 0.");
  }
  if (!["CASH", "BANK_TRANSFER"].includes(payload.phuongThuc)) {
    throw validationError("phuongThuc", "Phương thức thanh toán phải là CASH hoặc BANK_TRANSFER.");
  }
  if (!hasText(payload.giaoDichAt)) {
    throw validationError("giaoDichAt", "Cần thời điểm giao dịch.");
  }
  return httpClient.post(`/internal/deposits/${depositId}/receipts`, {
    requestId: ensureRequestId(payload),
    soTien: payload.soTien,
    phuongThuc: payload.phuongThuc,
    giaoDichAt: payload.giaoDichAt,
    maGiaoDich: hasText(payload.maGiaoDich) ? payload.maGiaoDich.trim() : undefined,
    nganHang: hasText(payload.nganHang) ? payload.nganHang.trim() : undefined,
    ghiChu: hasText(payload.ghiChu) ? payload.ghiChu.trim() : undefined,
  });
}

function listRefunds(payload = {}) {
  const { trang, kichThuocTrang, tuNgay, denNgay, trangThai } = payload;
  return httpClient.get("/admin/refunds", {
    params: { trang, kichThuocTrang, tuNgay, denNgay, trangThai },
  });
}

function createDepositRefund(payload) {
  const depositId = requirePositiveInt(
    payload.depositId ?? payload.maTienCoc ?? payload.id,
    "depositId",
    "Cần mã cọc hợp lệ.",
  );
  if (!Number.isFinite(payload.soTien) || payload.soTien <= 0) {
    throw validationError("soTien", "Số tiền hoàn phải lớn hơn 0.");
  }
  if (!hasText(payload.lyDo)) {
    throw validationError("lyDo", "Cần lý do tạo lệnh hoàn cọc.");
  }
  return httpClient.post(`/admin/deposits/${depositId}/refunds`, {
    requestId: ensureRequestId(payload),
    soTien: payload.soTien,
    lyDo: payload.lyDo.trim(),
  });
}

function confirmRefund(payload) {
  const refundId = requirePositiveInt(
    payload.refundId ?? payload.maHoanCoc ?? payload.id,
    "refundId",
    "Cần mã lệnh hoàn cọc hợp lệ.",
  );
  if (!["CASH", "BANK_TRANSFER"].includes(payload.phuongThuc)) {
    throw validationError("phuongThuc", "Phương thức hoàn tiền không hợp lệ.");
  }
  if (!hasText(payload.hoanAt)) {
    throw validationError("hoanAt", "Cần thời điểm hoàn tiền.");
  }
  if (!hasText(payload.thamChieu)) {
    throw validationError("thamChieu", "Cần mã tham chiếu hoàn tiền.");
  }
  const file = payload.bangChung ?? payload.bangChungFile;
  if (file != null && !(file instanceof File)) {
    throw validationError("bangChung", "Ảnh chứng từ hoàn tiền không hợp lệ.");
  }
  const dto = {
    requestId: ensureRequestId(payload),
    phuongThuc: payload.phuongThuc,
    hoanAt: payload.hoanAt,
    thamChieu: payload.thamChieu.trim(),
    bangChungFileKey: file ? "bangChung" : undefined,
  };
  const files = new Map();
  if (file) files.set("bangChung", file);
  return httpClient.post(
    `/admin/refunds/${refundId}/confirm`,
    buildMultipartFormData(dto, files),
  );
}

function cancelBookingPet(payload) {
  const petDetailId = requirePositiveInt(
    payload.maChiTietDon ?? payload.id,
    "maChiTietDon",
    "Cần mã chi tiết thú cưng hợp lệ.",
  );
  if (!hasText(payload.lyDo)) {
    throw validationError("lyDo", "Cần lý do hủy riêng thú cưng.");
  }
  const soDemDaO = Number.isInteger(payload.soDemDaO) && payload.soDemDaO >= 0 ? payload.soDemDaO : 0;
  const maThanhPhanDaLam = Array.isArray(payload.maThanhPhanDaLam) ? payload.maThanhPhanDaLam : [];
  return httpClient.post(`/admin/booking-pets/${petDetailId}/cancel`, {
    requestId: ensureRequestId(payload),
    lyDo: payload.lyDo.trim(),
    soDemDaO,
    maThanhPhanDaLam,
  });
}

function earlyHandoverPet(payload) {
  const petDetailId = requirePositiveInt(
    payload.maChiTietDon ?? payload.id,
    "maChiTietDon",
    "Cần mã chi tiết thú cưng hợp lệ.",
  );
  if (!hasText(payload.lyDo)) {
    throw validationError("lyDo", "Cần lý do duyệt nhận sớm.");
  }
  return httpClient.post(`/admin/booking-pets/${petDetailId}/early-handover`, {
    requestId: ensureRequestId(payload),
    lyDo: payload.lyDo.trim(),
  });
}

function returnCancelledPet(payload) {
  const petDetailId = requirePositiveInt(
    payload.maChiTietDon ?? payload.id,
    "maChiTietDon",
    "Cần mã chi tiết thú cưng hợp lệ.",
  );
  const body = { requestId: ensureRequestId(payload) };
  if (payload.traTruocQuyetToan === true) {
    if (!hasText(payload.lyDo)) {
      throw validationError("lyDo", "Trả trước quyết toán bắt buộc nhập lý do.");
    }
    body.traTruocQuyetToan = true;
    body.lyDo = payload.lyDo.trim();
  } else if (hasText(payload.lyDo)) {
    body.lyDo = payload.lyDo.trim();
  }
  return httpClient.post(`/internal/booking-pets/${petDetailId}/return-cancelled`, body);
}

function earlyReadyPet(payload) {
  const petDetailId = requirePositiveInt(
    payload.maChiTietDon ?? payload.id,
    "maChiTietDon",
    "Cần mã chi tiết thú cưng hợp lệ.",
  );
  if (!hasText(payload.lyDo)) {
    throw validationError("lyDo", "Cần lý do chốt đón sớm.");
  }
  const maNhatKy = requirePositiveInt(
    payload.maNhatKy,
    "maNhatKy",
    "Cần mã nhật ký bằng chứng đón sớm hợp lệ.",
  );
  if (!Array.isArray(payload.maDichVuBo)) {
    throw validationError("maDichVuBo", "Cần danh sách mã dịch vụ sẽ bỏ.");
  }
  return httpClient.post(`/internal/booking-pets/${petDetailId}/early-ready`, {
    requestId: ensureRequestId(payload),
    lyDo: payload.lyDo.trim(),
    maNhatKy,
    maDichVuBo: payload.maDichVuBo,
  });
}

// =========================================================================
// Cụm 4: Phụ phí (E22a, E22b, E22c) & Thu hồi hóa đơn (E25)
// =========================================================================
function createFee(payload) {
  const bookingId = requirePositiveInt(
    payload.bookingId ?? payload.maDon ?? payload.id,
    "bookingId",
    "Cần mã đơn hợp lệ.",
  );
  if (!hasText(payload.tenPhuPhi)) {
    throw validationError("tenPhuPhi", "Cần tên phụ phí.");
  }
  if (!Number.isFinite(payload.soTien) || payload.soTien <= 0) {
    throw validationError("soTien", "Số tiền phụ phí phải lớn hơn 0.");
  }
  if (!hasText(payload.lyDo)) {
    throw validationError("lyDo", "Cần lý do thêm phụ phí.");
  }
  return httpClient.post(`/internal/bookings/${bookingId}/fees`, {
    requestId: ensureRequestId(payload),
    tenPhuPhi: payload.tenPhuPhi.trim(),
    soTien: payload.soTien,
    lyDo: payload.lyDo.trim(),
    maChiTietDon: Number.isInteger(payload.maChiTietDon) && payload.maChiTietDon > 0 ? payload.maChiTietDon : undefined,
  });
}

function updateFee(payload) {
  const feeId = requirePositiveInt(payload.feeId ?? payload.maPhuPhi ?? payload.id, "feeId", "Cần mã phụ phí hợp lệ.");
  if (payload.soTien !== undefined && (!Number.isFinite(payload.soTien) || payload.soTien <= 0)) {
    throw validationError("soTien", "Số tiền phụ phí phải lớn hơn 0.");
  }
  return httpClient.patch(`/internal/fees/${feeId}`, {
    requestId: ensureRequestId(payload),
    tenPhuPhi: hasText(payload.tenPhuPhi) ? payload.tenPhuPhi.trim() : undefined,
    soTien: payload.soTien,
    lyDo: hasText(payload.lyDo) ? payload.lyDo.trim() : undefined,
  });
}

function cancelFee(payload) {
  const feeId = requirePositiveInt(payload.feeId ?? payload.maPhuPhi ?? payload.id, "feeId", "Cần mã phụ phí hợp lệ.");
  if (!hasText(payload.lyDo)) {
    throw validationError("lyDo", "Cần lý do hủy phụ phí.");
  }
  return httpClient.post(`/internal/fees/${feeId}/cancel`, {
    requestId: ensureRequestId(payload),
    lyDo: payload.lyDo.trim(),
  });
}

function withdrawInvoice(payload) {
  const invoiceId = requirePositiveInt(
    payload.invoiceId ?? payload.maHoaDon ?? payload.id,
    "invoiceId",
    "Cần mã hóa đơn hợp lệ.",
  );
  if (!hasText(payload.lyDo)) {
    throw validationError("lyDo", "Cần lý do thu hồi hóa đơn.");
  }
  return httpClient.post(`/internal/invoices/${invoiceId}/withdraw`, {
    requestId: ensureRequestId(payload),
    lyDo: payload.lyDo.trim(),
  });
}

// =========================================================================
// Cụm 5: Lịch làm việc & Ca kíp (E54, E28, E29, E27, E55)
// =========================================================================
function createShiftWindow(payload) {
  if (!hasText(payload.tuNgay) || !hasText(payload.denNgay)) {
    throw validationError("tuNgay", "Cần khoảng ngày đợt đăng ký hợp lệ.");
  }
  if (!hasText(payload.moAt) || !hasText(payload.dongAt)) {
    throw validationError("moAt", "Cần thời điểm mở và đóng đợt đăng ký.");
  }
  return httpClient.post("/admin/shift-windows", {
    requestId: ensureRequestId(payload),
    tuNgay: payload.tuNgay,
    denNgay: payload.denNgay,
    moAt: payload.moAt,
    dongAt: payload.dongAt,
  });
}

function listShiftWindows() {
  return httpClient.get("/internal/shift-windows");
}

function cancelShiftRegistration(payload) {
  const regId = requirePositiveInt(
    payload.maDangKy ?? payload.id,
    "maDangKy",
    "Cần mã đăng ký ca hợp lệ.",
  );
  return httpClient.post(`/internal/shift-registrations/${regId}/cancel`, {
    requestId: ensureRequestId(payload),
    lyDo: hasText(payload.lyDo) ? payload.lyDo.trim() : undefined,
  });
}

function registerShift(payload) {
  if (!hasText(payload.ngay)) {
    throw validationError("ngay", "Cần ngày đăng ký ca.");
  }
  const maCa = requirePositiveInt(payload.maCa, "maCa", "Cần chọn ca hợp lệ.");
  return httpClient.post("/internal/shift-registrations", {
    requestId: ensureRequestId(payload),
    ngay: payload.ngay,
    maCa,
  });
}

function decideShiftRegistration(payload) {
  const regId = requirePositiveInt(
    payload.maDangKy ?? payload.id,
    "maDangKy",
    "Cần mã đăng ký ca hợp lệ.",
  );
  if (!["APPROVE", "REJECT"].includes(payload.quyetDinh)) {
    throw validationError("quyetDinh", "Quyết định phải là APPROVE hoặc REJECT.");
  }
  return httpClient.post(`/admin/shift-registrations/${regId}/decision`, {
    requestId: ensureRequestId(payload),
    quyetDinh: payload.quyetDinh,
    lyDo: hasText(payload.lyDo) ? payload.lyDo.trim() : undefined,
  });
}

function getWorkSchedule(payload = {}) {
  const { tuNgay, denNgay, maNhanVien } = payload;
  if (!hasText(tuNgay) || !hasText(denNgay)) {
    throw validationError("tuNgay", "Cần ngày bắt đầu và ngày kết thúc.");
  }
  const start = Date.parse(`${tuNgay}T00:00:00Z`);
  const end = Date.parse(`${denNgay}T00:00:00Z`);
  if (!Number.isFinite(start) || !Number.isFinite(end) || end < start) {
    throw validationError("denNgay", "Khoảng ngày không hợp lệ.", "INVALID_DATE_RANGE");
  }
  const inclusiveDays = Math.floor((end - start) / 86400000) + 1;
  if (inclusiveDays > 90) {
    throw validationError("denNgay", "Khoảng ngày tối đa 90 ngày.", "INVALID_DATE_RANGE");
  }
  const params = { tuNgay, denNgay };
  if (Number.isInteger(maNhanVien) && maNhanVien > 0) {
    params.maNhanVien = maNhanVien;
  }
  return httpClient.get("/internal/work-schedule", { params });
}

function transferShiftRegistration(payload) {
  const regId = requirePositiveInt(
    payload.maDangKy ?? payload.id,
    "maDangKy",
    "Cần mã đăng ký ca hợp lệ.",
  );
  if (!hasText(payload.ngay)) {
    throw validationError("ngay", "Cần ngày điều chuyển mới.");
  }
  const maCa = requirePositiveInt(payload.maCa, "maCa", "Cần ca điều chuyển mới.");
  if (!hasText(payload.lyDo)) {
    throw validationError("lyDo", "Cần lý do điều chuyển ca.");
  }
  return httpClient.post(`/admin/shift-registrations/${regId}/transfer`, {
    requestId: ensureRequestId(payload),
    ngay: payload.ngay,
    maCa,
    lyDo: payload.lyDo.trim(),
  });
}

// =========================================================================
// Cụm 6: Đánh giá khách hàng (E35, E36) & Ngoại lệ ảnh thành phẩm (E52)
// =========================================================================
function createTrackingReview(payload) {
  const soDienThoai = normalizePhone(payload.soDienThoai ?? payload.phone);
  const trackingCode = typeof payload.trackingCode === "string"
    ? payload.trackingCode.trim().toUpperCase()
    : "";
  if (!trackingCode) {
    throw validationError("trackingCode", "Cần mã tra cứu hợp lệ.");
  }
  const soSao = Number(payload.soSao ?? payload.rating);
  if (!Number.isInteger(soSao) || soSao < 1 || soSao > 5) {
    throw validationError("soSao", "Số sao đánh giá phải từ 1 đến 5.");
  }
  const binhLuan = payload.binhLuan ?? payload.note;
  return httpClient.post("/tracking/reviews", {
    requestId: ensureRequestId(payload),
    soDienThoai,
    trackingCode,
    soSao,
    binhLuan: hasText(binhLuan) ? binhLuan.trim() : undefined,
    maChiTietDon: Number.isInteger(payload.maChiTietDon) && payload.maChiTietDon > 0 ? payload.maChiTietDon : undefined,
    maDichVuTrongDon: Number.isInteger(payload.maDichVuTrongDon) && payload.maDichVuTrongDon > 0 ? payload.maDichVuTrongDon : undefined,
  });
}

function listAdminReviews(payload = {}) {
  const { trang = 1, kichThuocTrang = 20, soSao } = payload;
  return httpClient.get("/admin/reviews", {
    params: {
      trang,
      kichThuocTrang,
      soSao: Number.isInteger(soSao) && soSao >= 1 && soSao <= 5 ? soSao : undefined,
    },
  });
}

function approvePhotoException(payload) {
  const petDetailId = requirePositiveInt(
    payload.maChiTietDon ?? payload.id,
    "maChiTietDon",
    "Cần mã chi tiết thú cưng hợp lệ.",
  );
  if (!hasText(payload.lyDo)) {
    throw validationError("lyDo", "Cần lý do duyệt ngoại lệ ảnh thành phẩm.");
  }
  return httpClient.post(`/admin/booking-pets/${petDetailId}/photo-exception`, {
    requestId: ensureRequestId(payload),
    lyDo: payload.lyDo.trim(),
  });
}

const operations = new Map([
  ["createInternalBooking", { mutation: true, call: createInternalBooking }],
  ["getBookingDetail", { mutation: false, call: getBookingDetail }],
  ["cancelTrackingBooking", { mutation: true, call: cancelTrackingBooking }],
  ["rescheduleBooking", { mutation: true, call: rescheduleBooking }],
  ["resendTracking", { mutation: false, call: resendTracking }],
  ["sendBookingOtp", { mutation: false, call: sendBookingOtp }],
  ["verifyBookingOtp", { mutation: false, call: verifyBookingOtp }],
  ["lookupCustomer", { mutation: false, call: lookupCustomer }],
  ["updatePet", { mutation: true, call: updatePet }],
  ["reassignPet", { mutation: true, call: reassignPet }],
  ["completeComboComponent", { mutation: true, call: completeComboComponent }],
  ["addExtraService", { mutation: true, call: addExtraService }],
  ["actExtraService", { mutation: true, call: actExtraService }],
  ["listDeposits", { mutation: false, call: listDeposits }],
  ["confirmDepositReceipt", { mutation: true, call: confirmDepositReceipt }],
  ["listRefunds", { mutation: false, call: listRefunds }],
  ["createDepositRefund", { mutation: true, call: createDepositRefund }],
  ["confirmRefund", { mutation: true, call: confirmRefund }],
  ["cancelBookingPet", { mutation: true, call: cancelBookingPet }],
  ["earlyHandoverPet", { mutation: true, call: earlyHandoverPet }],
  ["returnCancelledPet", { mutation: true, call: returnCancelledPet }],
  ["createFee", { mutation: true, call: createFee }],
  ["addSurcharge", { mutation: true, call: createFee }],
  ["updateFee", { mutation: true, call: updateFee }],
  ["cancelFee", { mutation: true, call: cancelFee }],
  ["withdrawInvoice", { mutation: true, call: withdrawInvoice }],
  ["createShiftWindow", { mutation: true, call: createShiftWindow }],
  ["listShiftWindows", { mutation: false, call: listShiftWindows }],
  ["registerShift", { mutation: true, call: registerShift }],
  ["cancelShiftRegistration", { mutation: true, call: cancelShiftRegistration }],
  ["decideShiftRegistration", { mutation: true, call: decideShiftRegistration }],
  ["getWorkSchedule", { mutation: false, call: getWorkSchedule }],
  ["transferShiftRegistration", { mutation: true, call: transferShiftRegistration }],
  ["createTrackingReview", { mutation: true, call: createTrackingReview }],
  ["listAdminReviews", { mutation: false, call: listAdminReviews }],
  ["approvePhotoException", { mutation: true, call: approvePhotoException }],
  ["earlyReadyPet", { mutation: true, call: earlyReadyPet }],
]);

export function supportsSprint2Action(action) {
  return operations.has(action);
}

export function isSprint2Mutation(action) {
  return operations.get(action)?.mutation === true;
}

export async function callSprint2Operation(action, payload = {}) {
  return operations.get(action).call(payload);
}

