<template>
  <section v-if="!admin" class="staff-calendar min-w-0 space-y-4 text-sm text-slate-800">
    <p v-if="!canView" role="alert">Tài khoản chưa được cấp quyền xem lịch</p>
    <template v-else>
      <header class="flex flex-wrap items-center justify-between gap-3">
        <h2 class="font-heading text-lg font-extrabold text-slate-900">Lịch làm việc của bạn</h2>
        <div role="group" aria-label="Kiểu xem" class="flex rounded-xl bg-stone-100 p-1">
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
        <UpcomingShiftsCard :regs="upcoming" :shifts="allShifts" :clock="clock"
          :failed="upcomingError || shiftsError" @retry="retryUpcoming" />
        <div v-if="windowsError" role="alert">
          Chưa tải được đợt đăng ký
          <button type="button" class="btn" @click="loadWindows">Tải lại</button>
        </div>
        <div v-else data-testid="window-lines" class="flex items-start gap-3 rounded-xl border border-sky-200 bg-sky-50 px-4 py-3 text-sky-900">
          <CalendarDays :size="18" aria-hidden="true" class="shrink-0" />
          <div><p v-for="(line, i) in windowLines(windows, clock.ms)" :key="i">{{ line }}</p></div>
        </div>
        <nav class="flex flex-wrap items-center gap-2" aria-label="Chuyển ngày">
          <button type="button" class="btn" data-testid="nav-prev-period" aria-label="Kỳ trước"
            :disabled="locked" @click="movePeriod(-1)"><ChevronLeft :size="18" /></button>
          <strong class="tabular-nums">{{ periodLabel }}</strong>
          <button type="button" class="btn" data-testid="nav-next-period" aria-label="Kỳ sau"
            :disabled="locked" @click="movePeriod(1)"><ChevronRight :size="18" /></button>
          <button type="button" class="btn" data-testid="nav-today" :disabled="locked"
            @click="showPeriod(clock.today)">Hôm nay</button>
        </nav>
        <div v-if="shiftsError" role="alert">
          Chưa tải được giờ ca
          <button type="button" data-testid="shifts-retry" class="btn" @click="loadShifts">Tải lại</button>
        </div>
        <div v-if="visibleError" role="alert">
          Chưa tải được lịch làm việc
          <button type="button" data-testid="visible-retry" class="btn" @click="loadVisible">Tải lại</button>
        </div>
        <p v-if="holidaysUnknown" role="alert">Chưa kiểm tra được ngày nghỉ</p>
        <div v-if="commandError && !withdrawTarget" role="alert">
          {{ commandError }}
          <button v-if="uncertain" type="button" class="btn" data-testid="command-retry"
            :disabled="sending" @click="retryCommand">Thử lại</button>
        </div>
        <p v-if="message" role="status" class="font-medium text-emerald-900">{{ message }}</p>
        <StaffShiftGrid v-if="visible !== null" :days="days" :mode="calendarView"
          :shifts="allShifts" :cells="cells" :regs="visible" :today="clock.today"
          :locked="locked" :sending-key="sending ? sendingKey : ''"
          @register="registerShift" @withdraw="openStaffWithdrawal" @explain="explainRejection"
          @open-day="showPeriod($event, 'week')" />
        <p v-else-if="!visibleError" role="status">Đang tải lịch…</p>
        <ConfirmReasonDialog v-if="withdrawTarget" :visible="true" title="Rút yêu cầu ca"
          :description="withdrawDescription" reason-label="Lý do rút ca" :reason-required="false"
          cancel-label="Quay lại" :confirm-label="uncertain ? 'Thử lại' : 'Xác nhận rút ca'"
          :busy="sending" :uncertain="uncertain" :error="commandError"
          @cancel="closeWithdrawal" @confirm="confirmWithdrawal" />
      </template>
    </template>
  </section>
  <div v-else class="space-y-5" :aria-busy="loading || busy">
    <div class="flex flex-wrap items-end justify-between gap-3">
      <div>
        <h2 class="font-heading text-lg font-extrabold tracking-tight text-slate-900">
          {{ admin ? "Lịch làm việc nhân viên" : "Lịch làm việc của bạn" }}
        </h2>
        <p class="muted text-sm">
          {{ admin
            ? "Chọn đợt đăng ký hoặc khung ngày roster để duyệt, điều chuyển hoặc theo dõi ca thiếu người."
            : "Xem ca sắp tới, chuyển đổi lịch tuần/tháng và bấm vào từng ô Ngày × Ca để đăng ký ca." }}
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

    <ErrorState v-if="error" :message="error" :retryable="true" @retry="reloadAll" />
    <p
      v-if="message"
      role="status"
      class="rounded-lg border border-emerald-200 bg-emerald-50 px-3.5 py-2.5 text-sm text-emerald-900"
    >
      {{ message }}
    </p>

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

    <!-- Admin: Bảng Roster nhân viên × ngày (R4.2, AC4.4, AC4.5) -->
    <AdminRosterMatrix
      v-if="admin && auth.can('SCHEDULE_APPROVE')"
      :days="rosterDays"
      :shifts="shiftRows"
      :registrations="items"
      :open-slots="openSlots"
      :span-days="rosterSpanDays"
      :busy="busy"
      :today-iso="today"
      @change-span="changeRosterSpan"
      @quick-approve="decide($event, 'APPROVE')"
      @quick-reject="openRejectDialog"
    />

    <!-- Master-Detail Board (Tuần / Tháng) -->
    <div class="grid items-start gap-4 lg:grid-cols-[1fr_320px]">
      <div class="space-y-4 min-w-0">
        <section class="panel space-y-3">
          <div class="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h3 class="text-sm font-semibold tabular-nums">
                {{ calendarView === "month"
                  ? `Tháng ${boardRange.tuNgay.slice(5, 7)}/${boardRange.tuNgay.slice(0, 4)}`
                  : `Tuần ${fmtShort(boardRange.tuNgay)} – ${fmtShort(boardRange.denNgay)}` }}
              </h3>
              <p class="muted text-xs">
                {{ isSelectedWindowClosed
                  ? (admin ? "Đợt đã đóng — chỉ hiển thị các ca đã chốt." : "Đợt đã đóng. Bạn vẫn có thể rút ca đang chờ duyệt.")
                  : "Bấm vào một ô Ngày × Ca để thao tác ở khung chi tiết bên phải." }}
              </p>
            </div>

            <div class="flex flex-wrap items-center gap-2 text-xs text-stone-600">
              <!-- Điều hướng kỳ trước / sau bằng bàn phím (Tab + Enter - AC4.5) -->
              <div class="inline-flex items-center gap-1">
                <button
                  type="button"
                  data-testid="nav-prev-period"
                  class="btn !py-1 !px-2.5 text-xs"
                  :disabled="loading"
                  @click="shiftPeriod(-1)"
                >
                  ← Kỳ trước
                </button>
                <button
                  type="button"
                  data-testid="nav-next-period"
                  class="btn !py-1 !px-2.5 text-xs"
                  :disabled="loading"
                  @click="shiftPeriod(1)"
                >
                  Kỳ sau →
                </button>
              </div>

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

          <div class="overflow-x-auto" data-testid="staff-week-grid">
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
                    <div class="text-[11px] text-stone-500 tabular-nums">
                      {{ shift.gioBatDau?.slice(0, 5) }}–{{ shift.gioKetThuc?.slice(0, 5) }}
                    </div>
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
                      class="mb-1 space-y-0.5 rounded border px-1.5 py-1 text-[11px]"
                      :class="item.trangThai === 'APPROVED'
                        ? 'border-emerald-200 bg-emerald-50/60 text-emerald-950'
                        : item.trangThai === 'REJECTED'
                          ? 'border-rose-200 bg-rose-50/70 text-rose-950'
                          : 'border-amber-200 bg-amber-50/70 text-amber-950'"
                    >
                      <div class="flex items-center justify-between gap-1 font-semibold">
                        <span class="truncate">
                          {{ admin ? employeeLabel(item) : formatEnumLabel("ShiftRegistrationState", item.trangThai) }}
                        </span>
                      </div>
                      <div v-if="item.trangThai !== 'REJECTED'" class="text-[10px] text-stone-600 tabular-nums">
                        Gán: <strong>{{ item.soPetDuocGan ?? 0 }}</strong> pet
                      </div>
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
              <StatusBadge domain="ShiftRegistrationState" value="REJECTED" />
            </div>
          </div>
          <p v-else class="mt-2 text-xs text-stone-500">Không có yêu cầu bị từ chối trong khoảng này.</p>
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
            class="rounded-lg border p-3 space-y-2 text-xs"
            :class="item.trangThai === 'APPROVED' ? 'border-emerald-200 bg-emerald-50/60' : 'border-amber-200 bg-amber-50/60'"
          >
            <div class="flex items-center justify-between gap-2">
              <strong class="text-slate-900">{{ employeeLabel(item) }}</strong>
              <StatusBadge domain="ShiftRegistrationState" :value="item.trangThai" />
            </div>
            <p class="text-stone-600">Thú cưng được gán: <strong>{{ item.soPetDuocGan ?? 0 }}</strong> bé</p>
            <p v-if="item.lyDoDieuChuyen" class="text-stone-500">Điều chuyển: {{ item.lyDoDieuChuyen }}</p>
            <div v-if="!isSelectedWindowClosed" class="flex flex-wrap gap-1.5 pt-1">
              <template v-if="item.trangThai === 'PENDING'">
                <button type="button" class="btn-primary !py-1 !px-2.5 text-xs" :data-testid="`approve-${item.maDangKy}`" :disabled="busy" @click="decide(item, 'APPROVE')">Duyệt</button>
                <button type="button" class="btn-danger !py-1 !px-2.5 text-xs" :data-testid="`reject-${item.maDangKy}`" :disabled="busy" @click="openRejectDialog(item)">Từ chối</button>
              </template>
              <template v-else-if="item.trangThai === 'APPROVED'">
                <button type="button" class="btn !py-1 !px-2.5 text-xs" :data-testid="`open-transfer-${item.maDangKy}`" :disabled="busy" @click="openTransfer(item)">Điều chuyển</button>
                <button type="button" class="btn-danger !py-1 !px-2.5 text-xs" :data-testid="`cancel-shift-${item.maDangKy}`" :disabled="busy" @click="openWithdrawal(item)">Hủy ca</button>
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

      </aside>
    </div>

    <ConfirmReasonDialog
      v-if="withdrawTarget"
      :visible="true"
      :title="admin ? 'Hủy ca này' : 'Rút yêu cầu ca'"
      :description="admin
        ? `Hủy ${shiftLabel(withdrawTarget.maCa)} ngày ${fmtShort(withdrawTarget.ngay)} của ${employeeLabel(withdrawTarget)}?`
        : `Rút yêu cầu ${shiftLabel(withdrawTarget.maCa)} ngày ${fmtShort(withdrawTarget.ngay)}?`"
      :reason-label="admin ? 'Lý do hủy ca' : 'Lý do rút ca'"
      cancel-label="Quay lại"
      :reason-required="false"
      :confirm-label="cancelUncertain ? 'Thử lại' : admin ? 'Hủy ca này' : 'Xác nhận rút ca'"
      :busy="busy"
      :uncertain="cancelUncertain"
      :error="error"
      @cancel="withdrawTarget = null"
      @confirm="cancelRegistration(withdrawTarget, $event)"
    />
    <!-- Dialog xác nhận từ chối ca bắt buộc nhập lý do (R4.2, R6.4) -->
    <ConfirmReasonDialog
      v-model:visible="rejectDialogOpen"
      title="Từ chối yêu cầu đăng ký ca"
      :description="rejectTarget ? `Từ chối đăng ký của ${employeeLabel(rejectTarget)} (${weekdayShort(rejectTarget.ngay)} · ${shiftLabel(rejectTarget.maCa)}).` : ''"
      reason-label="Lý do từ chối"
      cancel-label="Quay lại"
      confirm-label="Xác nhận từ chối"
      :busy="busy"
      @confirm="confirmReject"
    />
  </div>
