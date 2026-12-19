<template>
  <section v-if="auth.can('INVOICE_CREATE')" class="panel space-y-4">
    <h3>Phụ phí phát sinh</h3>
    <p v-if="error" role="alert" class="text-sm text-red-800">{{ error }}</p>
    <p v-if="message" role="status" class="text-sm">{{ message }}</p>

    <ul v-if="fees.length" class="space-y-2 text-sm">
      <li v-for="fee in fees" :key="fee.maPhuPhi" class="rounded-xl border border-primary-100 p-3 space-y-2">
        <div class="flex flex-wrap items-center justify-between gap-2">
          <div>
            <strong>{{ fee.tenPhuPhi }}</strong> · {{ money(fee.soTien) }}
            <span v-if="fee.huyAt" class="badge ml-2">Đã hủy</span>
            <p class="muted">{{ fee.lyDo }}</p>
          </div>
          <div v-if="!fee.huyAt && !lockedByInvoice" class="flex gap-2">
            <button type="button" class="btn text-xs" :data-testid="`edit-fee-${fee.maPhuPhi}`" :disabled="busy" @click="startEdit(fee)">Sửa</button>
            <button type="button" class="btn text-xs" :data-testid="`cancel-fee-${fee.maPhuPhi}`" :disabled="busy" @click="removeFee(fee)">Hủy</button>
          </div>
        </div>
      </li>
    </ul>
    <p v-else class="muted text-sm">Chưa có phụ phí nào trên đơn này.</p>

    <form v-if="editingFee && !lockedByInvoice" data-testid="edit-fee-form" class="rounded-xl border border-primary-200 p-3 space-y-3" @submit.prevent="submitEdit">
      <h4>Sửa phụ phí #{{ editingFee.maPhuPhi }}</h4>
      <fieldset :disabled="busy" class="grid gap-3 sm:grid-cols-3">
        <label class="label">Tên phụ phí<input v-model="editForm.tenPhuPhi" class="field" maxlength="150" required /></label>
        <label class="label">Số tiền (VND)<input v-model.number="editForm.soTien" data-testid="edit-fee-amount" type="number" min="1" step="1" class="field" required /></label>
        <label class="label">Lý do<input v-model="editForm.lyDo" class="field" maxlength="1000" required /></label>
      </fieldset>
      <div class="flex gap-2">
        <button type="submit" class="btn-primary" :disabled="busy">{{ editUncertain ? "Thử lại lưu phụ phí" : "Lưu thay đổi" }}</button>
        <button type="button" class="btn" :disabled="busy" @click="editingFee = null">Đóng</button>
      </div>
    </form>

    <form v-if="!lockedByInvoice && canCreateFee" data-testid="create-fee-form" class="grid gap-3 sm:grid-cols-2" @submit.prevent="submitCreate">
      <label class="label">Tên phụ phí *<input v-model="createForm.tenPhuPhi" data-testid="fee-name" class="field" maxlength="150" required :disabled="busy" /></label>
      <label class="label">Số tiền (VND) *<input v-model.number="createForm.soTien" data-testid="fee-amount" type="number" min="1" step="1" class="field" required :disabled="busy" /></label>
      <label class="label">Áp dụng cho thú cưng (tùy chọn)
        <select v-model="createForm.maChiTietDon" class="field" :disabled="busy">
          <option value="">Toàn đơn</option>
          <option v-for="pet in booking.thuCung" :key="pet.maChiTietDon" :value="pet.maChiTietDon">{{ pet.tenThuCung }}</option>
        </select>
      </label>
      <label class="label">Lý do *<input v-model="createForm.lyDo" data-testid="fee-reason" class="field" maxlength="1000" required :disabled="busy" /></label>
      <button type="submit" class="btn-primary sm:col-span-2 justify-self-start" :disabled="busy">
        {{ createUncertain ? "Thử lại thêm phụ phí" : "Thêm phụ phí" }}
      </button>
    </form>
  </section>
