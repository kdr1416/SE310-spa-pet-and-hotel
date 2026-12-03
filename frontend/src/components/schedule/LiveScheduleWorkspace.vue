<template>
  <div class="space-y-5" :aria-busy="loading || busy">
    <div class="flex flex-wrap items-end justify-between gap-3">
      <div>
        <h2 class="text-lg font-semibold tracking-tight text-slate-900">
          {{ admin ? "Lịch làm việc nhân viên" : "Lịch làm việc của bạn" }}
        </h2>
        <p class="muted text-sm">
          {{ admin
            ? "Chọn đợt đăng ký theo mốc thời gian, sau đó bấm vào từng ô Ngày × Ca để duyệt, điều chuyển hoặc hủy ca."
            : "Bấm vào một ô Ngày × Ca để yêu cầu ca hoặc hủy yêu cầu đang chờ. Ca đã chốt không thể tự hủy." }}
        </p>
      </div>
      <div class="flex flex-wrap items-center gap-2">
        <button
          v-if="admin && auth.can('SCHEDULE_APPROVE')"
          type="button"
          class="btn-primary"
          data-testid="toggle-window-form"
          @click="showWindowForm = !showWindowForm"
        >
          {{ showWindowForm ? "Đóng form mở đợt" : "+ Mở đợt đăng ký" }}
        </button>
        <button type="button" class="btn" :disabled="loading" @click="reloadAll">Tải lại</button>
      </div>
    </div>

    <p v-if="error" role="alert" class="rounded-lg border border-red-200 bg-red-50 px-3.5 py-2.5 text-sm text-red-800">{{ error }}</p>
    <p v-if="message" role="status" class="rounded-lg border border-emerald-200 bg-emerald-50 px-3.5 py-2.5 text-sm text-emerald-900">{{ message }}</p>

    <!-- Admin: Open Shift Window (E54) -->
    <section
      v-if="admin && auth.can('SCHEDULE_APPROVE') && showWindowForm"
      data-testid="shift-window-section"
      class="panel space-y-4"
    >
      <h3 class="text-sm font-semibold">Mở đợt đăng ký ca mới</h3>
      <form data-testid="shift-window-form" class="grid gap-3 sm:grid-cols-2 md:grid-cols-4" @submit.prevent="submitWindow">
        <label class="label">Từ ngày *<input v-model="windowForm.tuNgay" data-testid="window-from" type="date" class="field" required :disabled="busy" /></label>
        <label class="label">Đến ngày *<input v-model="windowForm.denNgay" data-testid="window-to" type="date" class="field" required :disabled="busy" /></label>
        <label class="label">Mở đăng ký *<input v-model="windowForm.moAt" data-testid="window-open" type="datetime-local" class="field" required :disabled="busy" /></label>
        <label class="label">Đóng đăng ký *<input v-model="windowForm.dongAt" data-testid="window-close" type="datetime-local" class="field" required :disabled="busy" /></label>
        <button type="submit" class="btn-primary sm:col-span-2 md:col-span-4 justify-self-start" :disabled="busy">
          {{ windowUncertain ? "Thử lại mở đợt" : "Tạo đợt đăng ký ca" }}
        </button>
      </form>
    </section>

    <!-- Ascending Shift Windows Strip -->
    <div v-if="sortedWindows.length" data-testid="window-strip" class="flex gap-2 overflow-x-auto pb-1">
      <button
        v-for="w in sortedWindows"
        :key="w.maDot"
        type="button"
        class="min-w-[190px] shrink-0 rounded-lg border px-3.5 py-2.5 text-left transition-colors"
        :class="selectedWindowId === w.maDot ? 'border-slate-900 bg-white ring-1 ring-slate-900' : 'border-stone-200 bg-white hover:border-stone-400'"
        :data-testid="`window-tab-${w.maDot}`"
        @click="selectWindow(w)"
      >
        <div class="flex items-center justify-between gap-2 text-xs font-semibold text-slate-900 tabular-nums">
          <span>{{ fmtShort(w.tuNgay) }} – {{ fmtShort(w.denNgay) }}</span>
          <span class="inline-flex items-center gap-1 font-medium text-stone-600">
            <span class="h-1.5 w-1.5 rounded-full" :class="windowState(w).dot"></span>
            {{ windowState(w).label }}
          </span>
        </div>
        <p class="mt-1 text-[11px] text-stone-500 tabular-nums">Đóng: {{ formatDateTime(w.dongAt) }}</p>
      </button>
    </div>

    <!-- Master-Detail Weekly Board -->
    <div class="grid items-start gap-4 lg:grid-cols-[1fr_320px]">
      <div class="space-y-4 min-w-0">
        <section class="panel space-y-3">
          <div class="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h3 class="text-sm font-semibold tabular-nums">
                Tuần {{ fmtShort(boardRange.tuNgay) }} – {{ fmtShort(boardRange.denNgay) }}
              </h3>
              <p class="muted text-xs">
                {{ isSelectedWindowClosed
                  ? "Đợt đã đóng — chỉ hiển thị các ca đã chốt."
                  : "Bấm vào một ô Ngày × Ca để thao tác ở khung chi tiết bên phải." }}
              </p>
            </div>
            <div class="flex flex-wrap items-center gap-3 text-xs text-stone-600">
              <span class="inline-flex items-center gap-1.5"><span class="h-2 w-2 rounded-full bg-emerald-600"></span>Đã chốt</span>
              <span v-if="!isSelectedWindowClosed" class="inline-flex items-center gap-1.5"><span class="h-2 w-2 rounded-full bg-amber-600"></span>Chờ duyệt</span>
              <label v-if="admin && auth.isAdmin" class="inline-flex items-center gap-1.5">
                <span>Lọc mã NV:</span>
                <input
                  v-model.number="filterEmployeeId"
                  data-testid="filter-employee"
                  type="number"
                  min="1"
                  step="1"
                  class="field !h-7 !w-20 !py-0 text-xs"
                  placeholder="Tất cả"
                  @change="loadSchedule"
                />
              </label>
            </div>
          </div>

          <div class="overflow-x-auto">
            <table class="w-full min-w-[640px] table-fixed border-collapse text-xs">
              <thead>
                <tr class="bg-stone-100/80 text-left text-stone-600">
                  <th class="w-28 border border-stone-200 px-2.5 py-2 font-semibold">Ca</th>
                  <th
                    v-for="day in boardDays"
                    :key="day"
                    class="border border-stone-200 px-2 py-2 font-semibold tabular-nums"
                    :class="day === today ? 'bg-orange-50 text-orange-800' : ''"
                  >
                    {{ weekdayShort(day) }}
                  </th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="shift in shiftRows" :key="shift.maCa">
                  <td class="border border-stone-200 bg-stone-50/70 p-2.5 align-top">
                    <div class="font-semibold text-slate-900">{{ shift.tenCa }}</div>
                    <div class="text-[11px] text-stone-500 tabular-nums">{{ shift.gioBatDau?.slice(0, 5) }}–{{ shift.gioKetThuc?.slice(0, 5) }}</div>
                  </td>
                  <td
                    v-for="day in boardDays"
                    :key="`${day}-${shift.maCa}`"
                    class="h-24 cursor-pointer border border-stone-200 p-1.5 align-top transition-colors"
                    :class="selectedCell.ngay === day && selectedCell.maCa === shift.maCa
                      ? 'bg-orange-50/70 ring-2 ring-inset ring-orange-600'
                      : 'bg-white hover:bg-stone-50'"
                    :data-testid="`cell-${day}-${shift.maCa}`"
                    @click="selectCell(day, shift.maCa)"
                  >
                    <div
                      v-for="item in cellItems(day, shift.maCa)"
                      :key="item.maDangKy"
                      class="mb-1 flex items-center gap-1.5 truncate rounded border px-1.5 py-1 text-[11.5px]"
                      :class="item.trangThai === 'APPROVED'
                        ? 'border-emerald-200 bg-emerald-50/60 text-emerald-950'
                        : 'border-amber-200 bg-amber-50/70 text-amber-950'"
                    >
                      <span class="h-1.5 w-1.5 shrink-0 rounded-full" :class="item.trangThai === 'APPROVED' ? 'bg-emerald-600' : 'bg-amber-600'"></span>
                      <span class="truncate">{{ admin ? employeeLabel(item) : (item.trangThai === 'APPROVED' ? 'Đã chốt' : 'Chờ duyệt') }}</span>
                    </div>
                    <span v-if="!cellItems(day, shift.maCa).length" class="text-[11px] text-stone-400">—</span>
                  </td>
                </tr>
              </tbody>
            </table>
          </div>
        </section>

        <!-- Rejected items tucked cleanly away from open board -->
        <details v-if="!isSelectedWindowClosed" data-testid="rejected-drawer" class="panel !py-3">
          <summary class="cursor-pointer text-xs font-semibold text-stone-600">
            Yêu cầu đã từ chối ({{ rejectedItems.length }})
          </summary>
          <div v-if="rejectedItems.length" class="mt-3 divide-y divide-stone-200 border-t border-stone-200 text-xs">
            <div v-for="item in rejectedItems" :key="item.maDangKy" class="flex flex-wrap items-center justify-between gap-2 py-2">
              <span class="tabular-nums">
                <strong>{{ admin ? employeeLabel(item) + " · " : "" }}{{ fmtShort(item.ngay) }}</strong> · {{ shiftLabel(item.maCa) }}
              </span>
              <span class="text-stone-500">Đã từ chối</span>
            </div>
          </div>
          <p v-else class="mt-2 text-xs text-stone-500">Không có yêu cầu bị từ chối trong tuần này.</p>
        </details>
      </div>

      <!-- Right Inspector Panel -->
      <aside class="panel sticky top-20 space-y-4" data-testid="schedule-inspector">
        <div class="border-b border-stone-200 pb-3">
          <p class="text-xs text-stone-500 tabular-nums">{{ weekdayShort(selectedCell.ngay) }} · {{ shiftHours(selectedCell.maCa) }}</p>
          <h3 class="text-sm font-semibold text-slate-900">{{ shiftLabel(selectedCell.maCa) }}</h3>
        </div>

        <!-- Admin Inspector -->
        <template v-if="admin && auth.can('SCHEDULE_APPROVE')">
          <p v-if="!selectedCellItems.length" class="muted text-xs">Chưa có nhân viên đăng ký ca này.</p>
          <article
            v-for="item in selectedCellItems"
            :key="item.maDangKy"
            class="rounded-lg border border-stone-200 border-l-4 p-3 space-y-2 text-xs"
            :class="item.trangThai === 'APPROVED' ? 'border-l-emerald-600' : 'border-l-amber-500'"
          >
            <div class="flex items-center justify-between gap-2">
              <strong class="text-slate-900">{{ employeeLabel(item) }}</strong>
              <span class="text-stone-600">{{ item.trangThai === 'APPROVED' ? 'Đã chốt' : 'Chờ duyệt' }}</span>
            </div>
            <p v-if="item.lyDoDieuChuyen" class="text-stone-500">Điều chuyển: {{ item.lyDoDieuChuyen }}</p>
            <div v-if="!isSelectedWindowClosed" class="flex flex-wrap gap-1.5 pt-1">
              <template v-if="item.trangThai === 'PENDING'">
                <button type="button" class="btn-primary !py-1 !px-2.5 text-xs" :data-testid="`approve-${item.maDangKy}`" :disabled="busy" @click="decide(item, 'APPROVE')">Duyệt</button>
                <button type="button" class="btn-danger !py-1 !px-2.5 text-xs" :data-testid="`reject-${item.maDangKy}`" :disabled="busy" @click="decide(item, 'REJECT')">Từ chối</button>
              </template>
              <template v-else-if="item.trangThai === 'APPROVED'">
                <button type="button" class="btn !py-1 !px-2.5 text-xs" :data-testid="`open-transfer-${item.maDangKy}`" :disabled="busy" @click="openTransfer(item)">Điều chuyển</button>
                <button type="button" class="btn-danger !py-1 !px-2.5 text-xs" :data-testid="`cancel-shift-${item.maDangKy}`" :disabled="busy" @click="cancelRegistration(item)">Hủy ca</button>
              </template>
            </div>
          </article>

          <form v-if="transferTarget" data-testid="transfer-shift-form" class="rounded-lg border border-stone-300 bg-stone-50 p-3 space-y-2.5" @submit.prevent="submitTransfer">
            <h4 class="text-xs font-semibold">Điều chuyển {{ employeeLabel(transferTarget) }}</h4>
            <label class="label">Ngày mới *<input v-model="transferForm.ngay" data-testid="transfer-date" type="date" class="field !h-8 text-xs" required :disabled="busy" /></label>
            <label class="label">Ca mới *
              <select v-model.number="transferForm.maCa" data-testid="transfer-shift" class="field !h-8 text-xs" required :disabled="busy">
                <option v-for="s in shiftRows" :key="s.maCa" :value="s.maCa">{{ s.tenCa }}</option>
              </select>
            </label>
            <label class="label">Lý do điều chuyển *<input v-model="transferForm.lyDo" data-testid="transfer-reason" class="field !h-8 text-xs" maxlength="1000" required :disabled="busy" /></label>
            <div class="flex gap-2">
              <button type="submit" class="btn-primary !py-1 text-xs" :disabled="busy">{{ transferUncertain ? "Thử lại" : "Xác nhận" }}</button>
              <button type="button" class="btn !py-1 text-xs" :disabled="busy" @click="transferTarget = null">Đóng</button>
            </div>
          </form>
        </template>

        <!-- Staff Inspector -->
        <template v-else-if="!admin && auth.can('SCHEDULE_REGISTER')">
          <div data-testid="shift-register-section" class="space-y-3">
            <article
              v-if="selectedCellItems.length"
              class="rounded-lg border border-stone-200 border-l-4 p-3 space-y-2 text-xs"
              :class="selectedCellItems[0].trangThai === 'APPROVED' ? 'border-l-emerald-600' : 'border-l-amber-500'"
            >
              <strong class="block text-slate-900">
                {{ selectedCellItems[0].trangThai === 'APPROVED' ? 'Ca đã được Admin chốt' : 'Yêu cầu của bạn đang chờ duyệt' }}
              </strong>
              <p v-if="selectedCellItems[0].lyDoDieuChuyen" class="text-stone-500">Điều chuyển: {{ selectedCellItems[0].lyDoDieuChuyen }}</p>
              <p v-if="selectedCellItems[0].trangThai === 'APPROVED'" class="text-stone-500">Ca đã chốt không thể tự hủy.</p>
              <button
                v-else-if="!isSelectedWindowClosed"
                type="button"
                class="btn-danger !py-1 !px-2.5 text-xs"
                :data-testid="`cancel-shift-${selectedCellItems[0].maDangKy}`"
                :disabled="busy"
                @click="cancelRegistration(selectedCellItems[0])"
              >
                Hủy yêu cầu ca
              </button>
            </article>
            <div v-else-if="!isSelectedWindowClosed" class="space-y-2">
              <p class="muted text-xs">Bạn chưa đăng ký ca này.</p>
              <button
                type="button"
                class="btn-primary w-full justify-center"
                data-testid="register-selected-cell"
                :disabled="busy"
                @click="registerSelectedCell"
              >
                {{ registerUncertain ? "Thử lại yêu cầu ca" : "+ Yêu cầu làm ca này" }}
              </button>
            </div>
            <p v-else class="muted text-xs">Đợt đăng ký này đã đóng.</p>
          </div>
        </template>
      </aside>
    </div>
  </div>