</template>

<script setup>
import { computed, onMounted, onUnmounted, ref, nextTick, watch } from "vue";
import { CalendarDays, ChevronLeft, ChevronRight } from "lucide-vue-next";
import StaffShiftGrid from "@/components/schedule/StaffShiftGrid.vue";
import { hasExplicitGrant } from "@/utils/permissions";
import { shortDate } from "@/utils/dates";
import {
  clockAt, dayText, defaultStaffWeek, shiftText, staffCell, windowLines,
  windowState as registrationState, withLeftoverShifts,
} from "@/utils/workSchedule";
import { useAuthStore } from "@/stores/auth";
import { scheduleService } from "@/services/api/scheduleService";
import { catalogService } from "@/services/api/catalogService";
import { adminConfigService } from "@/services/api/adminConfigService";
import { useSpaCommand } from "@/composables/useSpaCommand";
import { addDays, localDate, weekDays } from "@/utils/dates";
import { formatDateTime, formatEnumLabel } from "@/utils/formatters";
import AdminRosterMatrix from "@/components/schedule/AdminRosterMatrix.vue";
import UpcomingShiftsCard from "@/components/schedule/UpcomingShiftsCard.vue";
import ConfirmReasonDialog from "@/components/shared/ConfirmReasonDialog.vue";
import ErrorState from "@/components/shared/ErrorState.vue";
import StatusBadge from "@/components/shared/StatusBadge.vue";

