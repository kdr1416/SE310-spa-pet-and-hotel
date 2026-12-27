<template>
  <div class="space-y-5" :aria-busy="loading || busy">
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
        <!-- Chuyển chế độ Tuần / Tháng cho Staff (R4.1) -->
        <div
          v-if="!admin"
          role="group"
          aria-label="Chế độ xem lịch"
          class="inline-flex rounded-xl border border-stone-200 bg-stone-100 p-0.5"
        >
          <button
            type="button"
            data-testid="calendar-view-week"
            class="min-h-11 rounded-lg px-3 py-1.5 text-xs font-bold transition-colors"
            :class="calendarView === 'week' ? 'bg-white text-slate-900 shadow-2xs' : 'text-stone-600 hover:text-slate-900'"
            :aria-pressed="calendarView === 'week'"
            @click="switchCalendarView('week')"
          >
            Tuần
          </button>
          <button
            type="button"
            data-testid="calendar-view-month"
            class="min-h-11 rounded-lg px-3 py-1.5 text-xs font-bold transition-colors"
            :class="calendarView === 'month' ? 'bg-white text-slate-900 shadow-2xs' : 'text-stone-600 hover:text-slate-900'"
            :aria-pressed="calendarView === 'month'"
            @click="switchCalendarView('month')"
          >
            Tháng
          </button>
        </div>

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

    <!-- Thẻ Ca sắp tới cho Staff (R4.1, AC4.3) -->
    <UpcomingShiftsCard
      v-if="!admin"
      :registrations="items"
      :shifts="shiftRows"
    />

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

          <!-- Chế độ Lịch Tháng (R4.1) -->
          <div v-if="!admin && calendarView === 'month'" data-testid="staff-month-grid" class="grid grid-cols-7 gap-1.5 text-xs">
            <div
              v-for="dow in ['T2', 'T3', 'T4', 'T5', 'T6', 'T7', 'CN']"
              :key="dow"
              class="rounded bg-stone-100 py-1.5 text-center font-bold text-stone-600"
            >
              {{ dow }}
            </div>
            <div
              v-for="(cell, idx) in monthCells"
              :key="idx"
              class="min-h-[96px] rounded-xl border p-1.5 transition-colors"
              :class="
                !cell.date
                  ? 'border-transparent bg-stone-50/40'
                  : cell.date === selectedCell.ngay
                    ? 'border-orange-500 bg-orange-50/50'
                    : 'border-stone-200 bg-white'
              "
            >
              <template v-if="cell.date">
                <div class="mb-1 flex items-center justify-between text-[11px] font-bold tabular-nums">
                  <span :class="cell.date === today ? 'rounded bg-orange-600 px-1.5 text-white' : 'text-slate-700'">
                    {{ cell.dayNum }}
                  </span>
                </div>
                <div class="space-y-1">
                  <button
                    v-for="reg in dayRegistrations(cell.date)"
                    :key="reg.maDangKy"
                    type="button"
                    class="w-full rounded border px-1.5 py-1 text-left text-[11px]"
                    :class="
                      reg.trangThai === 'APPROVED'
                        ? 'border-emerald-200 bg-emerald-50 text-emerald-950'
                        : reg.trangThai === 'REJECTED'
                          ? 'border-rose-200 bg-rose-50 text-rose-950'
                          : 'border-amber-200 bg-amber-50 text-amber-950'
                    "
                    @click="selectCell(cell.date, reg.maCa)"
                  >
                    <div class="font-bold truncate">{{ shiftLabel(reg.maCa) }}</div>
                    <div class="text-[10px] text-stone-600">
                      {{ formatEnumLabel("ShiftRegistrationState", reg.trangThai) }}<template v-if="reg.trangThai !== 'REJECTED'"> · {{ reg.soPetDuocGan ?? 0 }} pet</template>
                    </div>
                  </button>
                </div>
              </template>
            </div>
          </div>

          <!-- Chế độ Lịch Tuần (mặc định) -->
          <div v-else class="overflow-x-auto" data-testid="staff-week-grid">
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

        <!-- Staff Inspector -->
        <template v-else-if="!admin && auth.can('SCHEDULE_REGISTER')">
          <div data-testid="shift-register-section" class="space-y-3">
            <article
              v-if="selectedCellItems[0]?.trangThai === 'REJECTED'"
              class="rounded-lg border border-rose-200 bg-rose-50/60 p-3 space-y-2 text-xs"
            >
              <div class="flex items-center justify-between gap-2">
                <strong class="text-slate-900">Yêu cầu đã bị từ chối</strong>
                <StatusBadge domain="ShiftRegistrationState" value="REJECTED" />
              </div>
              <p class="text-stone-600">Admin đã từ chối yêu cầu này nên bạn không thể đăng ký lại ca này. Hãy chọn ca khác hoặc liên hệ Admin.</p>
            </article>
            <article
              v-else-if="selectedCellItems.length"
              class="rounded-lg border p-3 space-y-2 text-xs"
              :class="selectedCellItems[0].trangThai === 'APPROVED' ? 'border-emerald-200 bg-emerald-50/60' : 'border-amber-200 bg-amber-50/60'"
            >
              <div class="flex items-center justify-between gap-2">
                <strong class="text-slate-900">
                  {{ selectedCellItems[0].trangThai === "APPROVED" ? "Ca đã được Admin chốt" : "Yêu cầu đang chờ duyệt" }}
                </strong>
                <StatusBadge domain="ShiftRegistrationState" :value="selectedCellItems[0].trangThai" />
              </div>
              <p class="text-stone-600">Thú cưng được gán: <strong>{{ selectedCellItems[0].soPetDuocGan ?? 0 }}</strong> bé</p>
              <p v-if="selectedCellItems[0].lyDoDieuChuyen" class="text-stone-500">Điều chuyển: {{ selectedCellItems[0].lyDoDieuChuyen }}</p>
              <p v-if="selectedCellItems[0].trangThai === 'APPROVED'" class="text-stone-500">Ca đã chốt không thể tự hủy.</p>
              <button
                v-else-if="selectedCellItems[0].trangThai === 'PENDING' && selectedCellItems[0].maNhanVien === auth.user.maNhanVien"
                type="button"
                class="btn-danger !py-1 !px-2.5 text-xs"
                :data-testid="`cancel-shift-${selectedCellItems[0].maDangKy}`"
                :disabled="busy"
                @click="openWithdrawal(selectedCellItems[0])"
              >
                Rút yêu cầu ca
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
import { computed, onMounted, ref } from "vue";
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
const registerCmd = useSpaCommand();
const decideCmd = useSpaCommand();
const transferCmd = useSpaCommand();
const cancelCmd = useSpaCommand();