</template>
<script setup>
import { computed, onMounted, ref } from "vue";
import { useAuthStore } from "@/stores/auth";
import { scheduleService } from "@/services/api/scheduleService";
import { catalogService } from "@/services/api/catalogService";
import { useSpaCommand } from "@/composables/useSpaCommand";
import { addDays, localDate, weekDays } from "@/utils/dates";
import { formatDateTime } from "@/utils/formatters";

const props = defineProps({ admin: Boolean });
const auth = useAuthStore();

const windowCmd = useSpaCommand(), registerCmd = useSpaCommand(), decideCmd = useSpaCommand(), transferCmd = useSpaCommand(), cancelCmd = useSpaCommand();
const { busy: windowBusy, uncertain: windowUncertain } = windowCmd;
const { busy: registerBusy, uncertain: registerUncertain } = registerCmd;
const { busy: decideBusy } = decideCmd;
const { busy: transferBusy, uncertain: transferUncertain } = transferCmd;
const { busy: cancelBusy } = cancelCmd;
const busy = computed(() => windowBusy.value || registerBusy.value || decideBusy.value || transferBusy.value || cancelBusy.value);

const today = localDate();
const currentWeek = weekDays();
const nextMonday = addDays(currentWeek[0], 7);

const loading = ref(false), error = ref(""), message = ref("");
const showWindowForm = ref(false);
const windows = ref([]), selectedWindowId = ref(null);
const items = ref([]), filterEmployeeId = ref("");
const shiftRows = ref([
  { maCa: 1, tenCa: "Ca Sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00" },
  { maCa: 2, tenCa: "Ca Chiều", gioBatDau: "13:00:00", gioKetThuc: "17:00:00" },
]);

