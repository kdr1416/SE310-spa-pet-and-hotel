<template>
  <div class="min-w-0 space-y-4">
    <!-- Lọc theo trạng thái (số đếm theo cả 7 ngày, không đổi theo ô tìm) -->
    <div
      class="flex flex-wrap gap-2"
      role="group"
      aria-label="Lọc theo trạng thái"
    >
      <button
        v-for="stateKey in CALENDAR_FILTERS"
        :key="stateKey"
        type="button"
        :data-testid="`state-${stateKey}`"
        :aria-pressed="filter === stateKey"
        class="inline-flex min-h-11 items-center gap-1.5 rounded-xl border px-3 py-2 text-sm font-semibold transition-colors duration-150"
        :class="
          filter === stateKey
            ? 'border-primary-500 bg-primary-50 text-primary-700'
            : 'border-app-border bg-app-surface text-stone-700 hover:border-primary-300 hover:bg-app-subtle'
        "
        @click="$emit('update:filter', stateKey)"
      >
        <span>{{ filterLabel(stateKey) }}</span>
        <span
          class="tabular-nums text-xs font-bold"
          :class="filter === stateKey ? 'text-primary-700' : 'text-stone-500'"
        >
          {{ stateCounts[stateKey] === null ? "–" : stateCounts[stateKey] }}
        </span>
      </button>
    </div>

    <!-- Thanh điều hướng 7 ngày + nút Tải lại -->
    <div class="flex flex-wrap items-center gap-2">
      <div class="flex items-center gap-1.5">
        <button
          type="button"
          data-testid="week-prev"
          aria-label="7 ngày trước"
          class="btn min-w-11 px-2.5"
          @click="$emit('move-week', -7)"
        >
          <ChevronLeft :size="18" aria-hidden="true" />
        </button>
        <button
          type="button"
          data-testid="week-next"
          aria-label="7 ngày sau"
          class="btn min-w-11 px-2.5"
          @click="$emit('move-week', 7)"
        >
          <ChevronRight :size="18" aria-hidden="true" />
        </button>
        <span class="px-1.5 text-sm font-bold tabular-nums text-slate-900">
          {{ shortDate(week[0]) }} – {{ shortDate(week[6]) }}
        </span>
      </div>

      <div class="ml-auto flex items-center gap-2">
        <button
          v-if="!week.includes(today)"
          type="button"
          data-testid="go-today"
          class="btn"
          @click="$emit('go-today')"
        >
          Hôm nay
        </button>
        <button
          type="button"
          data-testid="calendar-reload"
          class="btn"
          :disabled="loading"
          @click="$emit('reload')"
        >
          <RefreshCw :size="16" :class="{ 'animate-spin': loading }" aria-hidden="true" />
          <span>Tải lại</span>
        </button>
      </div>
    </div>

    <!-- Dải 7 ngày (ở chế độ Theo ngày) -->
    <div
      v-if="mode === 'day'"
      class="-mx-1 flex gap-2 overflow-x-auto px-1 pb-1 md:mx-0 md:grid md:grid-cols-7 md:overflow-visible md:px-0 md:pb-0"
      role="group"
      aria-label="Chọn ngày trong tuần"
    >
      <button
        v-for="date in week"
        :key="date"
        type="button"
        :data-testid="`day-${date}`"
        :aria-pressed="day === date"
        class="flex min-h-16 min-w-[84px] shrink-0 flex-col items-start justify-between rounded-xl border px-2 py-2 text-left transition-colors duration-150 md:min-w-0 lg:px-2.5"
        :class="
          day === date
            ? 'border-primary-500 bg-primary-50 text-primary-700 ring-1 ring-inset ring-primary-500'
            : date === today
              ? 'border-primary-200 bg-pastel-orange text-primary-900 hover:bg-primary-50'
              : 'border-app-border bg-app-surface text-stone-800 hover:border-primary-300 hover:bg-app-subtle'
        "
        @click="$emit('update:day', date)"
      >
        <span class="whitespace-nowrap text-[11px] font-bold leading-tight">
          {{ date === today ? "Hôm nay" : shortWeekday(date) }}
        </span>
        <span class="mt-0.5 whitespace-nowrap text-base font-extrabold leading-tight tabular-nums">
          {{ date.slice(8, 10) }}
        </span>
        <span
          class="mt-0.5 whitespace-nowrap text-xs font-semibold tabular-nums"
          :class="day === date ? 'text-primary-700' : 'text-stone-600'"
        >
          {{ dayCountLabel(date) }}
        </span>
        <span
          v-if="dayPendingCount(date) > 0"
          class="mt-0.5 whitespace-nowrap text-xs font-bold tabular-nums text-amber-800"
        >
          {{ dayPendingCount(date) }} chờ
        </span>
      </button>
    </div>

    <!-- Cảnh báo lỗi tải một phần -->
    <div
      v-if="failures.length > 0 && !allFailed"
      data-testid="calendar-missing"
      role="alert"
      class="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-amber-200 bg-pastel-amber px-4 py-3 text-sm font-semibold text-amber-900"
    >
      <span>Chưa tải được đơn {{ failedLabels }}. Số đơn đang thiếu.</span>
      <button type="button" class="btn min-h-11" :disabled="loading" @click="$emit('reload')">
        Tải lại
      </button>
    </div>

    <!-- Tất cả trạng thái đều lỗi -->
    <ErrorState
      v-if="allFailed"
      message="Không tải được lịch hẹn. Vui lòng thử tải lại."
      :retryable="true"
      retry-label="Tải lại"
      @retry="$emit('reload')"
    />

    <!-- Khung chờ khi chưa có đơn nào để hiện -->
    <LoadingState
      v-else-if="(loading && bookings.length === 0) || (stillLoading && nothingVisible)"
      message="Đang tải lịch booking…"
    />

    <!-- Không có đơn khớp khi đang lọc/tìm -->
    <div
      v-else-if="hasActiveFilter && nothingVisible"
      role="status"
      class="flex flex-col items-center gap-3 rounded-2xl border border-dashed border-app-border bg-app-subtle px-6 py-10 text-center"
    >
      <template v-if="mode === 'day' && otherMatchDay">
        <p class="text-sm font-semibold text-slate-700">
          Không có đơn khớp vào {{ dayText(day) }}
        </p>
        <button
          type="button"
          data-testid="calendar-jump"
          class="btn"
          @click="$emit('update:day', otherMatchDay.date)"
        >
          Xem {{ dayText(otherMatchDay.date) }}, có {{ otherMatchDay.count }} đơn khớp
        </button>
      </template>
      <template v-else>
        <p class="text-sm font-semibold text-slate-700">
          Không có đơn khớp trong 7 ngày này
        </p>
        <button
          type="button"
          data-testid="calendar-clear"
          class="btn"
          @click="$emit('clear')"
        >
          Bỏ lọc
        </button>
      </template>
    </div>

    <!-- Chế độ Theo ngày: các cột ca -->
    <div
      v-else-if="mode === 'day'"
      class="shift-grid grid gap-4"
      :style="{ '--shift-cols': Math.max(1, dayShiftGroups.length) }"
    >
      <section
        v-for="group in dayShiftGroups"
        :key="group.key"
        :data-testid="`shift-${group.key}`"
        class="flex min-w-0 flex-col gap-3 rounded-2xl border border-app-border bg-app-subtle p-3.5"
      >
        <header class="flex flex-wrap items-baseline justify-between gap-2 border-b border-app-border pb-2.5">
          <div class="min-w-0">
            <h3 class="text-base font-extrabold text-slate-900">{{ group.tenCa }}</h3>
            <p v-if="group.gioKetThuc" class="text-xs font-semibold tabular-nums text-stone-500">
              {{ formatTime(group.gioBatDau) }}–{{ formatTime(group.gioKetThuc) }}
            </p>
          </div>
          <span class="text-xs font-bold tabular-nums text-stone-600">
            {{ stillLoading ? "–" : `${group.bookings.length} đơn, ${shiftPetCount(group.bookings)} bé` }}
          </span>
        </header>

        <div v-if="group.bookings.length > 0" class="flex flex-col gap-2.5">
          <button
            v-for="item in group.bookings"
            :key="item.maDon"
            type="button"
            :data-testid="`open-${item.maDon}`"
            class="flex w-full min-w-0 flex-col gap-2 rounded-xl border p-3.5 text-left transition-colors duration-150"
            :class="cardClass(item)"
            @click="$emit('open', item)"
          >
            <div class="flex flex-wrap items-center justify-between gap-2">
              <StatusBadge domain="BookingState" :value="displayState(item)" />
              <span class="text-sm font-extrabold tabular-nums text-slate-900">
                {{ formatCurrency(item.tongTamTinh ?? item.tongTienTamTinh) }}
              </span>
            </div>

            <span class="block break-words text-sm font-bold text-slate-900">
              {{ customerName(item) }}
            </span>

            <ul v-if="item.thuCung?.length" class="space-y-1 text-xs leading-relaxed text-slate-700">
              <li v-for="pet in item.thuCung" :key="pet.maChiTietDon ?? pet.tenThuCung" class="break-words">
                <strong class="font-bold text-slate-900">{{ pet.tenThuCung }}</strong>,
                {{ petFacts(pet) }}<template v-if="petSummary(pet, item)">: {{ petSummary(pet, item) }}</template>
              </li>
            </ul>

            <CustomerRiskBadge v-if="item.canhBao" :warning="item.canhBao" :show-reason="false" />
          </button>
        </div>

        <p v-else class="py-6 text-center text-sm text-stone-500">
          {{ stillLoading ? "Đang tải…" : "Chưa có đơn" }}
        </p>
      </section>
    </div>

    <!-- Chế độ 7 ngày: bảng ca × ngày -->
    <div v-else class="table-wrap bg-app-surface">
      <table class="min-w-[760px]">
        <thead>
          <tr>
            <th scope="col" class="w-32">Ca</th>
            <th
              v-for="date in week"
              :key="date"
              scope="col"
              :class="date === today ? 'bg-primary-50 text-primary-700' : ''"
            >
              <span class="block text-xs font-bold">{{ date === today ? "Hôm nay" : shortWeekday(date) }}</span>
              <span class="tabular-nums text-xs font-semibold text-stone-500">{{ shortDate(date) }}</span>
            </th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="row in weekShiftRows" :key="row.key">
            <th scope="row" class="align-top">
              <span class="block font-bold text-slate-900">{{ row.tenCa }}</span>
              <span v-if="row.gioKetThuc" class="block text-xs font-medium tabular-nums text-stone-500">
                {{ formatTime(row.gioBatDau) }}–{{ formatTime(row.gioKetThuc) }}
              </span>
            </th>
            <td
              v-for="date in week"
              :key="date"
              class="min-w-[110px]"
              :class="date === today ? 'bg-primary-50/40' : ''"
            >
              <div class="flex flex-col gap-1.5">
                <button
                  v-for="item in cellBookings(row.bookings, date)"
                  :key="item.maDon"
                  type="button"
                  :data-testid="`open-${item.maDon}`"
                  class="flex min-h-11 w-full flex-col gap-0.5 rounded-lg border px-2.5 py-2 text-left text-xs transition-colors duration-150"
                  :class="cardClass(item)"
                  @click="$emit('open', item)"
                >
                  <span class="break-words font-bold text-slate-900">{{ customerName(item) }}</span>
                  <span class="tabular-nums text-stone-600">
                    {{ item.thuCung?.length ?? 0 }} bé · {{ formatEnumLabel("BookingState", displayState(item)) }}
                  </span>
                </button>
              </div>
            </td>
          </tr>
        </tbody>
      </table>
    </div>
  </div>
