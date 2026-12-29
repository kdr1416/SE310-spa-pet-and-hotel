<template>
  <section class="schedule min-w-0 space-y-4 text-sm text-slate-800">
    <p v-if="!canView" role="alert">Tài khoản chưa được cấp quyền xem lịch</p>
    <template v-else>
      <header class="flex flex-wrap items-center justify-between gap-3">
        <h2 class="font-heading text-lg font-extrabold text-slate-900">{{ admin ? "Lịch làm việc nhân viên" : "Lịch làm việc của bạn" }}</h2>
        <button v-if="canManage" type="button" class="btn" :disabled="locked || initializing"
          data-testid="toggle-window-form" @click="openPane({ kind: 'window' })">Mở đợt đăng ký</button>
        <div v-if="!admin" role="group" aria-label="Kiểu xem" class="flex rounded-xl bg-stone-100 p-1">
          <button v-for="mode in ['week', 'month']" :key="mode" type="button"
            class="rounded-lg px-4 font-semibold" :data-testid="'calendar-view-' + mode"
            :aria-pressed="calendarView === mode" :disabled="locked || initializing"
            @click="changeView(mode)">
            {{ mode === "week" ? "Tuần" : "Tháng" }}
          </button>
        </div>
      </header>
      <p v-if="initializing" role="status">Đang tải lịch…</p>
      <template v-else>
        <UpcomingShiftsCard v-if="!admin" :regs="upcoming" :shifts="allShifts" :clock="clock"
          :failed="upcomingError || shiftsError" @retry="retryUpcoming" />
        <p v-if="!windowsReady" role="status">Đang tải đợt đăng ký…</p>
        <div v-else-if="windowsError" role="alert">
          Chưa tải được đợt đăng ký
          <button type="button" class="btn" @click="loadWindows">Tải lại</button>
        </div>
        <div v-else data-testid="window-lines" class="flex items-start gap-3 rounded-xl border border-sky-200 bg-sky-50 px-4 py-3 text-sky-900">
          <CalendarDays :size="18" aria-hidden="true" class="shrink-0" />
          <div><p v-for="(line, i) in windowLines(windows, clock.ms)" :key="i">{{ line }}</p></div>
        </div>
        <div v-if="canManage" data-testid="alert-strip" class="flex flex-wrap items-center gap-3 rounded-xl border border-stone-200 bg-white p-3">
          <span v-if="!upcomingReady" role="status">Đang tải danh sách chờ duyệt…</span>
          <template v-else-if="upcomingError">
            <button type="button" class="btn" data-testid="open-queue" :disabled="locked"
              @click="openPane({ kind: 'queue' })">Chưa tải được danh sách chờ duyệt</button>
          </template>
          <template v-else>
            <strong>{{ queue.length ? queue.length + " yêu cầu chờ duyệt" : "Không có yêu cầu chờ duyệt" }}</strong>
            <span v-if="uncovered.length" class="font-semibold text-rose-800">{{ uncovered.length }} ca có khách nhưng chưa ai được duyệt</span>
            <button v-if="uncovered.length" type="button" class="btn" data-testid="show-uncovered"
              :disabled="locked" @click="showUncovered">Xem ca thiếu</button>
            <button v-if="queue.length || rejected.length" type="button" class="btn-primary" data-testid="open-queue"
              :disabled="locked" @click="openPane({ kind: 'queue' })">{{ queue.length ? "Xem và duyệt" : "Xem yêu cầu đã từ chối" }}</button>
          </template>
        </div>
        <p v-if="admin && unknownDemand" role="alert">Chưa kiểm tra được tình trạng đặt khách</p>
        <nav class="flex flex-wrap items-center gap-2" aria-label="Chuyển ngày">
          <button type="button" class="btn" data-testid="nav-prev-period" aria-label="Kỳ trước"
            :disabled="locked" @click="movePeriod(-1)"><ChevronLeft :size="18" /></button>
          <strong class="tabular-nums">{{ periodLabel }}</strong>
          <button type="button" class="btn" data-testid="nav-next-period" aria-label="Kỳ sau"
            :disabled="locked" @click="movePeriod(1)"><ChevronRight :size="18" /></button>
          <button type="button" class="btn" data-testid="nav-today" :disabled="locked"
            @click="showPeriod(clock.today)">Hôm nay</button>
          <div v-if="admin && !narrow" role="group" aria-label="Số ngày" class="flex gap-1">
            <button v-for="n in [7,14]" :key="n" class="btn" type="button" :disabled="locked"
              :aria-pressed="span === n" :data-testid="'roster-span-' + n" @click="changeSpan(n)">{{ n }} ngày</button>
          </div>
        </nav>
        <div v-if="admin" role="group" aria-label="Lọc ca" class="flex flex-wrap gap-2">
          <button v-for="s in [{ maCa: null, tenCa: 'Mọi ca' }, ...allShifts]" :key="s.maCa ?? 'all'"
            type="button" class="btn max-w-full" :disabled="locked" :aria-pressed="filter === s.maCa"
            :data-testid="'filter-shift-' + (s.maCa ?? 'all')" @click="filter = s.maCa">{{ s.tenCa }}</button>
        </div>
        <div v-if="shiftsError" role="alert">
          Chưa tải được giờ ca
          <button type="button" data-testid="shifts-retry" class="btn" @click="loadShifts">Tải lại</button>
        </div>
        <div v-if="visibleError" role="alert">
          Chưa tải được lịch làm việc
          <button type="button" data-testid="visible-retry" class="btn" @click="loadVisible">Tải lại</button>
        </div>
        <p v-if="holidaysUnknown" role="alert">Chưa kiểm tra được ngày nghỉ</p>
        <div v-if="commandError && !confirmTarget && !pane" role="alert">
          {{ commandError }}
          <button v-if="uncertain" type="button" class="btn" data-testid="command-retry"
            :disabled="sending" @click="retryCommand">Thử lại</button>
        </div>
        <p v-if="message" role="status" class="font-medium text-emerald-900">{{ message }}</p>
        <p v-if="stale" role="status" class="sr-only">Đang tải lịch…</p>
        <div v-if="admin" class="roster-layout">
          <div class="min-w-0" :class="{ stale }" :aria-busy="stale">
            <AdminRosterMatrix v-if="visible !== null" v-model:selected-day="selectedDay"
              :days="days" :shifts="filteredShifts" :regs="visible" :slots="shiftsError ? null : visibleSlots"
              :closed-today="closedToday" :holidays="holidays" :clock="clock" :narrow="narrow"
              :locked="locked || stale" @open="openPane({ kind: 'detail', maDangKy: $event.maDangKy })" />
            <p v-else-if="!visibleError" role="status">Đang tải lịch…</p>
          </div>
          <component v-if="pane" :is="bottom ? Dialog : 'aside'" v-bind="paneAttrs" aria-labelledby="pane-heading"
            @update:visible="!$event && closePane()">
            <div class="schedule-pane">
              <div class="flex items-center justify-between gap-2 border-b border-stone-200 pb-3">
                <h3 ref="paneTitle" id="pane-heading" data-testid="pane-title" tabindex="-1" class="text-lg font-bold">
                  {{ pane.kind === "queue" ? (!upcomingReady || upcomingError ? "Chờ duyệt" : "Chờ duyệt (" + queue.length + ")")
                    : pane.kind === "window" ? "Mở đợt đăng ký" : "Chi tiết ca" }}
                </h3>
                <button class="btn" type="button" aria-label="Đóng" data-testid="close-pane"
                  :disabled="locked || !!confirmTarget" @click="closePane"><X :size="18" /></button>
              </div>
              <div v-if="commandError && !confirmTarget" role="alert" class="text-rose-800">
                {{ commandError }}
                <button v-if="uncertain" type="button" class="btn" data-testid="command-retry"
                  :disabled="sending" @click="retryCommand">Thử lại</button>
              </div>
              <p v-if="pane.kind === 'queue' && !upcomingReady" class="py-3">Đang tải…</p>
              <ShiftApprovalQueue v-else-if="pane.kind === 'queue'" :regs="queue" :rejected="rejected" :shifts="allShifts"
                :uncovered="uncovered" :failed="upcomingError" :locked="locked" @retry="loadUpcoming" @approve="approve" @reject="ask('reject', $event)" />
              <ShiftWindowForm v-else-if="pane.kind === 'window'" :today="clock.today" :locked="locked" @submit="createWindow" />
              <ShiftDetail v-else :reg="detail" :shift="detailShift" :shifts="allShifts"
                :slot="detailSlot" :coworkers="coworkers" :can-approve="canManage" :locked="locked"
                @approve="approve" @reject="ask('reject', $event)" @cancel="ask('cancel', $event)" @transfer="moveShift" />
            </div>
          </component>
        </div>
        <StaffShiftGrid v-else-if="visible !== null" :class="{ stale }" :aria-busy="stale" :days="days" :mode="shown.mode"
          :shifts="allShifts" :cells="cells" :regs="visible" :today="clock.today"
          :locked="locked || stale" :sending-key="sending ? sendingKey : ''"
          @register="registerShift" @withdraw="ask('withdraw', $event)" @explain="explainRejection"
          @open-day="showPeriod($event, 'week')" />
        <p v-else-if="!visibleError" role="status">Đang tải lịch…</p>
        <ConfirmReasonDialog v-if="confirmTarget" class="schedule-confirm" :visible="true" :title="dialog.title"
          :description="dialog.description" :reason-label="dialog.reason" :reason-required="confirmTarget.kind === 'reject'"
          cancel-label="Quay lại" :confirm-label="uncertain ? 'Thử lại' : dialog.action"
          :busy="sending" :uncertain="uncertain" :error="commandError"
          @cancel="closeConfirmation" @confirm="confirmAction" />
      </template>
    </template>
  </section>
