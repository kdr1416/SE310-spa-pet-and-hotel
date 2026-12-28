<template>
  <section class="space-y-6" :aria-busy="loading">
    <h2>Ca &amp; slot</h2>
    <ActionFeedback :error="feedback.error" :message="feedback.message" :busy="slotCmd.busy.value" />

    <LoadingState v-if="loading" />
    <ErrorState v-else-if="loadError" :message="loadError" :retryable="true" @retry="loadAll" />
    <template v-else>
      <section class="panel space-y-3" aria-labelledby="shifts-heading">
        <h2 id="shifts-heading">Ca làm việc</h2>
        <div class="overflow-x-auto">
          <table class="w-full border-collapse text-left text-sm" aria-label="Danh sách ca">
            <thead class="bg-app-subtle">
              <tr>
                <th scope="col" class="p-2">Tên ca</th>
                <th scope="col" class="p-2">Bắt đầu</th>
                <th scope="col" class="p-2">Kết thúc</th>
                <th scope="col" class="p-2">Sức chứa pet</th>
                <th scope="col" class="p-2">Trần phút</th>
                <th scope="col" class="p-2">Hoạt động</th>
                <th scope="col" class="p-2"><span class="sr-only">Thao tác</span></th>
              </tr>
            </thead>
            <tbody>
              <template v-for="shift in shifts" :key="shift.maCa">
                <tr v-if="shiftDrafts[shift.maCa]" data-testid="shift-row" class="border-t border-app-border align-top">
                  <td class="p-2"><input v-model="shiftDrafts[shift.maCa].tenCa" name="tenCa" class="field w-full" maxlength="150" :aria-label="`Tên ca ${shift.tenCa}`" :disabled="shiftDisabled(shift.maCa)" :aria-invalid="shiftError(shift.maCa, 'tenCa') ? 'true' : undefined" /></td>
                  <td class="p-2"><input v-model="shiftDrafts[shift.maCa].gioBatDau" name="gioBatDau" type="time" class="field" :aria-label="`Giờ bắt đầu ${shift.tenCa}`" :disabled="shiftDisabled(shift.maCa)" :aria-invalid="shiftError(shift.maCa, 'gioBatDau') ? 'true' : undefined" /></td>
                  <td class="p-2"><input v-model="shiftDrafts[shift.maCa].gioKetThuc" name="gioKetThuc" type="time" class="field" :aria-label="`Giờ kết thúc ${shift.tenCa}`" :disabled="shiftDisabled(shift.maCa)" :aria-invalid="shiftError(shift.maCa, 'gioKetThuc') ? 'true' : undefined" /></td>
                  <td class="p-2"><input v-model.number="shiftDrafts[shift.maCa].sucChuaPet" name="sucChuaPet" type="number" min="0" class="field w-24" :aria-label="`Sức chứa pet ${shift.tenCa}`" :disabled="shiftDisabled(shift.maCa)" :aria-invalid="shiftError(shift.maCa, 'sucChuaPet') ? 'true' : undefined" /></td>
                  <td class="p-2"><input v-model.number="shiftDrafts[shift.maCa].tranPhut" name="tranPhut" type="number" min="0" class="field w-24" :aria-label="`Trần phút ${shift.tenCa}`" :disabled="shiftDisabled(shift.maCa)" :aria-invalid="shiftError(shift.maCa, 'tranPhut') ? 'true' : undefined" /></td>
                  <td class="p-2"><input v-model="shiftDrafts[shift.maCa].dangHoatDong" name="dangHoatDong" type="checkbox" :aria-label="`Ca ${shift.tenCa} đang hoạt động`" :disabled="shiftDisabled(shift.maCa)" /></td>
                  <td class="p-2">
                    <button v-if="lockedShift === shift.maCa" type="button" class="btn-primary" :disabled="shiftCmd.busy.value" @click="retryShift">Thử lại</button>
                    <button v-else type="button" class="btn" :disabled="shiftDisabled(shift.maCa) || !shiftDirty(shift)" @click="saveShift(shift)">Lưu ca</button>
                    <p v-for="message in shiftMessages(shift.maCa)" :key="message" class="error mt-1 text-xs">{{ message }}</p>
                  </td>
                </tr>
              </template>
            </tbody>
          </table>
        </div>
      </section>

      <section class="panel space-y-3" aria-labelledby="slots-heading">
        <h2 id="slots-heading">Slot theo ngày</h2>
        <form class="flex flex-wrap items-end gap-3" aria-label="Chọn khoảng ngày" novalidate @submit.prevent="applyRange">
          <label class="label">
            Từ ngày
            <input v-model="rangeInput.tuNgay" name="tuNgay" class="field" type="date" required />
          </label>
          <label class="label">
            Số ngày
            <input v-model.number="rangeInput.soNgay" name="soNgay" class="field w-24" type="number" min="1" max="31" required />
          </label>
          <button type="submit" class="btn-primary" :disabled="rangeLocked">Xem slot</button>
          <p v-if="rangeError" role="alert" class="error w-full text-sm">{{ rangeError }}</p>
        </form>
        <p v-if="slotsRefreshing" role="status" class="muted text-sm">Đang tải lại công suất ca…</p>
        <ErrorState v-if="refreshError" :message="refreshError" :retryable="true" @retry="loadSlots({ quiet: true })" />
        <LoadingState v-if="slotsLoading" message="Đang tải slot…" />
        <ErrorState v-else-if="slotsError" :message="slotsError" :retryable="true" @retry="loadSlots" />
        <EmptyState v-else-if="!activeShifts.length" title="Chưa có ca đang hoạt động." />
        <SlotGrid
          v-else
          :days="days"
          :shifts="activeShifts"
          :slots="slots"
          :holidays="holidayDays"
          :busy="slotCmd.busy.value || slotsRefreshing || !!refreshError"
          :verified="!slotsRefreshing && !refreshError && !capacityPending"
          :errors="slotErrors"
          :locked-key="lockedSlot"
          @save="requestSlotSave"
          @retry="retrySlot"
        />
      </section>

      <section class="panel space-y-3" aria-labelledby="holidays-heading">
        <h2 id="holidays-heading">Ngày nghỉ</h2>
        <p class="text-sm text-stone-700">
          Ngày nghỉ chặn nhận/trả mới, nhưng Hotel đang lưu trú vẫn trực. Bỏ ngày nghỉ cũng cần ghi lý do.
        </p>
        <div class="flex flex-wrap items-end gap-3">
          <label class="label">
            Ngày nghỉ mới
            <input v-model="newHoliday" name="ngayNghiMoi" class="field" type="date" />
          </label>
          <button type="button" class="btn-primary" :disabled="!newHoliday || holidayLocked" @click="askHoliday(newHoliday, true)">Thêm ngày nghỉ</button>
        </div>
        <EmptyState v-if="!holidays.length" title="Chưa có ngày nghỉ." />
        <ul v-else class="divide-y divide-app-border">
          <li v-for="item in holidays" :key="item.ngay" data-testid="holiday-row" class="flex items-center justify-between gap-3 py-2 text-sm">
            <span><strong>{{ displayDate(item.ngay) }}</strong> — {{ item.lyDo }}</span>
            <button type="button" class="btn" :disabled="holidayLocked" @click="askHoliday(item.ngay, false)">Bỏ ngày nghỉ</button>
          </li>
        </ul>
      </section>
    </template>

    <ConfirmReasonDialog
      :visible="!!confirm"
      :title="confirm?.title"
      :description="confirm?.description"
      :reason-required="confirm?.reasonRequired ?? false"
      :max-length="1000"
      :busy="confirmCmd?.busy.value ?? false"
      :uncertain="confirmCmd?.uncertain.value ?? false"
      :error="confirmError"
      :confirm-label="confirmCmd?.uncertain.value ? 'Thử lại' : 'Xác nhận'"
      @confirm="onConfirm"
      @cancel="confirm = null"
      @update:visible="(open) => { if (!open) confirm = null; }"
    />
  </section>
