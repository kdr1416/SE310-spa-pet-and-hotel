<template>
  <div class="space-y-5">
    <h2>{{ booking.trackingCode }} · {{ booking.trangThai }}</h2>
    <CustomerRiskBadge :warning="booking.canhBao" />
    <div v-if="error" ref="errorSummary" role="alert" tabindex="-1" class="panel text-red-800">{{ error }}<ul><li v-for="(item, i) in errors" :key="i">{{ item.message ?? item }}</li></ul></div>
    <p v-if="message" role="status">{{ message }}</p>
    <section v-if="booking.tienCoc" data-testid="booking-deposit-panel" class="panel space-y-3">
      <h3>Tiền cọc 30% · {{ booking.tienCoc.trangThaiYeuCau }}</h3>
      <p class="text-sm">Yêu cầu: {{ money(booking.tienCoc.soTienYeuCau) }} · Thực nhận: {{ money(booking.tienCoc.thucNhan) }} · Khấu trừ: {{ money(booking.tienCoc.khauTru) }} · Đã hoàn: {{ money(booking.tienCoc.daHoan) }}</p>
      <form v-if="booking.tienCoc.trangThaiYeuCau === 'CHO_THU' && auth.can('DEPOSIT_CONFIRM')" data-testid="inline-deposit-form" class="grid gap-3 sm:grid-cols-2" @submit.prevent="confirmDeposit">
        <label class="label">Số tiền thực nhận (VND) *<input v-model.number="depositForm.soTien" data-testid="deposit-amount" type="number" min="1" step="1" class="field" required :disabled="locked" /></label>
        <label class="label">Phương thức *<select v-model="depositForm.phuongThuc" class="field" :disabled="locked"><option value="BANK_TRANSFER">Chuyển khoản</option><option value="CASH">Tiền mặt</option></select></label>
        <label class="label">Mã giao dịch<input v-model="depositForm.maGiaoDich" class="field" maxlength="150" :disabled="locked" /></label>
        <label class="label">Ghi chú<input v-model="depositForm.ghiChu" class="field" :disabled="locked" /></label>
        <button type="submit" class="btn-primary sm:col-span-2 justify-self-start" :disabled="busy">{{ depositUncertain ? 'Thử lại thu cọc' : 'Xác nhận thu cọc' }}</button>
      </form>
    </section>
    <form v-if="booking.trangThai === 'PENDING' && auth.can('BOOKING_APPROVE')" class="panel space-y-3" @submit.prevent="review('CONFIRMED')">
      <label class="label">Lý do từ chối (nếu từ chối)<textarea v-model="rejection" class="field" :disabled="locked" maxlength="1000" /></label>
      <button v-if="!reviewUncertain" class="btn-primary" :disabled="busy || intakeUncertain" type="submit">Xác nhận đơn</button>
      <button v-if="!reviewUncertain" class="btn ml-3" :disabled="busy || intakeUncertain" type="button" @click="review('CANCELLED')">Từ chối đơn</button>
      <button v-if="reviewUncertain" class="btn-primary" :disabled="busy || intakeUncertain" type="button" @click="review(reviewDecision)">{{ reviewDecision === 'CONFIRMED' ? 'Thử lại xác nhận đơn' : 'Thử lại từ chối đơn' }}</button>
    </form>
    <form v-if="canReschedule" data-testid="reschedule-form" class="panel space-y-3" @submit.prevent="reschedule">
      <h3>Dời lịch hẹn</h3>
      <fieldset :disabled="locked" class="grid gap-3 sm:grid-cols-2">
        <label class="label">Ngày nhận mới *<input v-model="rescheduleForm.ngay" data-testid="reschedule-date" class="field" type="date" required @change="loadRescheduleShifts" /></label>
        <label class="label">Ca mới *<select v-model.number="rescheduleForm.maKhungGio" data-testid="reschedule-slot" class="field" required><option value="">Chọn ca</option><option v-for="s in rescheduleShifts" :key="s.maCa" :value="s.maKhungGio" :disabled="!s.moNhanKhach || !s.maKhungGio">{{ s.tenCa }} · {{ s.gioBatDau }}–{{ s.gioKetThuc }}</option></select></label>
        <label class="label">Ngày trả mới *<input v-model="rescheduleForm.ngayTra" data-testid="reschedule-checkout" class="field" type="date" required /></label>
        <label class="label">Lý do dời lịch *<input v-model="rescheduleForm.lyDo" data-testid="reschedule-reason" class="field" maxlength="1000" required /></label>
      </fieldset>
      <button type="submit" class="btn" :disabled="busy">{{ rescheduleUncertain ? 'Thử lại dời lịch' : 'Xác nhận dời lịch' }}</button>
    </form>
    <p v-if="reviewUncertain || intakeUncertain || rescheduleUncertain" role="status">Chưa rõ kết quả. Thử lại cùng yêu cầu trước khi thao tác khác.</p>
    <article v-for="pet in booking.thuCung" :key="pet.maChiTietDon" class="panel space-y-3">
      <h3>{{ pet.tenThuCung }} · {{ pet.trangThai }}</h3>
      <p>{{ pet.dichVu.map(service => service.tenDichVu).join(', ') }}<span v-if="pet.maLoaiPhong"> · Phòng #{{ pet.maLoaiPhong }}</span></p>
      <ul v-if="pet.dichVu.length" class="space-y-1 text-sm">
        <li v-for="svc in pet.dichVu" :key="svc.maDichVuTrongDon" class="flex flex-wrap items-center justify-between gap-2">
          <span>{{ svc.tenDichVu }} · {{ svc.trangThai }}</span>
          <button
            v-if="svc.trangThai === 'CHO_THUC_HIEN' && !hasActiveInvoice && auth.can('PET_CANCEL_LINE')"
            type="button"
            class="btn text-xs"
            :data-testid="`cancel-extra-${svc.maDichVuTrongDon}`"
            :disabled="locked"
            @click="cancelExtra(svc)"
          >Hủy dịch vụ</button>
        </li>
      </ul>
      <p class="muted">Phụ trách: {{ pet.tenNhanVienPhuTrach ?? 'Chưa có dữ liệu' }} · Cân nặng chốt: {{ pet.canNangChot ?? 'Chưa tiếp nhận' }}</p>
      <div class="flex flex-wrap gap-2">
        <button v-if="['CONFIRMED','IN_PROGRESS'].includes(booking.trangThai) && pet.trangThai === 'NOT_ARRIVED' && auth.can('CHECKIN_PERFORM')" class="btn" :data-testid="`checkin-${pet.maChiTietDon}`" :disabled="locked" @click="openIntake(pet)">Tiếp nhận {{ pet.tenThuCung }}</button>
        <button v-if="['WAITING','IN_PROGRESS','PAUSED'].includes(pet.trangThai) && auth.can('CHECKIN_PERFORM')" type="button" class="btn" :data-testid="`reassign-${pet.maChiTietDon}`" :disabled="locked" @click="openReassign(pet)">Đổi KTV</button>
        <button v-if="['WAITING','IN_PROGRESS','PAUSED'].includes(pet.trangThai) && !hasActiveInvoice && auth.can('INVOICE_CREATE')" type="button" class="btn" :data-testid="`add-extra-${pet.maChiTietDon}`" :disabled="locked" @click="openExtra(pet)">Thêm dịch vụ phát sinh</button>
        <button v-if="!['DONE','CANCELLED'].includes(pet.trangThai) && !hasActiveInvoice && auth.can('PET_CANCEL_LINE')" type="button" class="btn" :data-testid="`cancel-pet-${pet.maChiTietDon}`" :disabled="locked" @click="openCancelPet(pet)">Hủy riêng thú cưng</button>
        <button v-if="pet.trangThai === 'READY' && remainingActivePetsCount > 1 && auth.can('EARLY_HANDOVER_APPROVE')" type="button" class="btn" :data-testid="`early-handover-${pet.maChiTietDon}`" :disabled="locked" @click="submitEarlyHandover(pet)">Duyệt nhận sớm</button>
        <button v-if="pet.trangThai === 'CANCELLED' && !pet.traLaiAt && auth.can('PET_HANDOVER')" type="button" class="btn" :data-testid="`return-cancelled-${pet.maChiTietDon}`" :disabled="locked" @click="submitReturnCancelled(pet)">Trả thú cưng đã hủy</button>
      </div>
    </article>
    <form v-if="cancelPetTarget" data-testid="cancel-pet-form" class="panel space-y-3" @submit.prevent="submitCancelPet">
      <h3>Hủy riêng {{ cancelPetTarget.tenThuCung }}</h3>
      <fieldset :disabled="locked" class="grid gap-3 sm:grid-cols-2">
        <label class="label sm:col-span-2">Lý do hủy *<input v-model="cancelPetForm.lyDo" data-testid="cancel-pet-reason" class="field" maxlength="1000" required /></label>
        <label v-if="cancelPetTarget.maLoaiPhong" class="label">Số đêm đã ở<input v-model.number="cancelPetForm.soDemDaO" type="number" min="0" step="1" class="field" /></label>
      </fieldset>
      <div class="flex gap-2">
        <button type="submit" class="btn-danger" :disabled="busy">{{ cancelPetUncertain ? 'Thử lại hủy thú cưng' : 'Xác nhận hủy thú cưng' }}</button>
        <button type="button" class="btn" :disabled="busy" @click="cancelPetTarget = null">Đóng</button>
      </div>
    </form>
    <form v-if="reassignPetTarget" data-testid="reassign-form" class="panel space-y-3" @submit.prevent="submitReassign">
      <h3>Phân công lại KTV cho {{ reassignPetTarget.tenThuCung }}</h3>
      <fieldset :disabled="locked || loading" class="grid gap-3 sm:grid-cols-2">
        <label class="label">Ca thao tác *<select v-model.number="maCa" class="field" required @change="loadEmployees"><option value="">Chọn ca</option><option v-for="shift in shifts" :key="shift.maCa" :value="shift.maCa">{{ shift.tenCa }}</option></select></label>
        <AssigneeSelect v-model="reassignForm.maNhanVien" :candidates="employees" :shift="selectedShift" :loading="loading"
          label="Nhân viên mới" test-id="reassign-employee" />
        <label class="label sm:col-span-2">Lý do *<input v-model="reassignForm.lyDo" data-testid="reassign-reason" class="field" maxlength="1000" required /></label>
      </fieldset>
      <div class="flex gap-2">
        <button type="submit" class="btn-primary" :disabled="busy || loading">{{ reassignUncertain ? 'Thử lại đổi KTV' : 'Xác nhận đổi KTV' }}</button>
        <button type="button" class="btn" :disabled="busy" @click="reassignPetTarget = null">Đóng</button>
      </div>
    </form>
    <form v-if="extraPetTarget" data-testid="extra-service-form" class="panel space-y-3" @submit.prevent="submitExtra">
      <h3>Thêm dịch vụ phát sinh cho {{ extraPetTarget.tenThuCung }}</h3>
      <fieldset :disabled="locked" class="grid gap-3 sm:grid-cols-2">
        <label class="label">Dịch vụ lẻ<select v-model="extraForm.maDichVu" data-testid="extra-service" class="field" @change="extraForm.maDichVu && (extraForm.maCombo = '')"><option value="">Không chọn</option><option v-for="s in catalogServices" :key="s.id" :value="s.id">{{ s.tenDichVu }}</option></select></label>
        <label class="label">Hoặc Combo<select v-model="extraForm.maCombo" data-testid="extra-combo" class="field" @change="extraForm.maCombo && (extraForm.maDichVu = '')"><option value="">Không chọn</option><option v-for="c in catalogCombos" :key="c.id" :value="c.id">{{ c.tenCombo }}</option></select></label>
        <label class="label">Khung giờ thực hiện *<select v-model.number="extraForm.maKhungGio" data-testid="extra-slot" class="field" required><option value="">Chọn ca</option><option v-for="s in extraShifts" :key="s.maCa" :value="s.maKhungGio" :disabled="!s.maKhungGio">{{ s.tenCa }}</option></select></label>
        <label class="label">Lý do phát sinh *<input v-model="extraForm.lyDo" data-testid="extra-reason" class="field" maxlength="1000" required /></label>
      </fieldset>
      <div class="flex gap-2">
        <button type="submit" class="btn-primary" :disabled="busy">{{ extraUncertain ? 'Thử lại thêm dịch vụ' : 'Lưu dịch vụ phát sinh' }}</button>
        <button type="button" class="btn" :disabled="busy" @click="extraPetTarget = null">Đóng</button>
      </div>
    </form>
    <form v-if="intakePet" data-testid="checkin-form" class="panel space-y-4" :aria-busy="busy || loading" @submit.prevent="checkIn">
      <h3>Tiếp nhận {{ intakePet.tenThuCung }}</h3>
      <button type="button" class="btn" :disabled="locked || loading" @click="loadReferences">Tải lại ca và danh mục</button>
      <p v-if="loading" role="status">Đang tải dữ liệu tiếp nhận…</p>
      <p v-if="!loading && !shifts.length" role="status">Không có ca thao tác hiện tại. Chưa thể tiếp nhận bình thường.</p>
      <fieldset :disabled="locked || loading" class="grid gap-4 sm:grid-cols-2">
        <legend>Thông tin thực tế, do người tiếp nhận xác nhận</legend>
        <label class="label">Ca thao tác hiện tại *<select v-model.number="maCa" class="field" required @change="loadEmployees"><option value="">Chọn ca</option><option v-for="shift in shifts" :key="shift.maCa" :value="shift.maCa">{{ shift.tenCa }}</option></select></label>
        <AssigneeSelect v-model="form.maNhanVien" :candidates="employees" :shift="selectedShift" :loading="loading"
          label="Nhân viên phụ trách" test-id="employee" />
        <label class="label">Cân nặng thực tế (kg) *<input v-model.number="form.canNangThucTe" data-testid="weight" class="field" type="number" min="0.1" max="150" step="0.1" required /></label>
        <label class="label">Tình trạng lông *<select v-model="form.tinhTrangLong" data-testid="fur" class="field" required><option value="">Chọn tình trạng lông</option><option v-for="item in fur" :key="item.ma" :value="item.ma">{{ item.ten }}</option></select></label>
        <label class="label">Sức khỏe lúc tiếp nhận *<textarea v-model="form.ghiChuSucKhoe" data-testid="health" class="field" maxlength="1000" required /></label>
        <label class="label">Quyết định giá *<select v-model="form.quyetDinhGia" data-testid="price" class="field" required><option value="">Chọn sau khi trao đổi với khách</option><option value="SIZE_THUC_TE">Tính theo size thực tế</option><option value="THU_GON">Thu gọn dịch vụ</option></select></label>
        <label v-if="form.quyetDinhGia === 'THU_GON'" class="label">Nội dung thu gọn *<textarea v-model="form.noiDungThuGon" class="field" required maxlength="1000" /></label>
        <label class="label">Ảnh tiếp nhận *<input data-testid="intake-photo" type="file" accept="image/jpeg,image/png,image/webp" required @change="setPhoto" /></label>
        <label class="label">Mã hồ sơ tiêm chủng (nếu có)<input v-model.number="form.maHoSoTiemChung" class="field" type="number" min="1" /></label>
        <label class="flex items-start gap-2"><input v-model="form.xacNhanGiayHopLe" type="checkbox" />Đã kiểm tra giấy tiêm chủng hợp lệ</label>
        <label class="flex items-start gap-2"><input v-model="form.xacNhanKhach" data-testid="consent" type="checkbox" required />Khách đã đồng thuận với dịch vụ và quyết định giá</label>
      </fieldset>
      <button type="submit" class="btn-primary" :disabled="busy || loading || reviewUncertain">{{ intakeUncertain ? 'Thử lại yêu cầu tiếp nhận' : 'Xác nhận tiếp nhận' }}</button>
    </form>
    <LiveBookingFeesPanel :booking="booking" @changed="$emit('changed', $event)" @busy="$emit('busy', $event)" />
    <LiveSpaInvoice :booking="booking" @changed="$emit('changed', $event)" @busy="$emit('busy', $event)" />
  </div>
