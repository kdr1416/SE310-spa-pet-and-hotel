<template>
  <div class="space-y-6">
    <div class="flex flex-wrap gap-2">
      <button v-if="auth.can('DEPOSIT_CONFIRM')" type="button" class="btn" :aria-pressed="subTab === 'deposits'" @click="subTab = 'deposits'; loadDeposits()">
        Danh sách tiền cọc
      </button>
      <button v-if="auth.can('DEPOSIT_REFUND')" type="button" class="btn" :aria-pressed="subTab === 'refunds'" @click="subTab = 'refunds'; loadRefunds()">
        Lệnh hoàn cọc
      </button>
    </div>

    <p v-if="error" role="alert" class="panel text-red-800">{{ error }}</p>
    <p v-if="message" role="status" class="text-sm">{{ message }}</p>

    <section v-if="subTab === 'deposits' && auth.can('DEPOSIT_CONFIRM')" class="panel space-y-4">
      <div class="flex flex-wrap items-end justify-between gap-3">
        <h2>Đối soát tiền cọc</h2>
        <label class="label">Trạng thái
          <select v-model="depositStatus" class="field" @change="loadDeposits">
            <option value="">Tất cả</option>
            <option v-for="s in ['CHO_THU','DA_DAP_UNG','HET_HAN','HUY']" :key="s" :value="s">{{ formatEnumLabel("DepositRequestState", s) }}</option>
          </select>
        </label>
      </div>
      <p v-if="loading" role="status">Đang tải danh sách cọc…</p>
      <article v-for="dep in deposits" :key="dep.maTienCoc" class="rounded-xl border border-primary-100 p-4 space-y-2 text-sm">
        <p class="font-bold">Cọc #{{ dep.maTienCoc }} · Đơn {{ dep.trackingCode || `#${dep.maDon}` }} · {{ formatEnumLabel("DepositRequestState", dep.trangThaiYeuCau) }}</p>
        <p>Yêu cầu: {{ money(dep.soTienYeuCau) }} · Thực nhận: {{ money(dep.thucNhan) }} · Khấu trừ: {{ money(dep.khauTru) }} · Dành hoàn: {{ money(dep.danhHoan) }} · Đã hoàn: {{ money(dep.daHoan) }}</p>
        <p class="muted">Hạn cọc: {{ formatDateTime(dep.hetHanAt) }}</p>
        <ul v-if="dep.hoanCoc?.length" class="space-y-1 text-xs muted" data-testid="deposit-refund-orders">
          <li v-for="r in dep.hoanCoc" :key="r.maHoanCoc">
            Lệnh hoàn #{{ r.maHoanCoc }} · {{ money(r.soTien) }} · {{ formatEnumLabel("RefundState", r.trangThai) }}<span v-if="r.thamChieu"> · {{ r.thamChieu }}</span>
          </li>
        </ul>
        <div class="flex flex-wrap gap-2">
          <button v-if="dep.trangThaiYeuCau === 'CHO_THU'" type="button" class="btn" :data-testid="`open-receipt-${dep.maTienCoc}`" @click="openReceipt(dep)">Ghi nhận thu cọc</button>
          <button v-else-if="dep.choPhepGhiNhanTienMuon && auth.can('DEPOSIT_CONFIRM')" type="button" class="btn" :data-testid="`open-receipt-${dep.maTienCoc}`" @click="openReceipt(dep)">Ghi nhận tiền muộn</button>
          <button v-if="auth.can('DEPOSIT_REFUND') && refundable(dep) > 0" type="button" class="btn" :data-testid="`open-create-refund-${dep.maTienCoc}`" @click="openCreateRefund(dep)">Tạo lệnh hoàn cọc</button>
        </div>
      </article>
      <p v-if="!loading && !deposits.length" class="muted">Không có yêu cầu cọc trong bộ lọc.</p>

      <form v-if="receiptTarget" data-testid="deposit-receipt-form" class="rounded-xl border border-primary-200 p-4 space-y-3" @submit.prevent="submitReceipt">
        <h3>{{ receiptLate ? "Ghi nhận tiền muộn" : "Ghi nhận thu cọc" }} #{{ receiptTarget.maTienCoc }}</h3>
        <p v-if="receiptLate" class="text-sm font-semibold text-amber-800">Tiền đến muộn, không khôi phục giữ chỗ, tạo lệnh chờ hoàn</p>
        <fieldset :disabled="receiptBusy" class="grid gap-3 sm:grid-cols-2">
          <label class="label">Số tiền thực nhận (VND) *<input v-model.number="receiptForm.soTien" type="number" min="1" step="1" class="field" required /></label>
          <label class="label">Phương thức *<select v-model="receiptForm.phuongThuc" class="field"><option value="BANK_TRANSFER">Chuyển khoản</option><option value="CASH">Tiền mặt</option></select></label>
          <label class="label">Mã giao dịch<span v-if="receiptForm.phuongThuc === 'BANK_TRANSFER'"> *</span><input v-model="receiptForm.maGiaoDich" data-testid="receipt-tx-code" class="field" maxlength="150" :required="receiptForm.phuongThuc === 'BANK_TRANSFER'" /></label>
          <label class="label">Ngân hàng<span v-if="receiptForm.phuongThuc === 'BANK_TRANSFER'"> *</span><input v-model="receiptForm.nganHang" data-testid="receipt-bank" class="field" maxlength="100" :required="receiptForm.phuongThuc === 'BANK_TRANSFER'" /></label>
          <label class="label sm:col-span-2">Ghi chú<input v-model="receiptForm.ghiChu" class="field" /></label>
        </fieldset>
        <div class="flex gap-2">
          <button type="submit" class="btn-primary" :disabled="receiptBusy">{{ receiptUncertain ? "Thử lại ghi nhận" : receiptLate ? "Xác nhận tiền muộn" : "Xác nhận thu cọc" }}</button>
          <button type="button" class="btn" :disabled="receiptBusy" @click="receiptTarget = null">Đóng</button>
        </div>
      </form>

      <form v-if="refundCreateTarget" data-testid="create-refund-form" class="rounded-xl border border-primary-200 p-4 space-y-3" @submit.prevent="submitCreateRefund">
        <h3>Tạo lệnh hoàn cọc #{{ refundCreateTarget.maTienCoc }}</h3>
        <fieldset :disabled="createRefundBusy" class="grid gap-3 sm:grid-cols-2">
          <label class="label">Số tiền hoàn (VND) *<input v-model.number="refundCreateForm.soTien" type="number" min="1" :max="refundable(refundCreateTarget)" step="1" class="field" required /></label>
          <label class="label">Lý do hoàn *<input v-model="refundCreateForm.lyDo" class="field" maxlength="1000" required /></label>
        </fieldset>
        <div class="flex gap-2">
          <button type="submit" class="btn-primary" :disabled="createRefundBusy">{{ createRefundUncertain ? "Thử lại tạo lệnh hoàn" : "Tạo lệnh hoàn" }}</button>
          <button type="button" class="btn" :disabled="createRefundBusy" @click="refundCreateTarget = null">Đóng</button>
        </div>
      </form>
    </section>

    <section v-if="subTab === 'refunds' && auth.can('DEPOSIT_REFUND')" class="panel space-y-4">
      <div class="flex flex-wrap items-end justify-between gap-3">
        <h2>Lệnh hoàn cọc</h2>
        <label class="label">Trạng thái
          <select v-model="refundStatus" class="field" @change="loadRefunds">
            <option value="">Tất cả</option>
            <option value="CHO_HOAN">{{ formatEnumLabel("RefundState", "CHO_HOAN") }}</option>
            <option value="DA_HOAN">{{ formatEnumLabel("RefundState", "DA_HOAN") }}</option>
          </select>
        </label>
      </div>
      <p v-if="loading" role="status">Đang tải danh sách hoàn cọc…</p>
      <article v-for="refItem in refunds" :key="refItem.maHoanCoc" class="rounded-xl border border-primary-100 p-4 space-y-2 text-sm">
        <p class="font-bold">Hoàn #{{ refItem.maHoanCoc }} · Cọc #{{ refItem.maTienCoc }} · {{ formatEnumLabel("RefundState", refItem.trangThai) }}</p>
        <p>Số tiền: {{ money(refItem.soTien) }} · Lý do: {{ refItem.lyDo }}</p>
        <p v-if="refItem.thamChieu" class="muted">Tham chiếu: {{ refItem.thamChieu }} · Thời điểm: {{ formatDateTime(refItem.hoanAt) }}</p>
        <button v-if="refItem.trangThai === 'CHO_HOAN'" type="button" class="btn-primary" :data-testid="`open-confirm-refund-${refItem.maHoanCoc}`" @click="openConfirmRefund(refItem)">
          Xác nhận đã hoàn tiền
        </button>
      </article>
      <p v-if="!loading && !refunds.length" class="muted">Chưa có lệnh hoàn cọc.</p>

      <form v-if="confirmRefundTarget" data-testid="confirm-refund-form" class="rounded-xl border border-primary-200 p-4 space-y-3" @submit.prevent="submitConfirmRefund">
        <h3>Xác nhận đã hoàn tiền #{{ confirmRefundTarget.maHoanCoc }}</h3>
        <fieldset :disabled="confirmRefundBusy" class="grid gap-3 sm:grid-cols-2">
          <label class="label">Phương thức *<select v-model="confirmRefundForm.phuongThuc" class="field"><option value="BANK_TRANSFER">Chuyển khoản</option><option value="CASH">Tiền mặt</option></select></label>
          <label class="label">Tham chiếu giao dịch *<input v-model="confirmRefundForm.thamChieu" data-testid="refund-ref" class="field" maxlength="150" required /></label>
          <label class="label sm:col-span-2">Ảnh chứng từ chuyển khoản (nếu có)<input data-testid="refund-evidence" type="file" accept="image/jpeg,image/png,image/webp" @change="setEvidence" /></label>
        </fieldset>
        <div class="flex gap-2">
          <button type="submit" class="btn-primary" :disabled="confirmRefundBusy">{{ confirmRefundUncertain ? "Thử lại xác nhận hoàn" : "Xác nhận hoàn tiền" }}</button>
          <button type="button" class="btn" :disabled="confirmRefundBusy" @click="confirmRefundTarget = null">Đóng</button>
        </div>
      </form>
    </section>
  </div>