</template>

<script setup>
import { computed, onMounted, reactive, ref } from "vue";
import SlotGrid from "@/components/admin/SlotGrid.vue";
import ActionFeedback from "@/components/shared/ActionFeedback.vue";
import ConfirmReasonDialog from "@/components/shared/ConfirmReasonDialog.vue";
import EmptyState from "@/components/shared/EmptyState.vue";
import ErrorState from "@/components/shared/ErrorState.vue";
import LoadingState from "@/components/shared/LoadingState.vue";
import { useSpaCommand } from "@/composables/useSpaCommand";
import { adminConfigService } from "@/services/api/adminConfigService";
import { addDays, dateNumber, localDate } from "@/utils/dates";

const MAX_DAYS = 31;
const settings = ref(null);
const slots = ref([]);
const loading = ref(true);
const loadError = ref("");
const slotsLoading = ref(false);
const slotsError = ref("");
const slotsRefreshing = ref(false);
const refreshError = ref("");
let slotsVersion = 0;
const feedback = reactive({ error: "", message: "" });

const today = localDate();
const rangeInput = reactive({ tuNgay: today, soNgay: 7 });
const range = ref({ tuNgay: today, soNgay: 7 });
const rangeError = ref("");

const shifts = computed(() => settings.value?.ca ?? []);
const activeShifts = computed(() => shifts.value.filter((s) => s.dangHoatDong));
const holidays = computed(() => (settings.value?.ngayNghi ?? []).filter((h) => h.nghiNhanKhach));
const holidayDays = computed(() => holidays.value.map((h) => h.ngay));
const days = computed(() => Array.from({ length: range.value.soNgay }, (_, i) => addDays(range.value.tuNgay, i)));
const displayDate = (day) => day.split("-").reverse().join("/");