const boardRange = ref({ tuNgay: currentWeek[0], denNgay: currentWeek[6] });
const selectedCell = ref({ ngay: currentWeek[0], maCa: 1 });

const windowForm = ref({
  tuNgay: nextMonday,
  denNgay: addDays(nextMonday, 6),
  moAt: `${today}T08:00`,
  dongAt: `${addDays(today, 5)}T18:00`,
});
const transferTarget = ref(null), transferForm = ref({ ngay: "", maCa: 1, lyDo: "" });

const sortedWindows = computed(() =>
  [...windows.value].sort((a, b) => a.tuNgay.localeCompare(b.tuNgay) || a.maDot - b.maDot),
);

const selectedWindow = computed(() =>
  sortedWindows.value.find((w) => w.maDot === selectedWindowId.value) ?? null,
);

function windowState(w) {
  const now = Date.now();
  const mo = Date.parse(w.moAt);
  const dong = Date.parse(w.dongAt);
  if (now > dong) return { closed: true, label: "Đã đóng", dot: "bg-stone-400" };
  if (now < mo) return { closed: false, label: "Sắp mở", dot: "bg-amber-500" };
  return { closed: false, label: "Đang mở", dot: "bg-emerald-600" };
}

const isSelectedWindowClosed = computed(() =>
  selectedWindow.value ? windowState(selectedWindow.value).closed : false,
);