</template>
<script setup>
import { computed, nextTick, ref } from "vue";
import { useAuthStore } from "@/stores/auth";
import { bookingService } from "@/services/api/bookingService";
import { catalogService } from "@/services/api/catalogService";
import { financeService } from "@/services/api/financeService";
import { useSpaCommand } from "@/composables/useSpaCommand";
import { validateImage } from "@/utils/bookingRules";
import { formatCurrency as money } from "@/utils/formatters";
import { localDate } from "@/utils/dates";
import AssigneeSelect from "@/components/care/AssigneeSelect.vue";
import CustomerRiskBadge from "./CustomerRiskBadge.vue";
import LiveBookingFeesPanel from "./LiveBookingFeesPanel.vue";
import LiveSpaInvoice from "./LiveSpaInvoice.vue";
const props = defineProps({ booking: { type: Object, required: true } }), emit = defineEmits(["changed", "busy"]);
const auth = useAuthStore(), intake = useSpaCommand(), approval = useSpaCommand(), rescheduleCmd = useSpaCommand();
const reassignCmd = useSpaCommand(), extraCmd = useSpaCommand(), cancelExtraCmd = useSpaCommand();
const depositCmd = useSpaCommand(), cancelPetCmd = useSpaCommand(), earlyHandoverCmd = useSpaCommand(), returnCancelledCmd = useSpaCommand();
const { busy: intakeBusy, uncertain: intakeUncertain } = intake, { busy: reviewBusy, uncertain: reviewUncertain } = approval;
const { busy: rescheduleBusy, uncertain: rescheduleUncertain } = rescheduleCmd;
const { busy: reassignBusy, uncertain: reassignUncertain } = reassignCmd;
const { busy: extraBusy, uncertain: extraUncertain } = extraCmd;
const { busy: cancelExtraBusy, uncertain: cancelExtraUncertain } = cancelExtraCmd;
const { busy: depositBusy, uncertain: depositUncertain } = depositCmd;
const { busy: cancelPetBusy, uncertain: cancelPetUncertain } = cancelPetCmd;
const { busy: earlyBusy, uncertain: earlyUncertain } = earlyHandoverCmd;
const { busy: returnBusy, uncertain: returnUncertain } = returnCancelledCmd;
const busy = computed(() => intakeBusy.value || reviewBusy.value || rescheduleBusy.value || reassignBusy.value || extraBusy.value || cancelExtraBusy.value || depositBusy.value || cancelPetBusy.value || earlyBusy.value || returnBusy.value);
const locked = computed(() => busy.value || intakeUncertain.value || reviewUncertain.value || rescheduleUncertain.value || reassignUncertain.value || extraUncertain.value || cancelExtraUncertain.value || depositUncertain.value || cancelPetUncertain.value || earlyUncertain.value || returnUncertain.value);
const hasActiveInvoice = computed(() => Boolean(props.booking.hoaDon && props.booking.hoaDon.trangThai !== "REVOKED"));
const remainingActivePetsCount = computed(() => props.booking.thuCung.filter(pet => !["DONE", "CANCELLED"].includes(pet.trangThai)).length);
const depositForm = ref({ soTien: props.booking.tienCoc?.soTienYeuCau ?? null, phuongThuc: "BANK_TRANSFER", maGiaoDich: "", ghiChu: "" });
const cancelPetTarget = ref(null), cancelPetForm = ref({ lyDo: "", soDemDaO: 0, maThanhPhanDaLam: [] });
async function confirmDeposit() {
  if (!props.booking.tienCoc || busy.value) return;
  try {
    emit("busy", true);
    await depositCmd.run(
      { depositId: props.booking.tienCoc.maTienCoc, giaoDichAt: new Date().toISOString(), ...depositForm.value },
      financeService.confirmDepositReceipt,
    );
    message.value = "Đã xác nhận thu cọc.";
    error.value = "";
    emit("changed", { trangThai: props.booking.trangThai });
  } catch (e) { await showError(e); }
  finally { emit("busy", locked.value); }
}
function openCancelPet(pet) {
  cancelPetTarget.value = { ...pet };
  const completedCompIds = (pet.dichVu ?? []).flatMap(s => (s.thanhPhan ?? []).filter(c => c.trangThai === "HOAN_TAT").map(c => c.maThanhPhan));
  cancelPetForm.value = { lyDo: "", soDemDaO: 0, maThanhPhanDaLam: completedCompIds };
}
async function submitCancelPet() {
  if (!cancelPetTarget.value || busy.value) return;
  try {
    emit("busy", true);
    const res = await cancelPetCmd.run(
      { maChiTietDon: cancelPetTarget.value.maChiTietDon, ...cancelPetForm.value },
      bookingService.cancelBookingPet,
    );
    cancelPetTarget.value = null;
    message.value = "Đã hủy riêng thú cưng.";
    error.value = "";
    emit("changed", { trangThai: props.booking.trangThai, pet: res.data });
  } catch (e) { await showError(e); }
  finally { emit("busy", locked.value); }
}
async function submitEarlyHandover(pet) {
  if (busy.value) return;
  const lyDo = window.prompt(`Nhập lý do duyệt nhận sớm cho ${pet.tenThuCung}:`);
  if (!lyDo || !lyDo.trim()) return;
  try {
    emit("busy", true);
    const res = await earlyHandoverCmd.run(
      { maChiTietDon: pet.maChiTietDon, lyDo: lyDo.trim() },
      bookingService.earlyHandoverPet,
    );
    message.value = `Đã duyệt nhận sớm ${pet.tenThuCung}.`;
    error.value = "";
    emit("changed", { trangThai: props.booking.trangThai, pet: res.data });
  } catch (e) { await showError(e); }
  finally { emit("busy", locked.value); }
}
async function submitReturnCancelled(pet) {
  if (busy.value) return;
  try {
    emit("busy", true);
    const res = await returnCancelledCmd.run(
      { maChiTietDon: pet.maChiTietDon },
      bookingService.returnCancelledPet,
    );
    message.value = `Đã ghi nhận trả ${pet.tenThuCung} đã hủy.`;
    error.value = "";
    emit("changed", { trangThai: props.booking.trangThai, pet: res.data });
  } catch (e) { await showError(e); }
  finally { emit("busy", locked.value); }
}
const reassignPetTarget = ref(null), reassignForm = ref({ maNhanVien: "", lyDo: "" });
const extraPetTarget = ref(null), extraForm = ref({ maDichVu: "", maCombo: "", maKhungGio: "", lyDo: "" });
const catalogServices = ref([]), catalogCombos = ref([]), extraShifts = ref([]);
async function openReassign(pet) {
  intakePet.value = null;
  reassignPetTarget.value = { ...pet };
  reassignForm.value = { maNhanVien: "", lyDo: "" };
  error.value = "";
  await loadReferences();
}
async function submitReassign() {
  if (!reassignPetTarget.value || busy.value || loading.value) return;
  try {
    if (!reassignUncertain.value && !employees.value.some(employee => employee.maNhanVien === reassignForm.value.maNhanVien))
      throw new Error("Chọn nhân viên được duyệt trong ca hiện tại.");
    emit("busy", true);
    const res = await reassignCmd.run(
      { maChiTietDon: reassignPetTarget.value.maChiTietDon, maNhanVien: Number(reassignForm.value.maNhanVien), lyDo: reassignForm.value.lyDo.trim() },
      bookingService.reassignPet,
    );
    reassignPetTarget.value = null;
    message.value = "Đã phân công lại KTV.";
    error.value = "";
    emit("changed", { trangThai: props.booking.trangThai, pet: res.data });
  } catch (e) { await showError(e); }
  finally { emit("busy", locked.value); }
}
async function openExtra(pet) {
  extraPetTarget.value = { ...pet };
  extraForm.value = { maDichVu: "", maCombo: "", maKhungGio: "", lyDo: "" };
  error.value = "";
  try {
    const today = new Intl.DateTimeFormat("en-CA", { timeZone: "Asia/Ho_Chi_Minh", year: "numeric", month: "2-digit", day: "2-digit" }).format(new Date());
    const [cat, opts] = await Promise.all([catalogService.catalog(), catalogService.getBookingOptions({ ngay: today })]);
    if (cat.success) {
      catalogServices.value = (cat.data.services ?? []).filter(s => s.isActive !== false);
      catalogCombos.value = (cat.data.combos ?? []).filter(c => c.isActive !== false);
    }
    if (opts.success) extraShifts.value = opts.data.ca ?? [];
  } catch (e) { await showError(e); }
}
async function submitExtra() {
  if (!extraPetTarget.value || busy.value) return;
  try {
    emit("busy", true);
    const f = extraForm.value;
    await extraCmd.run(
      {
        maChiTietDon: extraPetTarget.value.maChiTietDon,
        maDichVu: f.maDichVu ? Number(f.maDichVu) : undefined,
        maCombo: f.maCombo ? Number(f.maCombo) : undefined,
        maKhungGio: Number(f.maKhungGio),
        lyDo: f.lyDo.trim(),
      },
      bookingService.addExtraService,
    );
    extraPetTarget.value = null;
    message.value = "Đã thêm dịch vụ phát sinh.";
    error.value = "";
    emit("changed", { trangThai: props.booking.trangThai });
  } catch (e) { await showError(e); }
  finally { emit("busy", locked.value); }
}
async function cancelExtra(svc) {
  if (busy.value) return;
  const lyDo = window.prompt("Nhập lý do hủy dịch vụ phát sinh:");
  if (!lyDo || !lyDo.trim()) return;
  try {
    emit("busy", true);
    await cancelExtraCmd.run(
      { maDichVuTrongDon: svc.maDichVuTrongDon, hanhDong: "CANCEL", lyDo: lyDo.trim() },
      bookingService.actExtraService,
    );
    message.value = "Đã hủy dịch vụ phát sinh.";
    error.value = "";
    emit("changed", { trangThai: props.booking.trangThai });
  } catch (e) { await showError(e); }
  finally { emit("busy", locked.value); }
}
const canReschedule = computed(() => ["PENDING", "CONFIRMED"].includes(props.booking.trangThai) && props.booking.thuCung.every(pet => pet.trangThai === "NOT_ARRIVED") && auth.can("BOOKING_RESCHEDULE"));
const rescheduleForm = ref({ ngay: "", maKhungGio: "", ngayTra: "", lyDo: "" });
const rescheduleShifts = ref([]);
async function loadRescheduleShifts() {
  rescheduleShifts.value = []; rescheduleForm.value.maKhungGio = "";
  if (!rescheduleForm.value.ngay) return;
  if (!rescheduleForm.value.ngayTra) rescheduleForm.value.ngayTra = rescheduleForm.value.ngay;
  try {
    const response = await catalogService.getBookingOptions({ ngay: rescheduleForm.value.ngay });
    if (!response.success) throw response;
    rescheduleShifts.value = response.data.ca;
  } catch (e) { await showError(e); }
}
async function reschedule() {
  if (busy.value) return;
  try {
    const f = rescheduleForm.value;
    if (!rescheduleUncertain.value && (!f.maKhungGio || !f.ngayTra || !f.lyDo.trim())) throw new Error("Chọn ca, ngày trả mới và nhập lý do dời lịch.");
    emit("busy", true);
    const response = await rescheduleCmd.run({ bookingId: props.booking.maDon, maKhungGio: f.maKhungGio, ngayTra: f.ngayTra, lyDo: f.lyDo.trim() }, bookingService.rescheduleBooking);
    message.value = "Đã dời lịch hẹn."; error.value = "";
    rescheduleForm.value = { ngay: "", maKhungGio: "", ngayTra: "", lyDo: "" };
    emit("changed", { trangThai: response.data.trangThai, booking: response.data });
  } catch (e) { await showError(e); }
  finally { emit("busy", locked.value); }
}
const error = ref(""), errors = ref([]), errorSummary = ref(null), message = ref(""), rejection = ref("");
const reviewDecision = ref(null);
const intakePet = ref(null), shifts = ref([]), fur = ref([]), employees = ref([]), maCa = ref(""), loading = ref(false);
const selectedShift = computed(() => shifts.value.find(shift => shift.maCa === maCa.value));
let day = "", employeeSequence = 0, referencesSequence = 0;
const blank = () => ({ canNangThucTe: null, tinhTrangLong: "", maNhanVien: "", ghiChuSucKhoe: "", quyetDinhGia: "", noiDungThuGon: "", xacNhanKhach: false, xacNhanGiayHopLe: false, maHoSoTiemChung: "", anhTiepNhan: null });
const form = ref(blank());
function setPhoto(event) {
  const file = event.target.files?.[0];
  try { if (file) validateImage(file); form.value.anhTiepNhan = file ?? null; }
  catch (e) { form.value.anhTiepNhan = null; event.target.value = ""; showError(e); }
}
async function showError(e) { error.value = e.message || "Không thể xử lý yêu cầu."; errors.value = e.errors ?? []; await nextTick(); errorSummary.value?.focus(); }
async function loadEmployees() {
  const sequence = ++employeeSequence;
  employees.value = [];
  form.value.maNhanVien = "";
  reassignForm.value.maNhanVien = "";
  const pet = reassignPetTarget.value ?? intakePet.value;
  if (!maCa.value || !pet) return;
  try {
    const response = await bookingService.getAssignmentCandidates({
      ngay: day, maCa: maCa.value, maChiTietDon: pet.maChiTietDon,
    });
    if (sequence !== employeeSequence) return;
    if (!response.success) throw response;
    employees.value = response.data;
  } catch (e) {
    if (sequence === employeeSequence) await showError(e);
  }
}