const props = defineProps({ admin: Boolean });
const auth = useAuthStore();

const windowCmd = useSpaCommand();
const decideCmd = useSpaCommand();
const transferCmd = useSpaCommand();
const cancelCmd = useSpaCommand();

const { busy: windowBusy, uncertain: windowUncertain } = windowCmd;
const { busy: decideBusy } = decideCmd;
const { busy: transferBusy, uncertain: transferUncertain } = transferCmd;
const { busy: cancelBusy, uncertain: cancelUncertain } = cancelCmd;
const busy = computed(() => windowBusy.value || decideBusy.value || transferBusy.value || cancelBusy.value);

const today = localDate();
const currentWeek = weekDays();
const nextMonday = addDays(currentWeek[0], 7);

const loading = ref(false);
const error = ref("");
const message = ref("");
const showWindowForm = ref(false);
const calendarView = ref("week");
const rosterSpanDays = ref(7);

const windows = ref([]);
const selectedWindowId = ref(null);
const items = ref([]);
const openSlots = ref([]);
let closedToday = [];
let scheduleLoad = 0;
const filterEmployeeId = ref("");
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
const transferTarget = ref(null);
const transferForm = ref({ ngay: "", maCa: 1, lyDo: "" });

const rejectDialogOpen = ref(false);
const rejectTarget = ref(null);
const withdrawTarget = ref(null);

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