const boardDays = computed(() => {
  const days = [];
  let cursor = boardRange.value.tuNgay;
  while (cursor <= boardRange.value.denNgay && days.length < 14) {
    days.push(cursor);
    cursor = addDays(cursor, 1);
  }
  return days;
});

const rejectedItems = computed(() => items.value.filter((i) => i.trangThai === "REJECTED"));

function cellItems(day, maCa) {
  return items.value.filter(
    (i) =>
      i.ngay === day &&
      i.maCa === maCa &&
      (isSelectedWindowClosed.value ? i.trangThai === "APPROVED" : i.trangThai !== "REJECTED"),
  );
}

const selectedCellItems = computed(() => cellItems(selectedCell.value.ngay, selectedCell.value.maCa));

function fmtShort(iso) {
  if (!iso || iso.length < 10) return iso ?? "";
  return `${iso.slice(8, 10)}/${iso.slice(5, 7)}`;
}
function weekdayShort(iso) {
  if (!iso) return "";
  const dows = ["CN", "T2", "T3", "T4", "T5", "T6", "T7"];
  const d = new Date(`${iso}T00:00:00Z`);
  return `${dows[d.getUTCDay()]} ${fmtShort(iso)}`;
}
function employeeLabel(item) {
  return item.tenNhanVien || `NV #${item.maNhanVien}`;
}
function shiftLabel(maCa) {
  return shiftRows.value.find((s) => s.maCa === maCa)?.tenCa ?? `Ca #${maCa}`;
}
function shiftHours(maCa) {
  const s = shiftRows.value.find((x) => x.maCa === maCa);
  return s ? `${s.gioBatDau?.slice(0, 5)}–${s.gioKetThuc?.slice(0, 5)}` : "";
}