</template>

<script setup>
import { computed } from "vue";
import { ChevronLeft, ChevronRight, RefreshCw } from "lucide-vue-next";
import StatusBadge from "@/components/shared/StatusBadge.vue";
import ErrorState from "@/components/shared/ErrorState.vue";
import LoadingState from "@/components/shared/LoadingState.vue";
import CustomerRiskBadge from "@/components/booking/CustomerRiskBadge.vue";
import { formatCurrency, formatEnumLabel, formatTime } from "@/utils/formatters";
import { dateNumber, localDate, shortDate } from "@/utils/dates";
import {
  BOOKING_STATES,
  CALENDAR_FILTERS,
  countStates,
  dayText,
  displayState,
  groupByShift,
  isMissing,
  matchesFilter,
  matchesSearch,
  petFacts,
  weekDates,
} from "@/utils/bookingCalendar";

const SHORT_WEEKDAYS = ["CN", "T2", "T3", "T4", "T5", "T6", "T7"];

const props = defineProps({
  bookings: { type: Array, default: () => [] },
  failures: { type: Array, default: () => [] },
  unloaded: { type: Array, default: () => [] },
  shifts: { type: Array, default: () => [] },
  weekStart: { type: String, required: true },
  day: { type: String, required: true },
  today: { type: String, required: true },
  mode: { type: String, default: "day" },
  filter: { type: String, default: "ALL" },
  search: { type: String, default: "" },
  selectedId: { type: [Number, String], default: null },
  loading: { type: Boolean, default: false },
});