</template>
<script setup>
import { computed, onMounted, ref } from "vue";
import { useAuthStore } from "@/stores/auth";
import { financeService } from "@/services/api/financeService";
import { useSpaCommand } from "@/composables/useSpaCommand";
import { validateImage } from "@/utils/bookingRules";
import { formatCurrency as money, formatDateTime, formatEnumLabel } from "@/utils/formatters";

const auth = useAuthStore();
const subTab = ref(auth.can("DEPOSIT_CONFIRM") ? "deposits" : "refunds");
const loading = ref(false), error = ref(""), message = ref("");
const deposits = ref([]), depositStatus = ref("");
const refunds = ref([]), refundStatus = ref("");

const receiptCmd = useSpaCommand(), createRefundCmd = useSpaCommand(), confirmRefundCmd = useSpaCommand();
const { busy: receiptBusy, uncertain: receiptUncertain } = receiptCmd;
const { busy: createRefundBusy, uncertain: createRefundUncertain } = createRefundCmd;
const { busy: confirmRefundBusy, uncertain: confirmRefundUncertain } = confirmRefundCmd;

const receiptTarget = ref(null), receiptForm = ref({ soTien: null, phuongThuc: "BANK_TRANSFER", maGiaoDich: "", nganHang: "", ghiChu: "" });
const receiptLate = computed(() => !!receiptTarget.value && receiptTarget.value.trangThaiYeuCau !== "CHO_THU");
const refundCreateTarget = ref(null), refundCreateForm = ref({ soTien: null, lyDo: "" });
const confirmRefundTarget = ref(null), confirmRefundForm = ref({ phuongThuc: "BANK_TRANSFER", thamChieu: "", bangChung: null });