const rosterDays = computed(() => {
  const days = [];
  let cursor = boardRange.value.tuNgay;
  while (days.length < rosterSpanDays.value) {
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
      (!props.admin || (isSelectedWindowClosed.value ? i.trangThai === "APPROVED" : i.trangThai !== "REJECTED")),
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
  return item.tenNhanVien || "Nhân viên";
}

function shiftLabel(maCa) {
  return shiftRows.value.find((s) => s.maCa === maCa)?.tenCa ?? "Ca làm việc";
}

function shiftHours(maCa) {
  const s = shiftRows.value.find((x) => x.maCa === maCa);
  return s ? `${s.gioBatDau?.slice(0, 5)}–${s.gioKetThuc?.slice(0, 5)}` : "";
}

function selectCell(ngay, maCa) {
  selectedCell.value = { ngay, maCa };
  transferTarget.value = null;
}

async function shiftPeriod(direction) {
  selectedWindowId.value = null;
  const delta = direction * 7;
  boardRange.value = {
    tuNgay: addDays(boardRange.value.tuNgay, delta),
    denNgay: addDays(boardRange.value.denNgay, delta),
  };
  selectedCell.value = { ngay: boardRange.value.tuNgay, maCa: shiftRows.value[0]?.maCa ?? 1 };
  await loadSchedule();
}

async function changeRosterSpan(days) {
  rosterSpanDays.value = days;
  boardRange.value = {
    tuNgay: boardRange.value.tuNgay,
    denNgay: addDays(boardRange.value.tuNgay, days - 1),
  };
  await loadSchedule();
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
      closedToday = res.data.ca.filter((c) => c.moNhanKhach === false).map((c) => ({
        ngay: res.data.ngay ?? today,
        maCa: c.maCa,
        moNhanKhach: false,
      }));
    }
  } catch {
    // Keep default shift labels if booking-options is unavailable.
  }
}