</template>

<script setup>
import { computed, onMounted, onUnmounted, ref, nextTick, watch } from "vue";
import { CalendarDays, ChevronLeft, ChevronRight, X } from "lucide-vue-next";
import StaffShiftGrid from "@/components/schedule/StaffShiftGrid.vue";
import { hasExplicitGrant } from "@/utils/permissions";
import { shortDate } from "@/utils/dates";
import {
  listUncovered, pendingQueue, rejectedList, readSlots,
  clockAt, dayText, defaultStaffWeek, shiftText, staffCell, windowLines,
  windowState as registrationState, withLeftoverShifts,
} from "@/utils/workSchedule";
import { useAuthStore } from "@/stores/auth";
import { scheduleService } from "@/services/api/scheduleService";
import { catalogService } from "@/services/api/catalogService";
import { adminConfigService } from "@/services/api/adminConfigService";
import { useSpaCommand } from "@/composables/useSpaCommand";
import { addDays, weekDays } from "@/utils/dates";
import AdminRosterMatrix from "@/components/schedule/AdminRosterMatrix.vue";
import UpcomingShiftsCard from "@/components/schedule/UpcomingShiftsCard.vue";
import ConfirmReasonDialog from "@/components/shared/ConfirmReasonDialog.vue";
import Dialog from "primevue/dialog";
import ShiftDetail from "@/components/schedule/ShiftDetail.vue";
import ShiftApprovalQueue from "@/components/schedule/ShiftApprovalQueue.vue";
import ShiftWindowForm from "@/components/schedule/ShiftWindowForm.vue";