async function loadDeposits() {
  if (!auth.can("DEPOSIT_CONFIRM")) return;
  loading.value = true; error.value = "";
  try {
    const res = await financeService.listDeposits({ trang: 1, kichThuocTrang: 50, trangThai: depositStatus.value || undefined });
    if (!res.success) throw res;
    deposits.value = res.data.items ?? [];
  } catch (e) { error.value = e.message || "Không tải được danh sách cọc."; }
  finally { loading.value = false; }
}

async function loadRefunds() {
  if (!auth.can("DEPOSIT_REFUND")) return;
  loading.value = true; error.value = "";
  try {
    const res = await financeService.listRefunds({ trang: 1, kichThuocTrang: 50, trangThai: refundStatus.value || undefined });
    if (!res.success) throw res;
    refunds.value = res.data.items ?? [];
  } catch (e) { error.value = e.message || "Không tải được danh sách hoàn cọc."; }
  finally { loading.value = false; }
}

function openReceipt(dep) {
  receiptTarget.value = dep;
  // A late transfer rarely equals the original request, so staff must type what actually arrived.
  receiptForm.value = { soTien: receiptLate.value ? null : dep.soTienYeuCau, phuongThuc: "BANK_TRANSFER", maGiaoDich: "", nganHang: "", ghiChu: "" };
}
async function submitReceipt() {
  if (!receiptTarget.value || receiptBusy.value) return;
  error.value = ""; message.value = "";
  const bank = receiptForm.value.nganHang?.trim() ?? "";
  const txCode = receiptForm.value.maGiaoDich?.trim() ?? "";
  const note = receiptForm.value.ghiChu?.trim() ?? "";
  if (receiptForm.value.phuongThuc === "BANK_TRANSFER" && (!bank || !txCode)) {
    error.value = "Chuyển khoản bắt buộc nhập ngân hàng và mã giao dịch.";
    return;
  }
  const payload = {
    depositId: receiptTarget.value.maTienCoc,
    soTien: receiptForm.value.soTien,
    phuongThuc: receiptForm.value.phuongThuc,
    giaoDichAt: new Date().toISOString(),
    ...(receiptForm.value.phuongThuc === "BANK_TRANSFER" ? { nganHang: bank, maGiaoDich: txCode } : {}),
    ...(note ? { ghiChu: note } : {}),
  };
  try {
    await receiptCmd.run(payload, financeService.confirmDepositReceipt);
    message.value = receiptLate.value ? "Đã ghi nhận tiền muộn và tạo lệnh chờ hoàn." : "Đã ghi nhận thu cọc.";
    receiptTarget.value = null;
    await loadDeposits();
  } catch (e) { error.value = e.message || "Không thể ghi nhận thu cọc."; }
}