defineEmits(["update:day", "update:filter", "move-week", "go-today", "clear", "reload", "open"]);

const week = computed(() => weekDates(props.weekStart));
const missingStates = computed(() => [...props.failures, ...props.unloaded]);
const stillLoading = computed(() => isMissing(props.filter, props.unloaded));
const stateCounts = computed(() => countStates(props.bookings, missingStates.value));
const allFailed = computed(
  () => props.bookings.length === 0 && BOOKING_STATES.every((state) => props.failures.includes(state)),
);
const failedLabels = computed(() =>
  props.failures.map((state) => formatEnumLabel("BookingState", state)).join(", "),
);
const hasActiveFilter = computed(() => props.filter !== "ALL" || Boolean(props.search?.trim()));

const visibleWeekBookings = computed(() =>
  props.bookings.filter((item) => matchesFilter(item, props.filter) && matchesSearch(item, props.search)),
);
const dayBookings = computed(() => visibleWeekBookings.value.filter((item) => item.date === props.day));
const nothingVisible = computed(
  () => (props.mode === "day" ? dayBookings.value : visibleWeekBookings.value).length === 0,
);
const dayShiftGroups = computed(() => groupByShift(dayBookings.value, props.shifts));
const weekShiftRows = computed(() => groupByShift(visibleWeekBookings.value, props.shifts));