function selectCell(ngay, maCa) {
  selectedCell.value = { ngay, maCa };
  transferTarget.value = null;
}

async function selectWindow(w) {
  selectedWindowId.value = w.maDot;
  boardRange.value = { tuNgay: w.tuNgay, denNgay: w.denNgay };
  selectedCell.value = { ngay: w.tuNgay, maCa: shiftRows.value[0]?.maCa ?? 1 };
  transferTarget.value = null;
  await loadSchedule();
}

async function loadShiftMetadata() {
  if (typeof catalogService.getBookingOptions !== "function") return;
  try {
    const res = await catalogService.getBookingOptions({ ngay: today });
    if (res?.success && Array.isArray(res.data?.ca) && res.data.ca.length) {
      shiftRows.value = res.data.ca;
    }
  } catch {
    // Keep default shift labels if booking-options is unavailable.
  }
}

async function loadWindows() {
  if (typeof scheduleService.listShiftWindows !== "function") return;
  try {
    const res = await scheduleService.listShiftWindows();
    if (!res?.success || !Array.isArray(res.data)) return;
    windows.value = res.data;
    if (windows.value.length && selectedWindowId.value == null) {
      const openOne = sortedWindows.value.find((w) => !windowState(w).closed) ?? sortedWindows.value[sortedWindows.value.length - 1];
      selectedWindowId.value = openOne.maDot;
      boardRange.value = { tuNgay: openOne.tuNgay, denNgay: openOne.denNgay };
      selectedCell.value = { ngay: openOne.tuNgay, maCa: shiftRows.value[0]?.maCa ?? 1 };
    }
  } catch {
    // Keep current week fallback if listShiftWindows is not available.
  }
}