// Mirrors DepositService.CreateRefundAsync: obligated + danhHoan + soTien ≤ thucNhan, where danhHoan already includes daHoan
// and obligated is giuLai (cancelled before check-in) or khauTru (active invoice).
// shortcut: an open booking without invoice is also obligated up to TongTamTinh, which the deposit DTO lacks, so this is an
// upper bound there; the server's AMOUNT_MISMATCH stays final. Upgrade if E44 ever returns the refundable amount.
const refundable = (dep) => Math.max(0, dep.thucNhan - Math.max(dep.khauTru ?? 0, dep.giuLai ?? 0) - dep.danhHoan);

function openCreateRefund(dep) {
  refundCreateTarget.value = dep;
  refundCreateForm.value = { soTien: refundable(dep), lyDo: "" };
}
async function submitCreateRefund() {
  if (!refundCreateTarget.value || createRefundBusy.value) return;
  error.value = ""; message.value = "";
  const max = refundable(refundCreateTarget.value);
  if (!(refundCreateForm.value.soTien > 0) || refundCreateForm.value.soTien > max) {
    error.value = `Số tiền hoàn phải từ 1 đến ${money(max)}.`;
    return;
  }
  try {
    await createRefundCmd.run(
      { depositId: refundCreateTarget.value.maTienCoc, ...refundCreateForm.value },
      financeService.createDepositRefund,
    );
    refundCreateTarget.value = null;
    message.value = "Đã tạo lệnh hoàn cọc.";
    await loadDeposits();
  } catch (e) {
    error.value = e.message || "Không thể tạo lệnh hoàn cọc.";
    // Another refund or invoice changed the deposit since the list was loaded: show fresh numbers.
    if (e.errorCode === "AMOUNT_MISMATCH") {
      refundCreateTarget.value = null;
      const shown = error.value;
      await loadDeposits();
      error.value ||= shown;
    }
  }
}

function openConfirmRefund(item) {
  confirmRefundTarget.value = item;
  confirmRefundForm.value = { phuongThuc: "BANK_TRANSFER", thamChieu: "", bangChung: null };
}
function setEvidence(event) {
  const file = event.target.files?.[0];
  if (!file) { confirmRefundForm.value.bangChung = null; return; }
  try { validateImage(file); confirmRefundForm.value.bangChung = file; }
  catch (e) { confirmRefundForm.value.bangChung = null; event.target.value = ""; error.value = e.message; }
}
async function submitConfirmRefund() {
  if (!confirmRefundTarget.value || confirmRefundBusy.value) return;
  error.value = ""; message.value = "";
  try {
    await confirmRefundCmd.run(
      { refundId: confirmRefundTarget.value.maHoanCoc, hoanAt: new Date().toISOString(), ...confirmRefundForm.value },
      financeService.confirmRefund,
    );
    confirmRefundTarget.value = null;
    message.value = "Đã xác nhận hoàn tiền.";
    await loadRefunds();
  } catch (e) { error.value = e.message || "Không thể xác nhận hoàn tiền."; }
}

onMounted(() => {
  if (subTab.value === "deposits") loadDeposits();
  else loadRefunds();
});
</script>