</template>
<script setup>
import { computed, ref } from "vue";
import { useAuthStore } from "@/stores/auth";
import { bookingService } from "@/services/api/bookingService";
import { useSpaCommand } from "@/composables/useSpaCommand";
import { formatCurrency as money } from "@/utils/formatters";

const props = defineProps({ booking: { type: Object, required: true } });
const emit = defineEmits(["changed", "busy"]);
const auth = useAuthStore();

const createCmd = useSpaCommand(), editCmd = useSpaCommand(), cancelCmd = useSpaCommand();
const { busy: createBusy, uncertain: createUncertain } = createCmd;
const { busy: editBusy, uncertain: editUncertain } = editCmd;
const { busy: cancelBusy, uncertain: cancelUncertain } = cancelCmd;
const busy = computed(() => createBusy.value || editBusy.value || cancelBusy.value || createUncertain.value || editUncertain.value || cancelUncertain.value);
const lockedByInvoice = computed(() => Boolean(props.booking.hoaDon && props.booking.hoaDon.trangThai !== "REVOKED"));
// Mirrors ExtraChargeService.CreateFeeAsync: surcharges are only accepted on CONFIRMED/IN_PROGRESS bookings.
const canCreateFee = computed(() => ["CONFIRMED", "IN_PROGRESS"].includes(props.booking.trangThai));
const fees = computed(() => Array.isArray(props.booking.phuPhi) ? props.booking.phuPhi : []);

const error = ref(""), message = ref("");
const createForm = ref({ tenPhuPhi: "", soTien: null, lyDo: "", maChiTietDon: "" });
const editingFee = ref(null), editForm = ref({ tenPhuPhi: "", soTien: null, lyDo: "" });

async function submitCreate() {
  if (busy.value) return;
  error.value = ""; message.value = "";
  try {
    emit("busy", true);
    const f = createForm.value;
    await createCmd.run(
      {
        bookingId: props.booking.maDon,
        tenPhuPhi: f.tenPhuPhi.trim(),
        soTien: Number(f.soTien),
        lyDo: f.lyDo.trim(),
        maChiTietDon: f.maChiTietDon ? Number(f.maChiTietDon) : undefined,
      },
      bookingService.createFee,
    );
    createForm.value = { tenPhuPhi: "", soTien: null, lyDo: "", maChiTietDon: "" };
    message.value = "Đã thêm phụ phí.";
    emit("changed", { trangThai: props.booking.trangThai });
  } catch (e) { error.value = e.message || "Không thể thêm phụ phí."; }
  finally { emit("busy", busy.value); }
}

function startEdit(fee) {
  editingFee.value = fee;
  editForm.value = { tenPhuPhi: fee.tenPhuPhi, soTien: fee.soTien, lyDo: fee.lyDo };
}

async function submitEdit() {
  if (!editingFee.value || busy.value) return;
  error.value = ""; message.value = "";
  try {
    emit("busy", true);
    await editCmd.run(
      {
        feeId: editingFee.value.maPhuPhi,
        tenPhuPhi: editForm.value.tenPhuPhi.trim(),
        soTien: Number(editForm.value.soTien),
        lyDo: editForm.value.lyDo.trim(),
      },
      bookingService.updateFee,
    );
    editingFee.value = null;
    message.value = "Đã cập nhật phụ phí.";
    emit("changed", { trangThai: props.booking.trangThai });
  } catch (e) { error.value = e.message || "Không thể cập nhật phụ phí."; }
  finally { emit("busy", busy.value); }
}

async function removeFee(fee) {
  if (busy.value) return;
  const lyDo = window.prompt(`Nhập lý do hủy phụ phí "${fee.tenPhuPhi}":`);
  if (!lyDo || !lyDo.trim()) return;
  error.value = ""; message.value = "";
  try {
    emit("busy", true);
    await cancelCmd.run({ feeId: fee.maPhuPhi, lyDo: lyDo.trim() }, bookingService.cancelFee);
    message.value = "Đã hủy phụ phí.";
    emit("changed", { trangThai: props.booking.trangThai });
  } catch (e) { error.value = e.message || "Không thể hủy phụ phí."; }
  finally { emit("busy", busy.value); }
}
</script>