async function loadAdminWindows() {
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

async function loadRosterSlots(query) {
  if (!props.admin || !auth.isAdmin || !auth.can("SCHEDULE_APPROVE")) return [];
  // A filtered roster cannot establish that nobody is assigned.
  if (query.maNhanVien || !auth.user.quyen?.includes("SYSTEM_CONFIG")) return closedToday;
  try {
    const res = await adminConfigService.getSlots({
      tuNgay: query.tuNgay,
      denNgay: addDays(query.tuNgay, rosterSpanDays.value - 1),
    });
    if (!res.success || !Array.isArray(res.data)) return [];
    return res.data.filter((slot) => slot.moNhanKhach === false ||
      (Number.isInteger(slot.slotDaDat) && Number.isInteger(slot.phutDaGiu)));
  } catch {
    return [];
  }
}

async function loadSchedule() {
  const load = ++scheduleLoad;
  openSlots.value = [];
  loading.value = true;
  error.value = "";
  try {
    const queryDenNgay =
      props.admin && auth.can("SCHEDULE_APPROVE")
        ? addDays(boardRange.value.tuNgay, rosterSpanDays.value - 1) > boardRange.value.denNgay
          ? addDays(boardRange.value.tuNgay, rosterSpanDays.value - 1)
          : boardRange.value.denNgay
        : boardRange.value.denNgay;

    const query = { tuNgay: boardRange.value.tuNgay, denNgay: queryDenNgay };
    if (props.admin && auth.isAdmin && Number.isInteger(filterEmployeeId.value) && filterEmployeeId.value > 0) {
      query.maNhanVien = filterEmployeeId.value;
    }
    const [res, slots] = await Promise.all([scheduleService.getWorkSchedule(query), loadRosterSlots(query)]);
    if (load !== scheduleLoad) return;
    if (!res.success) throw res;
    openSlots.value = slots;
    items.value = res.data ?? [];
    if (!boardDays.value.includes(selectedCell.value.ngay)) {
      selectedCell.value = {
        ngay: items.value[0]?.ngay ?? boardRange.value.tuNgay,
        maCa: items.value[0]?.maCa ?? shiftRows.value[0]?.maCa ?? 1,
      };
    }
  } catch (e) {
    if (load === scheduleLoad) error.value = e.message || "Không tải được lịch làm việc.";
  } finally {
    if (load === scheduleLoad) loading.value = false;
  }
}

async function reloadAll() {
  await loadAdminWindows();
  await loadSchedule();
}

function toVietnamIso(localDateTime) {
  return localDateTime.length === 16 ? `${localDateTime}:00+07:00` : localDateTime;
}

async function submitWindow() {
  if (busy.value) return;
  error.value = "";
  message.value = "";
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
  } catch (e) {
    error.value = e.message || "Không thể tạo đợt đăng ký ca.";
  }
}