const props = defineProps({ admin: Boolean });
const auth = useAuthStore();

const message = ref("");
const calendarView = ref("week");
const windows = ref([]);
const confirmTarget = ref(null);
const canManage = computed(() => props.admin && auth.isAdmin && hasExplicitGrant(auth.user, "SCHEDULE_APPROVE"));
const canReadSlots = computed(() => props.admin && hasExplicitGrant(auth.user, "SYSTEM_CONFIG"));
const visibleSlots = ref(null);
const upcomingSlots = ref(null);
const span = ref(7);
const selectedDay = ref("");
const filter = ref(null);
const media = window.matchMedia?.("(max-width: 900px)");
const narrow = ref(Boolean(media?.matches));
const pane = ref(null);
const paneTitle = ref(null);
const bottom = ref(false);
let opener;
const paneAttrs = computed(() => bottom.value ? {
  visible: true, position: "bottom", modal: true, showHeader: false, closable: !locked.value && !confirmTarget.value,
  closeOnEscape: !locked.value && !confirmTarget.value, style: { width: "100%", maxHeight: "90dvh" },
} : { class: "sidebar" });
const closedToday = computed(() => (shifts.value ?? []).filter(s => s.moNhanKhach === false)
  .map(s => ({ maCa: s.maCa, ngay: clock.value.today, moNhanKhach: false })));
const unknownDemand = computed(() => shiftsError.value || !canReadSlots.value ||
  (visible.value !== null && !visibleSlots.value) || (canManage.value && upcomingReady.value && !upcomingError.value && !upcomingSlots.value));
const filteredShifts = computed(() => filter.value === null ? allShifts.value :
  allShifts.value.filter(s => s.maCa === filter.value));
const queue = computed(() => pendingQueue(upcoming.value, allShifts.value, clock.value));
const rejected = computed(() => rejectedList(upcoming.value, allShifts.value, clock.value));
const uncovered = computed(() => shiftsError.value || upcomingError.value ? [] : listUncovered({
  slots: upcomingSlots.value, regs: upcoming.value, shifts: allShifts.value, clock: clock.value,
}));
const detail = computed(() => {
  const match = r => r.maDangKy === pane.value?.maDangKy;
  return visible.value?.find(match) ?? upcoming.value.find(match) ?? null;
});
const detailShift = computed(() => allShifts.value.find(s => s.maCa === detail.value?.maCa));
function sameSlot(row) {
  return row.ngay === detail.value?.ngay && row.maCa === detail.value?.maCa;
}
const detailSlot = computed(() => visibleSlots.value?.find(sameSlot) ?? null);
const coworkers = computed(() => (visible.value ?? []).filter(r => sameSlot(r) &&
  r.maDangKy !== detail.value.maDangKy && r.trangThai === "APPROVED"));