const { busy: windowBusy, uncertain: windowUncertain } = windowCmd;
const { busy: registerBusy, uncertain: registerUncertain } = registerCmd;
const { busy: decideBusy } = decideCmd;
const { busy: transferBusy, uncertain: transferUncertain } = transferCmd;
const { busy: cancelBusy, uncertain: cancelUncertain } = cancelCmd;
const busy = computed(() => windowBusy.value || registerBusy.value || decideBusy.value || transferBusy.value || cancelBusy.value);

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

const monthCells = computed(() => {
  const year = Number(boardRange.value.tuNgay.slice(0, 4));
  const month = Number(boardRange.value.tuNgay.slice(5, 7));
  const firstDay = new Date(Date.UTC(year, month - 1, 1));
  const lastDayNum = new Date(Date.UTC(year, month, 0)).getUTCDate();
  const mondayBasedOffset = (firstDay.getUTCDay() + 6) % 7;
  const cells = [];
  for (let i = 0; i < mondayBasedOffset; i++) {
    cells.push({ date: null, dayNum: null });
  }
  for (let d = 1; d <= lastDayNum; d++) {
    const iso = `${year}-${String(month).padStart(2, "0")}-${String(d).padStart(2, "0")}`;
    cells.push({ date: iso, dayNum: d });
  }
  return cells;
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

function dayRegistrations(day) {
  return items.value
    .filter((i) => i.ngay === day)
    .sort((a, b) => a.maCa - b.maCa);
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

async function switchCalendarView(mode) {
  calendarView.value = mode;
  selectedWindowId.value = null;
  if (mode === "month") {
    const year = Number(boardRange.value.tuNgay.slice(0, 4));
    const month = Number(boardRange.value.tuNgay.slice(5, 7));
    const lastDayNum = new Date(Date.UTC(year, month, 0)).getUTCDate();
    boardRange.value = {
      tuNgay: `${year}-${String(month).padStart(2, "0")}-01`,
      denNgay: `${year}-${String(month).padStart(2, "0")}-${String(lastDayNum).padStart(2, "0")}`,
    };
  } else {
    const wk = weekDays();
    boardRange.value = { tuNgay: wk[0], denNgay: wk[6] };
  }
  await loadSchedule();
}

async function shiftPeriod(direction) {
  selectedWindowId.value = null;
  if (!props.admin && calendarView.value === "month") {
    const year = Number(boardRange.value.tuNgay.slice(0, 4));
    const month = Number(boardRange.value.tuNgay.slice(5, 7)) - 1 + direction;
    const targetStart = new Date(Date.UTC(year, month, 1));
    const targetEnd = new Date(Date.UTC(year, month + 1, 0));
    boardRange.value = {
      tuNgay: targetStart.toISOString().slice(0, 10),
      denNgay: targetEnd.toISOString().slice(0, 10),
    };
  } else {
    const delta = direction * 7;
    boardRange.value = {
      tuNgay: addDays(boardRange.value.tuNgay, delta),
      denNgay: addDays(boardRange.value.denNgay, delta),
    };
  }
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
  await loadWindows();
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

async function registerSelectedCell() {
  if (busy.value) return;
  error.value = "";
  message.value = "";
  try {
    await registerCmd.run(
      { ngay: selectedCell.value.ngay, maCa: Number(selectedCell.value.maCa) },
      scheduleService.registerShift,
    );
    message.value = "Đã gửi yêu cầu đăng ký ca.";
    await loadSchedule();
  } catch (e) {
    error.value = e.message || "Không thể đăng ký ca.";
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

onMounted(async () => {
  await loadShiftMetadata();
  await loadWindows();
  await loadSchedule();
});
</script>