const otherMatchDay = computed(() => {
  for (const date of week.value) {
    if (date === props.day) continue;
    const count = visibleWeekBookings.value.filter((item) => item.date === date).length;
    if (count > 0) return { date, count };
  }
  return null;
});

function filterLabel(stateKey) {
  return stateKey === "ALL" ? "Tất cả" : formatEnumLabel("BookingState", stateKey);
}

function shortWeekday(date) {
  const ms = dateNumber(date);
  return Number.isFinite(ms) ? SHORT_WEEKDAYS[new Date(ms).getUTCDay()] : "—";
}

function dayCountLabel(date) {
  const count = visibleWeekBookings.value.filter((item) => item.date === date).length;
  if (count > 0) return `${count} đơn`;
  return isMissing(props.filter, missingStates.value) ? "–" : "trống";
}

function dayPendingCount(date) {
  return visibleWeekBookings.value.filter((item) => item.date === date && item.trangThai === "PENDING").length;
}

function shiftPetCount(list) {
  return list.reduce((sum, item) => sum + (item.thuCung?.length ?? 0), 0);
}

function customerName(item) {
  return item.khachHang?.tenKhachHang ?? item.khachHang?.hoTen ?? item.lienHe?.hoTen ?? "Thông tin khách chưa khả dụng";
}

function petSummary(pet, item) {
  const services = (pet.dichVu ?? [])
    .filter((svc) => svc.trangThai !== "HUY")
    .map((svc) => svc.tenDichVu)
    .filter(Boolean);
  if (services.length > 0) return services.join(", ");
  if (pet.maLoaiPhong != null) {
    const end = item.endDate || (item.ketThucDuKien ? localDate(new Date(item.ketThucDuKien)) : "");
    return end ? `Lưu trú đến ${shortDate(end)}` : "Lưu trú";
  }
  return "";
}

function cardClass(item) {
  if (props.selectedId != null && item.maDon === props.selectedId) {
    return "border-primary-500 bg-pastel-orange ring-2 ring-primary-500/20";
  }
  if (item.trangThai === "CANCELLED") {
    return "border-stone-200 bg-stone-50 text-stone-600 hover:border-stone-300";
  }
  return "border-app-border bg-app-surface hover:border-primary-300 hover:bg-app-subtle";
}

function cellBookings(list, date) {
  return list.filter((item) => item.date === date);
}
</script>

<style scoped>
@media (min-width: 901px) {
  .shift-grid {
    grid-template-columns: repeat(var(--shift-cols, 2), minmax(0, 1fr));
  }
}
</style>