async function openPane(next) {
  if (locked.value || confirmTarget.value || (!canManage.value && next.kind !== "detail")) return;
  opener = document.activeElement;
  if (!pane.value) bottom.value = narrow.value;
  pane.value = next;
  await nextTick();
  paneTitle.value?.focus();
}

function closePane() {
  if (locked.value || confirmTarget.value || !pane.value) return;
  const id = opener?.dataset?.testid;
  const target = opener;
  pane.value = null;
  nextTick(() => {
    const current = target?.isConnected ? target : document.querySelector('[data-testid="' + id + '"]');
    current?.focus();
  });
}

function handleEscape(event) {
  if (event.key === "Escape" && !bottom.value) closePane();
}

function resize(event) {
  narrow.value = event.matches;
  if (!props.admin || !event.matches || span.value === 7) return;
  span.value = 7;
  range.value = { ...range.value, denNgay: addDays(range.value.tuNgay, 6) };
  if (!shown.value) return;
  shown.value = { ...shown.value, denNgay: addDays(shown.value.tuNgay, 6) };
  if (selectedDay.value > shown.value.denNgay) selectedDay.value = shown.value.tuNgay;
}

function changeSpan(n) {
  if (locked.value || n === span.value || narrow.value) return;
  span.value = n;
  showPeriod(range.value.tuNgay);
}

async function showUncovered() {
  if (locked.value || !uncovered.value.length) return;
  const { ngay, maCa } = uncovered.value[0];
  filter.value = null;
  const current = scope;
  const loading = ngay < range.value.tuNgay || ngay > range.value.denNgay ? showPeriod(ngay) : null;
  const request = visibleLoad;
  await loading;
  if (current !== scope || request !== visibleLoad || ngay < range.value.tuNgay || ngay > range.value.denNgay) return;
  selectedDay.value = ngay;
  await nextTick();
  document.querySelector(`[data-testid="roster-count-${ngay}-${maCa}"]`)?.scrollIntoView?.({ block: "nearest", inline: "center" });
}

function readPair(query, slotsEnd = query.denNgay) {
  const slots = canReadSlots.value
    ? adminConfigService.getSlots({ tuNgay: query.tuNgay, denNgay: slotsEnd }).then(readSlots, () => null)
    : null;
  return Promise.all([readSchedule(query), slots]);
}

function startCalendar() {
  if (!props.admin) return startStaff();
  resetAll();
  if (!canView.value) return;
  clock.value = clockAt();
  if (canManage.value && !narrow.value) pane.value = { kind: "queue" };
  loadShifts();
  loadWindows();
  if (canManage.value) loadUpcoming();
  showPeriod(clock.value.today);
  initializing.value = false;
}

const canView = computed(() => hasExplicitGrant(auth.user, "SCHEDULE_REGISTER"));
const canCare = computed(() => hasExplicitGrant(auth.user, "CARE_UPDATE"));
const clock = ref(clockAt());
const shifts = ref(null);
const shiftsError = ref(false);
const windowsReady = ref(false);
const upcomingReady = ref(false);
const windowsError = ref(false);
const range = ref(null);
const visible = ref(null);
// The period the grid draws: it trails `range` until that period's rows arrive, so the page never blanks.
const shown = ref(null);
const stale = computed(() => shown.value !== null &&
  (shown.value.tuNgay !== range.value.tuNgay || shown.value.denNgay !== range.value.denNgay));
const visibleError = ref(false);
const upcoming = ref([]);
const upcomingError = ref(false);
const holidays = ref(new Set());
const holidaysUnknown = ref(false);
const initializing = ref(true);
const commandError = ref("");
const sendingKey = ref("");
const command = useSpaCommand();
const { busy: sending, uncertain } = command;
const locked = computed(() => sending.value || uncertain.value);
const allShifts = computed(() => withLeftoverShifts(shifts.value, [...(visible.value ?? []), ...upcoming.value]));
const upcomingRange = computed(() => ({ tuNgay: clock.value.today, denNgay: addDays(clock.value.today, 89) }));
const periodLabel = computed(() => calendarView.value === "week"
  ? shortDate(range.value.tuNgay) + " – " + shortDate(range.value.denNgay)
  : "Tháng " + range.value.tuNgay.slice(5, 7) + "/" + range.value.tuNgay.slice(0, 4));