async function loadSchedule() {
  loading.value = true;
  error.value = "";
  try {
    const query = { tuNgay: boardRange.value.tuNgay, denNgay: boardRange.value.denNgay };
    if (props.admin && auth.isAdmin && Number.isInteger(filterEmployeeId.value) && filterEmployeeId.value > 0) {
      query.maNhanVien = filterEmployeeId.value;
    }
    const res = await scheduleService.getWorkSchedule(query);
    if (!res.success) throw res;
    items.value = res.data ?? [];
    // Keep selectedCell pointed at first item if current selection is outside range
    if (!boardDays.value.includes(selectedCell.value.ngay)) {
      selectedCell.value = { ngay: items.value[0]?.ngay ?? boardRange.value.tuNgay, maCa: items.value[0]?.maCa ?? shiftRows.value[0]?.maCa ?? 1 };
    }
  } catch (e) {
    error.value = e.message || "Không tải được lịch làm việc.";
  } finally {
    loading.value = false;
  }
}

async function reloadAll() {
  await loadWindows();
  await loadSchedule();
}

function toVietnamIso(localDateTime) {
  return localDateTime.length === 16 ? `${localDateTime}:00+07:00` : localDateTime;
}

async function submitWindow() {
  if (busy.value) return;
  error.value = ""; message.value = "";
  try {
    const res = await windowCmd.run(
      {
        tuNgay: windowForm.value.tuNgay,
        denNgay: windowForm.value.denNgay,
        moAt: toVietnamIso(windowForm.value.moAt),
        dongAt: toVietnamIso(windowForm.value.dongAt),
      },
      scheduleService.createShiftWindow,
    );
    showWindowForm.value = false;
    message.value = "Đã mở đợt đăng ký ca.";
    if (res?.data?.maDot) {
      if (!windows.value.some((w) => w.maDot === res.data.maDot)) windows.value.push(res.data);
      await selectWindow(res.data);
    } else {
      await reloadAll();
    }
  } catch (e) { error.value = e.message || "Không thể tạo đợt đăng ký ca."; }
}