// Separate commands so a pending/uncertain write on one surface never resends another's payload.
const slotCmd = useSpaCommand();
const rangeLocked = computed(() => slotsLoading.value || slotsRefreshing.value || slotCmd.busy.value || slotCmd.uncertain.value);
const shiftCmd = useSpaCommand();
const holidayCmd = useSpaCommand();
const capacityPending = computed(() => [shiftCmd, holidayCmd, slotCmd].some(cmd => cmd.busy.value || cmd.uncertain.value));

function clearFeedback() {
  feedback.error = "";
  feedback.message = "";
}

const fieldMap = (error) => {
  const mapped = {};
  for (const item of error?.errors ?? []) mapped[item.field || "_"] = item.message;
  if (!Object.keys(mapped).length) mapped._ = error?.message || "Không lưu được thay đổi.";
  return mapped;
};

/* ---------- loading ---------- */
// `except` is the shift just saved: its draft is replaced by the server value. Unsaved
// edits in every other shift row survive the reload.
async function loadSettings({ except = null } = {}) {
  const response = await adminConfigService.getCapacitySettings();
  const kept = {};
  for (const shift of shifts.value) {
    if (shift.maCa !== except && shiftDirty(shift)) kept[shift.maCa] = { ...shiftDrafts[shift.maCa] };
  }
  settings.value = response.data;
  resetShiftDrafts();
  for (const [id, draft] of Object.entries(kept)) if (shiftDrafts[id]) shiftDrafts[id] = draft;
}

// A quiet reload (after a save) keeps SlotGrid mounted so unsaved drafts in other cells survive.
async function loadSlots({ quiet = false } = {}) {
  const version = ++slotsVersion;
  slotsRefreshing.value = quiet;
  refreshError.value = "";
  if (!quiet) {
    slotsLoading.value = true;
    slotsError.value = "";
  }
  try {
    const { tuNgay, soNgay } = range.value;
    const response = await adminConfigService.getSlots({ tuNgay, denNgay: addDays(tuNgay, soNgay - 1) });
    if (version === slotsVersion) slots.value = response.data ?? [];
  } catch (error) {
    if (version !== slotsVersion) return;
    const message = error?.message || "Không tải được slot.";
    if (quiet) refreshError.value = message;
    else slotsError.value = message;
  } finally {
    if (version === slotsVersion) {
      slotsLoading.value = false;
      slotsRefreshing.value = false;
    }
  }
}

async function loadAll() {
  loading.value = true;
  loadError.value = "";
  try {
    await Promise.all([loadSettings(), loadSlots()]);
  } catch (error) {
    loadError.value = error?.message || "Không tải được cấu hình ca.";
  } finally {
    loading.value = false;
  }
}

async function reloadQuietly(options) {
  try {
    await Promise.all([loadSettings(options), loadSlots({ quiet: true })]);
  } catch (error) {
    feedback.error = error?.message || "Không tải lại được dữ liệu.";
  }
}

function applyRange() {
  if (rangeLocked.value) return;
  const soNgay = rangeInput.soNgay;
  if (!Number.isFinite(dateNumber(rangeInput.tuNgay))) {
    rangeError.value = "Chọn ngày bắt đầu hợp lệ.";
    return;
  }
  if (!Number.isInteger(soNgay) || soNgay < 1 || soNgay > MAX_DAYS) {
    rangeError.value = `Số ngày phải từ 1 đến tối đa ${MAX_DAYS} ngày.`;
    return;
  }
  rangeError.value = "";
  range.value = { tuNgay: rangeInput.tuNgay, soNgay };
  loadSlots();
}