const days = computed(() => {
  const result = [];
  for (let d = shown.value.tuNgay; d <= shown.value.denNgay; d = addDays(d, 1)) result.push(d);
  return result;
});

function cellInput(mine) {
  return { mine, shifts: allShifts.value, windows: windows.value, holidays: holidays.value,
    canCare: canCare.value, clock: clock.value };
}
const cells = computed(() => {
  if (shown.value.mode === "month") return {};
  const input = cellInput(visible.value);
  const result = {};
  for (const ngay of days.value) {
    result[ngay] = {};
    for (const shift of input.shifts) result[ngay][shift.maCa] = staffCell({ ...input, ngay, shift });
  }
  return result;
});

// Each request invalidates only older reads of the same data.
let scope = 0, visibleLoad = 0, upcomingLoad = 0, windowsLoad = 0, shiftsLoad = 0, holidayLoad = 0;
let pendingCommand = null;
let returnFocus = null;
let timer;

function resetAll() {
  scope++;
  pane.value = opener = filter.value = null;
  bottom.value = false;
  visibleSlots.value = upcomingSlots.value = null;
  span.value = 7;
  visibleLoad++;
  upcomingLoad++;
  windowsLoad++;
  shiftsLoad++;
  holidayLoad++;
  command.reset();
  pendingCommand = returnFocus = null;
  confirmTarget.value = null;
  visible.value = shown.value = shifts.value = range.value = null;
  upcoming.value = [];
  windows.value = [];
  holidays.value = new Set();
  holidaysUnknown.value = visibleError.value = upcomingError.value = false;
  windowsReady.value = upcomingReady.value = false;
  windowsError.value = shiftsError.value = false;
  commandError.value = message.value = sendingKey.value = "";
  calendarView.value = "week";
  initializing.value = true;
}

async function loadShifts() {
  const id = ++shiftsLoad;
  try {
    const res = await catalogService.getBookingOptions({ ngay: clock.value.today });
    if (id !== shiftsLoad) return;
    if (!res.success || !Array.isArray(res.data?.ca)) throw res;
    shifts.value = res.data.ca;
    shiftsError.value = false;
  } catch {
    if (id !== shiftsLoad) return;
    shifts.value = null;
    shiftsError.value = true;
  }
}

async function loadWindows() {
  const id = ++windowsLoad;
  try {
    const res = await scheduleService.listShiftWindows();
    if (id !== windowsLoad) return;
    if (!res.success || !Array.isArray(res.data)) throw res;
    windows.value = res.data;
    windowsError.value = false;
  } catch {
    if (id !== windowsLoad) return;
    windows.value = [];
    windowsError.value = true;
  } finally {
    if (id === windowsLoad) windowsReady.value = true;
  }
}

async function readSchedule(query) {
  const res = await scheduleService.getWorkSchedule({ ...query });
  if (!res.success || !Array.isArray(res.data)) throw res;
  return props.admin ? res.data : res.data.filter(r => r.maNhanVien === auth.user?.maNhanVien);
}

async function loadUpcoming() {
  const id = ++upcomingLoad;
  try {
    const [rows, slots] = await readPair(upcomingRange.value, addDays(clock.value.today, 30));
    if (id !== upcomingLoad) return;
    upcomingSlots.value = slots;
    upcoming.value = rows;
    upcomingError.value = false;
  } catch {
    if (id === upcomingLoad) upcomingError.value = true;
  } finally {
    if (id === upcomingLoad) upcomingReady.value = true;
  }
}

function retryUpcoming() {
  if (shiftsError.value) loadShifts();
  if (upcomingError.value) loadUpcoming();
}

async function loadHolidays(period) {
  const id = ++holidayLoad;
  const today = clock.value.today;
  const limit = addDays(today, 90);
  const tuNgay = period.tuNgay < today ? today : period.tuNgay;
  const denNgay = period.denNgay > limit ? limit : period.denNgay;
  let unknown = period.denNgay > limit;
  let rows = [];
  if (tuNgay <= denNgay) {
    try {
      const res = await catalogService.getStayAvailability({ tuNgay, denNgay });
      if (!res.success || !Array.isArray(res.data)) throw res;
      rows = res.data;
    } catch {
      unknown = true;
    }
  }
  if (id !== holidayLoad) return;
  // Days outside this period stay: the grid may still be drawing them.
  holidays.value = new Set([...[...holidays.value].filter(d => d < period.tuNgay || d > period.denNgay),
    ...rows.filter(r => r.ngayNghi).map(r => r.ngay)]);
  holidaysUnknown.value = unknown;
}