function openRejectDialog(item) {
  rejectTarget.value = item;
  rejectDialogOpen.value = true;
}

async function confirmReject(reasonText) {
  if (!rejectTarget.value) return;
  const target = rejectTarget.value;
  rejectDialogOpen.value = false;
  rejectTarget.value = null;
  await decide(target, "REJECT", reasonText);
}

async function decide(item, quyetDinh, lyDo) {
  if (busy.value) return;
  error.value = "";
  message.value = "";
  try {
    await decideCmd.run({ maDangKy: item.maDangKy, quyetDinh, lyDo }, scheduleService.decideShiftRegistration);
    message.value = quyetDinh === "APPROVE" ? "Đã duyệt ca làm việc." : "Đã từ chối yêu cầu ca.";
    await loadSchedule();
  } catch (e) {
    error.value = e.message || "Không thể xử lý đăng ký ca.";
  }
}

function openWithdrawal(item) {
  error.value = "";
  message.value = "";
  withdrawTarget.value = item;
}

async function cancelRegistration(item, reason) {
  if (busy.value) return;
  const lyDo = reason || undefined;
  error.value = "";
  message.value = "";
  try {
    await cancelCmd.run({ maDangKy: item.maDangKy, lyDo }, scheduleService.cancelShiftRegistration);
    withdrawTarget.value = null;
    message.value = props.admin ? "Đã hủy ca làm việc. Nhân viên có thể yêu cầu lại." : "Đã hủy yêu cầu ca đang chờ.";
    await loadSchedule();
  } catch (e) {
    if (!cancelUncertain.value) {
      withdrawTarget.value = null;
      await loadSchedule();
    }
    error.value = e.message || "Không thể hủy đăng ký ca.";
  }
}

function openTransfer(item) {
  transferTarget.value = item;
  transferForm.value = { ngay: item.ngay, maCa: item.maCa, lyDo: "" };
}

async function submitTransfer() {
  if (!transferTarget.value || busy.value) return;
  error.value = "";
  message.value = "";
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
  } catch (e) {
    error.value = e.message || "Không thể điều chuyển ca.";
  }
}

const canView = computed(() => hasExplicitGrant(auth.user, "SCHEDULE_REGISTER"));
const canCare = computed(() => hasExplicitGrant(auth.user, "CARE_UPDATE"));
const clock = ref(clockAt());
const shifts = ref(null);
const shiftsError = ref(false);
const windowsError = ref(false);
const range = ref(null);
const visible = ref(null);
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
  for (let d = range.value.tuNgay; d <= range.value.denNgay; d = addDays(d, 1)) result.push(d);
  return result;
});