/* ---------- confirmation dialog (shared) ---------- */
const confirm = ref(null); // { kind, title, description, reasonRequired, payload }
const confirmError = ref("");
const confirmCmd = computed(() => ({ slot: slotCmd, shift: shiftCmd, holiday: holidayCmd })[confirm.value?.kind] ?? null);

function onConfirm(reason) {
  const current = confirm.value;
  if (!current) return;
  if (current.kind === "slot") runSlot(current.payload);
  else if (current.kind === "shift") runShift(current.payload);
  else runHoliday({ ...current.payload, lyDo: reason });
}

/** Shared outcome handling: uncertain keeps the dialog (retry reuses requestId); anything else closes it. */
function handleFailure(cmd, error, onDefinite) {
  if (cmd.uncertain.value) {
    // Keep pending state (and the dialog, if any) so retry reuses the same requestId.
    if (confirm.value) confirmError.value = error?.message || "Chưa rõ kết quả, vui lòng thử lại.";
    else if (cmd === holidayCmd) feedback.error = error?.message || "Chưa rõ kết quả, vui lòng thử lại.";
    return;
  }
  confirm.value = null;
  onDefinite();
}

/* ---------- slots ---------- */
const slotErrors = ref({});
const pendingSlot = ref(null);
const lockedSlot = computed(() => (slotCmd.uncertain.value ? pendingSlot.value?.key ?? null : null));

function requestSlotSave(payload) {
  clearFeedback();
  if (payload.isReduction) {
    confirmError.value = "";
    confirm.value = {
      kind: "slot",
      title: `Giảm hoặc đóng khung giờ ${displayDate(payload.date)}`,
      description: "Khách sẽ không đặt mới được phần đã giảm. Booking đã đặt giữ nguyên.",
      reasonRequired: false,
      payload,
    };
  } else {
    runSlot(payload);
  }
}

async function runSlot({ date, shiftId, moNhanKhach, tongSlot, tranPhut }) {
  const key = `${date}:${shiftId}`;
  pendingSlot.value = { key, payload: { date, shiftId, moNhanKhach, tongSlot, tranPhut } };
  slotErrors.value = { ...slotErrors.value, [key]: {} };
  try {
    const response = await slotCmd.run(
      { date, shiftId, moNhanKhach, tongSlot, tranPhut },
      ({ date: d, shiftId: s, ...body }) => adminConfigService.putSlot(d, s, body),
    );
    if (!response) return;
    confirm.value = null;
    pendingSlot.value = null;
    feedback.message = response.message || "Đã lưu khung giờ.";
    await loadSlots({ quiet: true });
  } catch (error) {
    if (slotCmd.uncertain.value) slotErrors.value = { ...slotErrors.value, [key]: { _: error?.message || "Chưa rõ kết quả, vui lòng thử lại." } };
    handleFailure(slotCmd, error, () => {
      pendingSlot.value = null;
      slotErrors.value = { ...slotErrors.value, [key]: fieldMap(error) };
    });
  }
}

function retrySlot() {
  if (pendingSlot.value) runSlot(pendingSlot.value.payload);
}

/* ---------- shifts ---------- */
const shiftDrafts = reactive({});
const shiftErrors = ref({});
const pendingShift = ref(null);
const lockedShift = computed(() => (shiftCmd.uncertain.value ? pendingShift.value?.id ?? null : null));
const shiftDisabled = (id) => shiftCmd.busy.value || (lockedShift.value !== null && lockedShift.value !== id) || lockedShift.value === id;
const shiftError = (id, field) => shiftErrors.value[id]?.[field] || "";
const shiftMessages = (id) => [...new Set(Object.values(shiftErrors.value[id] ?? {}))];
const toInputTime = (value) => (value || "").slice(0, 5);
const toApiTime = (value) => (value.length === 5 ? `${value}:00` : value);

const shiftToDraft = (shift) => ({
  tenCa: shift.tenCa, gioBatDau: toInputTime(shift.gioBatDau), gioKetThuc: toInputTime(shift.gioKetThuc),
  sucChuaPet: shift.sucChuaPet, tranPhut: shift.tranPhut, dangHoatDong: shift.dangHoatDong,
});

function shiftDirty(shift) {
  const draft = shiftDrafts[shift.maCa];
  if (!draft) return false;
  const original = shiftToDraft(shift);
  return Object.keys(original).some((key) => draft[key] !== original[key]);
}

function resetShiftDrafts() {
  for (const key of Object.keys(shiftDrafts)) delete shiftDrafts[key];
  for (const shift of shifts.value) shiftDrafts[shift.maCa] = shiftToDraft(shift);
}