async function loadVisible() {
  const id = ++visibleLoad;
  loadHolidays(range.value);
  try {
    const [rows, slots] = await readPair(range.value);
    if (id !== visibleLoad) return;
    visibleSlots.value = slots;
    visible.value = rows;
    visibleError.value = false;
    const { tuNgay, denNgay } = range.value;
    shown.value = { tuNgay, denNgay, mode: calendarView.value };
    if (selectedDay.value < tuNgay || selectedDay.value > denNgay) selectedDay.value = tuNgay;
  } catch {
    if (id !== visibleLoad) return;
    if (stale.value) visible.value = visibleSlots.value = shown.value = null;
    visibleError.value = true;
  }
}

function monthStart(date, delta = 0) {
  const [year, month] = date.split("-").map(Number);
  return new Date(Date.UTC(year, month - 1 + delta, 1)).toISOString().slice(0, 10);
}

function showPeriod(date, mode = calendarView.value) {
  if (locked.value) return;
  const tuNgay = mode === "month" ? monthStart(date) : weekDays(date)[0];
  const denNgay = mode === "month" ? addDays(monthStart(date, 1), -1) : addDays(tuNgay, span.value - 1);
  if (range.value?.tuNgay !== tuNgay || range.value?.denNgay !== denNgay) {
    if (pane.value?.kind === "detail") closePane();
    visibleError.value = holidaysUnknown.value = false;
    message.value = "";
  } else selectedDay.value = tuNgay;
  calendarView.value = mode;
  range.value = { tuNgay, denNgay };
  return loadVisible();
}

function changeView(mode) {
  if (mode === calendarView.value) return;
  const { tuNgay, denNgay } = range.value;
  const today = clock.value.today;
  showPeriod(today >= tuNgay && today <= denNgay ? today : tuNgay, mode);
}

function movePeriod(delta) {
  const date = range.value.tuNgay;
  showPeriod(calendarView.value === "month" ? monthStart(date, delta) : addDays(date, delta * 7));
}

async function startStaff() {
  resetAll();
  if (!canView.value) return;
  const current = scope;
  clock.value = clockAt();
  await Promise.all([loadShifts(), loadWindows(), loadUpcoming()]);
  if (current !== scope) return;
  const open = windows.value.filter(w => registrationState(w, clock.value.ms) === "OPEN");
  if (open.length) {
    await loadHolidays({
      tuNgay: open.map(w => w.tuNgay).sort()[0],
      denNgay: open.map(w => w.denNgay).sort().at(-1),
    });
  }
  if (current !== scope) return;
  const first = defaultStaffWeek(cellInput(upcoming.value));
  initializing.value = false;
  showPeriod(first);
}

function tick() {
  const previous = clock.value.today;
  clock.value = clockAt();
  if (clock.value.today === previous || !canView.value) return;
  if (initializing.value) return startStaff();
  loadShifts();
  if (!props.admin || canManage.value) loadUpcoming();
  loadVisible();
}

function removeReg(maDangKy) {
  for (const list of [visible, upcoming]) {
    if (list.value) list.value = list.value.filter(r => r.maDangKy !== maDangKy);
  }
}

function upsertReg(reg) {
  const old = [...(visible.value ?? []), ...upcoming.value].find(r => r.maDangKy === reg.maDangKy);
  const row = { ...reg, tenNhanVien: reg.tenNhanVien ?? old?.tenNhanVien,
    soPetDuocGan: reg.soPetDuocGan ?? old?.soPetDuocGan };
  removeReg(reg.maDangKy);
  for (const [list, period] of [[visible, shown.value], [upcoming, upcomingRange.value]]) {
    if (list.value && period.tuNgay <= reg.ngay && reg.ngay <= period.denNgay) list.value.push(row);
  }
}

function runCommand(action) {
  if (locked.value) return false;
  pendingCommand = action;
  return sendPending();
}

function retryCommand() {
  if (sending.value || !uncertain.value || !pendingCommand) return false;
  return sendPending();
}