async function registerSelectedCell() {
  if (busy.value) return;
  error.value = ""; message.value = "";
  try {
    await registerCmd.run(
      { ngay: selectedCell.value.ngay, maCa: Number(selectedCell.value.maCa) },
      scheduleService.registerShift,
    );
    message.value = "Đã gửi yêu cầu đăng ký ca.";
    await loadSchedule();
  } catch (e) { error.value = e.message || "Không thể đăng ký ca."; }
}

async function decide(item, quyetDinh) {
  if (busy.value) return;
  const lyDo = quyetDinh === "REJECT" ? (window.prompt("Lý do từ chối (tùy chọn):") ?? undefined) : undefined;
  error.value = ""; message.value = "";
  try {
    await decideCmd.run({ maDangKy: item.maDangKy, quyetDinh, lyDo }, scheduleService.decideShiftRegistration);
    message.value = quyetDinh === "APPROVE" ? "Đã duyệt ca làm việc." : "Đã từ chối yêu cầu ca.";
    await loadSchedule();
  } catch (e) { error.value = e.message || "Không thể xử lý đăng ký ca."; }
}

async function cancelRegistration(item) {
  if (busy.value) return;
  const lyDo = props.admin ? (window.prompt("Lý do hủy ca (tùy chọn):") ?? undefined) : undefined;
  error.value = ""; message.value = "";
  try {
    await cancelCmd.run({ maDangKy: item.maDangKy, lyDo }, scheduleService.cancelShiftRegistration);
    message.value = props.admin ? "Đã hủy ca làm việc. Nhân viên có thể yêu cầu lại." : "Đã hủy yêu cầu ca đang chờ.";
    await loadSchedule();
  } catch (e) { error.value = e.message || "Không thể hủy đăng ký ca."; }
}

function openTransfer(item) {
  transferTarget.value = item;
  transferForm.value = { ngay: item.ngay, maCa: item.maCa, lyDo: "" };
}

async function submitTransfer() {
  if (!transferTarget.value || busy.value) return;
  error.value = ""; message.value = "";
  try {
    await transferCmd.run(
      {
        maDangKy: transferTarget.value.maDangKy,
        ngay: transferForm.value.ngay,
        maCa: Number(transferForm.value.maCa),
        lyDo: transferForm.value.lyDo.trim(),
      },
      scheduleService.transferShiftRegistration,
    );
    transferTarget.value = null;
    message.value = "Đã điều chuyển ca làm việc.";
    await loadSchedule();
  } catch (e) { error.value = e.message || "Không thể điều chuyển ca."; }
}

onMounted(async () => {
  await loadShiftMetadata();
  await loadWindows();
  await loadSchedule();
});
</script>