function saveShift(shift) {
  clearFeedback();
  const draft = shiftDrafts[shift.maCa];
  const errors = {};
  if (!draft.tenCa.trim()) errors.tenCa = "Nhập tên ca.";
  if (!draft.gioBatDau || !draft.gioKetThuc || draft.gioBatDau >= draft.gioKetThuc) errors.gioBatDau = "Giờ bắt đầu phải trước giờ kết thúc.";
  if (!Number.isInteger(draft.sucChuaPet) || draft.sucChuaPet < 0) errors.sucChuaPet = "Sức chứa phải là số nguyên ≥ 0.";
  if (!Number.isInteger(draft.tranPhut) || draft.tranPhut < 0) errors.tranPhut = "Trần phút phải là số nguyên ≥ 0.";
  shiftErrors.value = { ...shiftErrors.value, [shift.maCa]: errors };
  if (Object.keys(errors).length) return;

  // PUT replaces the whole shift (ShiftWriteRequest disallows unknown members).
  const payload = {
    id: shift.maCa, tenCa: draft.tenCa.trim(), gioBatDau: toApiTime(draft.gioBatDau), gioKetThuc: toApiTime(draft.gioKetThuc),
    sucChuaPet: draft.sucChuaPet, tranPhut: draft.tranPhut, dangHoatDong: draft.dangHoatDong,
  };
  const isReduction = (shift.dangHoatDong && !draft.dangHoatDong) || draft.sucChuaPet < shift.sucChuaPet || draft.tranPhut < shift.tranPhut;
  if (isReduction) {
    confirmError.value = "";
    confirm.value = {
      kind: "shift",
      title: `Giảm sức chứa hoặc tắt ${shift.tenCa}`,
      description: "Áp dụng cho slot tạo sau thay đổi. Booking đã đặt giữ nguyên.",
      reasonRequired: false,
      payload,
    };
  } else {
    runShift(payload);
  }
}

async function runShift(payload) {
  pendingShift.value = { id: payload.id, payload };
  try {
    const response = await shiftCmd.run(payload, ({ id, ...body }) => adminConfigService.putShift(id, body));
    if (!response) return;
    confirm.value = null;
    pendingShift.value = null;
    shiftErrors.value = { ...shiftErrors.value, [payload.id]: {} };
    feedback.message = response.message || "Đã lưu ca.";
    await reloadQuietly({ except: payload.id });
  } catch (error) {
    if (shiftCmd.uncertain.value) shiftErrors.value = { ...shiftErrors.value, [payload.id]: { _: error?.message || "Chưa rõ kết quả, vui lòng thử lại." } };
    handleFailure(shiftCmd, error, () => {
      pendingShift.value = null;
      shiftErrors.value = { ...shiftErrors.value, [payload.id]: fieldMap(error) };
    });
  }
}

function retryShift() {
  if (pendingShift.value) runShift(pendingShift.value.payload);
}

/* ---------- holidays ---------- */
const newHoliday = ref("");
// Uncertain too: useSpaCommand would resend the pending holiday write for any other date.
const holidayLocked = computed(() => holidayCmd.busy.value || holidayCmd.uncertain.value);

function askHoliday(date, nghiNhanKhach) {
  clearFeedback();
  confirmError.value = "";
  confirm.value = {
    kind: "holiday",
    title: nghiNhanKhach ? `Đặt ngày nghỉ ${displayDate(date)}` : `Bỏ ngày nghỉ ${displayDate(date)}`,
    description: nghiNhanKhach
      ? "Ngày nghỉ chặn nhận/trả mới. Hotel đang lưu trú vẫn trực."
      : "Ngày này sẽ nhận khách lại theo cấu hình slot.",
    reasonRequired: true,
    payload: { date, nghiNhanKhach },
  };
}

async function runHoliday({ date, nghiNhanKhach, lyDo }) {
  confirmError.value = "";
  try {
    const response = await holidayCmd.run(
      { date, nghiNhanKhach, lyDo },
      ({ date: d, ...body }) => adminConfigService.putHoliday(d, body),
    );
    if (!response) return;
    confirm.value = null;
    if (nghiNhanKhach) newHoliday.value = "";
    feedback.message = response.message || "Đã cập nhật ngày nghỉ.";
    await reloadQuietly();
  } catch (error) {
    handleFailure(holidayCmd, error, () => {
      feedback.error = error?.message || "Không cập nhật được ngày nghỉ.";
    });
  }
}

onMounted(loadAll);
</script>