async function sendPending() {
  const current = scope;
  const { fields, send, apply, success, focusId, refreshWindows, dismiss } = pendingCommand;
  message.value = commandError.value = "";
  let response;
  try {
    response = await command.run(fields, send);
  } catch (error) {
    if (scope !== current || error.errorCode === "COMMAND_SCOPE_CHANGED") return false;
    if (uncertain.value) {
      commandError.value = "Chưa rõ kết quả. " + (error.message || "");
      return false;
    }
    commandError.value = error.message || "Không thể xử lý yêu cầu.";
  }
  if (current !== scope) return false;
  if (response) {
    apply(response.data);
    message.value = success;
  }
  pendingCommand = null;
  sendingKey.value = "";
  if (confirmTarget.value) closeConfirmation();
  if (response && dismiss) closePane();
  await Promise.all([loadVisible(), loadUpcoming(), refreshWindows && loadWindows()]);
  if (current !== scope) return false;
  await nextTick();
  if (response && pane.value?.kind === "queue" && focusId) {
    const next = document.querySelector('[data-testid="' + focusId + '"]');
    (next ?? paneTitle.value)?.focus();
  }
  return current === scope && Boolean(response);
}

function registerShift(ngay, maCa) {
  if (locked.value || !canView.value) return;
  const shift = allShifts.value.find(s => s.maCa === maCa);
  if (!shift || !["REGISTER", "DUTY"].includes(cells.value[ngay]?.[maCa]?.kind)) return;
  sendingKey.value = ngay + "-" + maCa;
  return runCommand({
    fields: { ngay, maCa }, send: scheduleService.registerShift, apply: upsertReg,
    success: `Đã đăng ký ${shiftText(shift)} ${dayText(ngay)}, chờ duyệt`,
  });
}

function explainRejection() {
  commandError.value = "";
  message.value = "Bạn không thể đăng ký lại ca này. Hãy chọn ca khác hoặc liên hệ quản lý.";
}

function ask(kind, reg) {
  if (locked.value || confirmTarget.value) return;
  if (kind === "withdraw" ? props.admin || reg.maNhanVien !== auth.user?.maNhanVien : !canManage.value) return;
  returnFocus = document.activeElement;
  commandError.value = message.value = "";
  confirmTarget.value = { kind, reg };
}

function closeConfirmation() {
  confirmTarget.value = null;
  const button = returnFocus;
  returnFocus = null;
  nextTick(() => button?.focus());
}

function shiftLabel(reg) {
  const shift = allShifts.value.find(s => s.maCa === reg.maCa);
  return shift ? shiftText(shift) : "ca chưa rõ";
}

const dialog = computed(() => {
  const { kind, reg } = confirmTarget.value;
  const when = shiftLabel(reg) + " " + dayText(reg.ngay);
  const who = reg.tenNhanVien || "Nhân viên";
  if (kind === "reject") return {
    title: "Từ chối yêu cầu đăng ký ca", reason: "Lý do từ chối", action: "Xác nhận từ chối",
    description: `Từ chối ${when} của ${who}? Nếu từ chối, nhân viên không thể đăng ký lại ca này.`,
  };
  if (kind === "cancel") {
    const slot = detailSlot.value;
    const warn = reg.trangThai === "APPROVED" && !coworkers.value.length &&
      (slot?.slotDaDat > 0 || slot?.phutDaGiu > 0);
    const title = reg.trangThai === "APPROVED" ? "Hủy ca này" : "Hủy yêu cầu";
    return { title, action: title, reason: "Lý do hủy ca",
      description: `Hủy ${when} của ${who}?` + (warn ? " Ca này đã có khách và chỉ có một người được duyệt." : "") };
  }
  let description = "Rút yêu cầu " + when + "?";
  const shift = allShifts.value.find(s => s.maCa === reg.maCa);
  if (!shiftsError.value && shift) {
    const mine = (visible.value ?? []).filter(r => r.maDangKy !== reg.maDangKy);
    const { kind } = staffCell({ ...cellInput(mine), ngay: reg.ngay, shift });
    if (!["REGISTER", "DUTY"].includes(kind)) {
      description += " Ca này hiện không mở đăng ký. Nếu rút, bạn chỉ có thể đăng ký lại khi ca được mở lại.";
    }
  }
  return { title: "Rút yêu cầu ca", action: "Xác nhận rút ca", reason: "Lý do rút ca", description };
});

function confirmAction(reason) {
  if (uncertain.value) return retryCommand();
  const { kind, reg } = confirmTarget.value;
  if (kind === "reject") return decide(reg, "REJECT", reason);
  if (kind === "cancel" && !canManage.value) return;
  return runCommand({
    fields: { maDangKy: reg.maDangKy, lyDo: reason || undefined },
    send: scheduleService.cancelShiftRegistration,
    apply: () => removeReg(reg.maDangKy), dismiss: kind === "cancel",
    success: kind === "withdraw" ? "Đã rút yêu cầu ca." : "Đã hủy ca làm việc.",
  });
}

function approve(reg) {
  if (!allShifts.value.find(s => s.maCa === reg.maCa)?.inactive) return decide(reg, "APPROVE");
}