function cellInput(mine) {
  return { mine, shifts: allShifts.value, windows: windows.value, holidays: holidays.value,
    canCare: canCare.value, clock: clock.value };
}
const cells = computed(() => {
  if (calendarView.value === "month") return {};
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
  visibleLoad++;
  upcomingLoad++;
  windowsLoad++;
  shiftsLoad++;
  holidayLoad++;
  command.reset();
  pendingCommand = returnFocus = null;
  withdrawTarget.value = null;
  visible.value = shifts.value = range.value = null;
  upcoming.value = [];
  windows.value = [];
  holidays.value = new Set();
  holidaysUnknown.value = visibleError.value = upcomingError.value = false;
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
    const rows = await readSchedule(upcomingRange.value);
    if (id !== upcomingLoad) return;
    upcoming.value = rows;
    upcomingError.value = false;
  } catch {
    if (id === upcomingLoad) upcomingError.value = true;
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
  holidays.value = new Set(rows.filter(r => r.ngayNghi).map(r => r.ngay));
  holidaysUnknown.value = unknown;
}

async function loadVisible() {
  const id = ++visibleLoad;
  loadHolidays(range.value);
  try {
    const rows = await readSchedule(range.value);
    if (id !== visibleLoad) return;
    visible.value = rows;
    visibleError.value = false;
  } catch {
    if (id === visibleLoad) visibleError.value = true;
  }
}

function monthStart(date, delta = 0) {
  const [year, month] = date.split("-").map(Number);
  return new Date(Date.UTC(year, month - 1 + delta, 1)).toISOString().slice(0, 10);
}

function showPeriod(date, mode = calendarView.value) {
  if (locked.value) return;
  const tuNgay = mode === "month" ? monthStart(date) : weekDays(date)[0];
  const denNgay = mode === "month" ? addDays(monthStart(date, 1), -1) : addDays(tuNgay, 6);
  if (range.value?.tuNgay !== tuNgay || range.value?.denNgay !== denNgay) {
    visible.value = null;
    visibleError.value = holidaysUnknown.value = false;
    holidays.value = new Set();
    message.value = "";
  }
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
  loadUpcoming();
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
  for (const [list, period] of [[visible, range.value], [upcoming, upcomingRange.value]]) {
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
  const { fields, send, apply, success } = pendingCommand;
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
  if (withdrawTarget.value) closeWithdrawal();
  await Promise.all([loadVisible(), loadUpcoming()]);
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

function openStaffWithdrawal(reg) {
  if (locked.value || reg.maNhanVien !== auth.user?.maNhanVien) return;
  returnFocus = document.activeElement;
  commandError.value = message.value = "";
  withdrawTarget.value = reg;
}

const withdrawDescription = computed(() => {
  const reg = withdrawTarget.value;
  const shift = allShifts.value.find(s => s.maCa === reg.maCa);
  const question = `Rút yêu cầu ${shift ? shiftText(shift) : "ca"} ${dayText(reg.ngay)}?`;
  if (shiftsError.value || !shift) return question;
  const mine = visible.value.filter(r => r.maDangKy !== reg.maDangKy);
  const { kind } = staffCell({ ...cellInput(mine), ngay: reg.ngay, shift });
  return ["REGISTER", "DUTY"].includes(kind) ? question
    : question + " Ca này hiện không mở đăng ký. Nếu rút, bạn chỉ có thể đăng ký lại khi ca được mở lại.";
});

function closeWithdrawal() {
  withdrawTarget.value = null;
  const button = returnFocus;
  returnFocus = null;
  nextTick(() => button?.focus());
}

function confirmWithdrawal(reason) {
  if (uncertain.value) return retryCommand();
  const { maDangKy } = withdrawTarget.value;
  return runCommand({
    fields: { maDangKy, lyDo: reason || undefined }, send: scheduleService.cancelShiftRegistration,
    apply: () => removeReg(maDangKy), success: "Đã rút yêu cầu ca.",
  });
}

watch(() => [auth.user?.maNhanVien, auth.user?.vaiTro, auth.user?.quyen?.join(","), canView.value],
  () => { if (!props.admin) startStaff(); }, { flush: "sync" });

onUnmounted(() => {
  if (props.admin) return;
  clearInterval(timer);
  resetAll();
});

onMounted(async () => {
  if (!props.admin) {
    timer = setInterval(tick, 60000);
    return startStaff();
  }
  await loadShiftMetadata();
  await loadAdminWindows();
  await loadSchedule();
});
</script>

<style scoped>
.staff-calendar button { min-height: 44px; min-width: 44px; transition: background-color 180ms, color 180ms; }
.staff-calendar button[aria-pressed=true] { background: white; color: #9a3412; box-shadow: 0 1px 4px #78350f20; }
.staff-calendar button:enabled:hover { background: #fff7ed; color: #9a3412; }
.staff-calendar button:focus-visible { outline: 2px solid #9a3412; outline-offset: 2px; }
.staff-calendar [role=alert] { color: #9f1239; }
.staff-calendar nav button { padding-inline: 10px; }
@media (prefers-reduced-motion: reduce) { .staff-calendar button { transition: none; } }
</style>