async function loadReferences() {
  const sequence = ++referencesSequence;
  employeeSequence++;
  loading.value = true;
  try {
    const now = new Date();
    day = localDate(now);
    const time = new Intl.DateTimeFormat("en-GB", {
      timeZone: "Asia/Ho_Chi_Minh", hour: "2-digit", minute: "2-digit", second: "2-digit", hour12: false,
    }).format(now);
    const [options, conditions] = await Promise.all([catalogService.getBookingOptions({ ngay: day }), catalogService.getFurConditions()]);
    if (sequence !== referencesSequence) return;
    if (!options.success) throw options;
    if (!conditions.success) throw conditions;
    shifts.value = options.data.ca.filter(shift => shift.gioBatDau <= time && time < shift.gioKetThuc);
    fur.value = conditions.data.filter(item => item.dangHoatDong);
    maCa.value = shifts.value.length === 1 ? shifts.value[0].maCa : "";
    await loadEmployees();
  } catch (e) {
    if (sequence !== referencesSequence) return;
    shifts.value = [];
    fur.value = [];
    employees.value = [];
    maCa.value = "";
    await showError(e);
  } finally {
    if (sequence === referencesSequence) loading.value = false;
  }
}

async function openIntake(pet) {
  reassignPetTarget.value = null;
  intakePet.value = { ...pet };
  form.value = blank();
  error.value = "";
  await loadReferences();
}
async function checkIn() {
  if (!intakePet.value || busy.value || loading.value) return;
  try {
    if (!intakeUncertain.value) {
      const f = form.value;
      if (!maCa.value || !employees.value.some(employee => employee.maNhanVien === f.maNhanVien)) throw new Error("Chọn nhân viên được duyệt trong ca hiện tại.");
      if (!(f.canNangThucTe > 0) || !fur.value.some(item => item.ma === f.tinhTrangLong) || !f.ghiChuSucKhoe.trim() || !["SIZE_THUC_TE", "THU_GON"].includes(f.quyetDinhGia) || !f.xacNhanKhach || !f.anhTiepNhan) throw new Error("Nhập đủ thông tin thực tế, ảnh và đồng thuận của khách.");
      if (f.quyetDinhGia === "THU_GON" && !f.noiDungThuGon.trim()) throw new Error("Nhập nội dung thu gọn.");
    }
    emit("busy", true);
    const f = form.value;
    const response = await intake.run({ ...f, tinhTrangLong: [f.tinhTrangLong], maChiTietDon: intakePet.value.maChiTietDon,
      maHoSoTiemChung: f.maHoSoTiemChung || undefined, xacNhanGiayHopLe: f.xacNhanGiayHopLe || undefined,
      noiDungThuGon: f.quyetDinhGia === "THU_GON" ? f.noiDungThuGon : undefined }, bookingService.checkInPet);
    intakePet.value = null; message.value = "Đã tiếp nhận thú cưng."; error.value = "";
    emit("changed", { trangThai: "IN_PROGRESS", pet: response.data });
  } catch (e) { await showError(e); if (["FORBIDDEN", "INVALID_TRANSITION", "ASSIGNMENT_UNAVAILABLE"].includes(e.errorCode)) emit("changed", { trangThai: props.booking.trangThai }); if (["VALIDATION_FAILED", "ASSIGNMENT_UNAVAILABLE"].includes(e.errorCode)) await loadReferences(); }
  finally { emit("busy", locked.value); }
}
async function review(decision) {
  if (busy.value) return;
  try {
    if (reviewUncertain.value) decision = reviewDecision.value;
    if (decision === "CANCELLED" && !rejection.value.trim() && !reviewUncertain.value) throw new Error("Nhập lý do từ chối.");
    emit("busy", true);
    reviewDecision.value = decision;
    const response = await approval.run({ bookingId: props.booking.maDon, decision, lyDo: rejection.value || undefined }, bookingService.reviewBooking);
    emit("changed", { trangThai: response.data.trangThai, booking: response.data });
    error.value = "";
  } catch (e) { await showError(e); if (["FORBIDDEN", "INVALID_TRANSITION"].includes(e.errorCode)) emit("changed", { trangThai: props.booking.trangThai }); }
  finally { emit("busy", locked.value); }
}
defineExpose({ locked });
</script>