function decide(reg, quyetDinh, lyDo) {
  if (!canManage.value) return;
  const index = queue.value.findIndex(r => r.maDangKy === reg.maDangKy);
  const next = queue.value[index + 1] ?? queue.value[index - 1];
  const inactive = next && allShifts.value.find(s => s.maCa === next.maCa)?.inactive;
  const verb = quyetDinh === "APPROVE" ? "Đã duyệt" : "Đã từ chối";
  return runCommand({
    fields: { maDangKy: reg.maDangKy, quyetDinh, ...(lyDo ? { lyDo } : {}) },
    send: scheduleService.decideShiftRegistration, apply: upsertReg,
    focusId: next ? (inactive ? "reject-" : "approve-") + next.maDangKy : "pane-title",
    dismiss: pane.value?.kind === "detail",
    success: `${verb} ${shiftLabel(reg)} ${shortDate(reg.ngay)} của ${reg.tenNhanVien || "Nhân viên"}`,
  });
}

function moveShift(fields) {
  if (!canManage.value || fields.maDangKy !== detail.value?.maDangKy) return;
  const { tenNhanVien } = detail.value;
  return runCommand({
    fields, send: scheduleService.transferShiftRegistration, dismiss: true, success: "Đã chuyển ca.",
    apply(row) {
      removeReg(fields.maDangKy);
      upsertReg({ ...row, tenNhanVien });
    },
  });
}

function createWindow(fields) {
  if (!canManage.value) return;
  return runCommand({
    fields, send: scheduleService.createShiftWindow, refreshWindows: true, dismiss: true,
    apply: row => { windows.value.push(row); }, success: "Đã mở đợt đăng ký.",
  });
}

// Separate getters: one getter returning an array would fire on every 30-second session check.
watch([() => props.admin, () => auth.user?.maNhanVien, () => auth.user?.vaiTro, () => auth.user?.quyen?.join(","), canView],
  startCalendar, { flush: "sync" });

onMounted(() => {
  timer = setInterval(tick, 60000);
  media?.addEventListener("change", resize);
  document.addEventListener("keydown", handleEscape);
  startCalendar();
});
onUnmounted(() => {
  clearInterval(timer);
  media?.removeEventListener("change", resize);
  document.removeEventListener("keydown", handleEscape);
  resetAll();
});
</script>

<style scoped>
.schedule button { min-height: 44px; min-width: 44px; transition: background-color 180ms, color 180ms; }
.schedule button[aria-pressed=true] { background: #fff7ed; border-color: theme('colors.primary.500'); color: #9a3412; box-shadow: 0 1px 4px #78350f20; }
.schedule button:enabled:hover { background: #fff7ed; color: #9a3412; }
.schedule button:focus-visible { outline: 2px solid #9a3412; outline-offset: 2px; }
.schedule [role=alert] { color: #9f1239; }
.schedule nav button { padding-inline: 10px; }
@media (prefers-reduced-motion: reduce) { .schedule button, .stale { transition: none; } }
.schedule { overflow-wrap: anywhere; }
.schedule .btn { white-space: normal; }
.roster-layout { display: flex; align-items: flex-start; gap: 16px; }
.roster-layout > div:first-child { flex: 1; }
.sidebar { width: min(36%, 380px); flex: none; position: sticky; top: 1rem; max-height: 84dvh; overflow: auto; background: white; border: 1px solid #e7e5e4; border-radius: 16px; }
.schedule-pane { padding: 16px; overflow-wrap: anywhere; color: #1e293b; }
.schedule-pane > div:first-child { margin-bottom: 12px; }
.schedule-pane :deep(button), .schedule-pane :deep(summary) { min-height: 44px; }
.schedule-pane :deep(button:focus-visible), .schedule-pane h3:focus { outline: 2px solid #9a3412; outline-offset: 2px; }
.stale { opacity: .55; transition: opacity 180ms; }
@media (max-width: 900px) {
  .sidebar { position: fixed; inset: 0; z-index: 900; width: 100%; max-height: 100dvh; border-radius: 0; }
}
.schedule .btn-primary:enabled:hover, .schedule-pane :deep(.btn-primary:enabled:hover) { background: theme('colors.primary.600'); color: white; }
:global(.schedule-confirm .p-dialog-close-button) { min-height: 44px; min-width: 44px; }
:global(.schedule-confirm .btn-primary) { background: #be123c !important; }
@media (prefers-reduced-motion: reduce) {
  .schedule-pane :deep(button), .schedule :deep(button) { transition: none; transform: none; }
}
</style>
