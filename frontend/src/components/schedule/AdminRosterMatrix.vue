<template>
  <section
    aria-labelledby="roster-matrix-heading"
    data-testid="admin-roster-section"
    class="panel space-y-4"
  >
    <div class="flex flex-wrap items-center justify-between gap-3">
      <div>
        <h3 id="roster-matrix-heading" class="font-heading text-base font-extrabold text-slate-900">
          Bảng phân bổ nhân sự (Roster)
        </h3>
        <p class="muted text-xs">
          Cảnh báo khi ca mở đã có khách đặt nhưng chưa có nhân viên được duyệt. Số ca đã duyệt không xác nhận đủ công suất.
        </p>
      </div>

      <div class="flex flex-wrap items-center gap-2">
        <!-- Chọn khung 7 ngày hoặc 14 ngày (R4.2) -->
        <div role="group" aria-label="Số ngày hiển thị" class="inline-flex rounded-xl border border-stone-200 bg-stone-100 p-0.5">
          <button
            type="button"
            data-testid="roster-span-7"
            class="rounded-lg px-2.5 py-1 text-xs font-bold transition-colors"
            :class="spanDays === 7 ? 'bg-white text-slate-900 shadow-2xs' : 'text-stone-600 hover:text-slate-900'"
            :aria-pressed="spanDays === 7"
            @click="$emit('change-span', 7)"
          >
            7 ngày
          </button>
          <button
            type="button"
            data-testid="roster-span-14"
            class="rounded-lg px-2.5 py-1 text-xs font-bold transition-colors"
            :class="spanDays === 14 ? 'bg-white text-slate-900 shadow-2xs' : 'text-stone-600 hover:text-slate-900'"
            :aria-pressed="spanDays === 14"
            @click="$emit('change-span', 14)"
          >
            14 ngày
          </button>
        </div>

        <!-- Lọc theo ca -->
        <label for="roster-shift-filter" class="sr-only">Lọc theo ca</label>
        <select
          id="roster-shift-filter"
          v-model="selectedShiftId"
          data-testid="roster-shift-filter"
          class="field !h-8 !py-0 text-xs"
        >
          <option value="">Tất cả các ca</option>
        <option v-for="s in shifts" :key="s.maCa" :value="String(s.maCa)">
            {{ s.tenCa }} ({{ formatTime(s.gioBatDau) }}–{{ formatTime(s.gioKetThuc) }})
          </option>
        </select>
      </div>
    </div>

    <!-- Thanh cảnh báo ca thiếu người trong khoảng ngày -->
    <div
      v-if="understaffedSlots.length"
      data-testid="understaffed-banner"
      role="status"
      class="flex flex-wrap items-center gap-2 rounded-xl border border-amber-300 bg-amber-50 px-3.5 py-2.5 text-xs text-amber-950"
    >
      <span class="rounded-full bg-amber-600 px-2 py-0.5 text-[11px] font-bold text-white">
        Thiếu người
      </span>
      <span class="font-medium">
        Có <strong>{{ understaffedSlots.length }}</strong> khung ca đang mở nhưng chưa có nhân viên được duyệt:
      </span>
      <span
        v-for="gap in understaffedSlots.slice(0, 6)"
        :key="`${gap.ngay}-${gap.maCa}`"
        class="rounded-md border border-amber-300 bg-white px-2 py-0.5 font-semibold tabular-nums"
      >
        {{ weekdayShort(gap.ngay) }} · {{ gap.tenCa }}
      </span>
    </div>

    <div class="overflow-x-auto">
      <table class="w-full min-w-[760px] border-collapse text-xs" data-testid="roster-table">
        <thead>
          <tr class="bg-stone-100/90 text-left text-stone-700">
            <th class="sticky left-0 z-10 w-40 border border-stone-200 bg-stone-100 px-3 py-2 font-bold">
              Nhân viên
            </th>
            <th
              v-for="day in days"
              :key="day"
              class="min-w-[115px] border border-stone-200 px-2 py-2 font-semibold tabular-nums"
              :class="day === todayIso ? 'bg-orange-50 text-orange-900' : ''"
            >
              <div>{{ weekdayShort(day) }}</div>
              <div
                v-if="dayMissingShifts(day).length"
                class="mt-1 inline-flex items-center gap-1 rounded bg-amber-100 px-1.5 py-0.5 text-[10px] font-bold text-amber-900"
              >
                Thiếu người ({{ dayMissingShifts(day).length }})
              </div>
              <div
                v-else-if="daySlotState(day) === 'closed'"
                :data-testid="`roster-day-closed-${day}`"
                class="mt-1 inline-flex items-center gap-1 rounded bg-stone-200 px-1.5 py-0.5 text-[10px] font-semibold text-stone-700"
              >
                Đóng nhận khách
              </div>
              <div
                v-if="daySlotState(day) === 'unknown'"
                :data-testid="`roster-day-unknown-${day}`"
                class="mt-1 inline-flex items-center gap-1 rounded bg-slate-100 px-1.5 py-0.5 text-[10px] font-medium text-slate-600"
              >
                Chưa đủ dữ liệu
              </div>
            </th>
          </tr>
        </thead>
        <tbody>
          <tr v-if="!employees.length">
            <td :colspan="days.length + 1" class="border border-stone-200 p-6 text-center text-stone-500">
              Chưa có dữ liệu đăng ký nhân viên trong khoảng ngày này.
            </td>
          </tr>
          <tr v-for="emp in employees" :key="emp.maNhanVien">
            <td class="sticky left-0 z-10 border border-stone-200 bg-white px-3 py-2.5 align-top font-bold text-slate-900">
              <div>{{ emp.tenNhanVien }}</div>
              <div class="mt-0.5 text-[11px] font-normal text-stone-500">
                Đã chốt: {{ emp.approvedCount }} ca
              </div>
            </td>
            <td
              v-for="day in days"
              :key="`${emp.maNhanVien}-${day}`"
              class="border border-stone-200 p-1.5 align-top bg-white"
            >
              <div class="space-y-1.5">
                <div
                  v-for="reg in employeeDayItems(emp.maNhanVien, day)"
                  :key="reg.maDangKy"
                  :data-testid="`roster-cell-reg-${reg.maDangKy}`"
                  class="rounded-lg border p-1.5 space-y-1"
                  :class="
                    reg.trangThai === 'APPROVED'
                      ? 'border-emerald-200 bg-emerald-50/70 text-emerald-950'
                      : 'border-amber-200 bg-amber-50/80 text-amber-950'
                  "
                >
                  <div class="flex items-center justify-between gap-1 font-bold">
                    <span class="truncate">{{ shiftName(reg.maCa) }}</span>
                    <span v-if="reg.trangThai === 'APPROVED'" class="text-[10px] text-emerald-700">
                      {{ reg.soPetDuocGan ?? 0 }} pet
                    </span>
                  </div>
                  <StatusBadge domain="ShiftRegistrationState" :value="reg.trangThai" />

                  <!-- Duyệt / Từ chối nhanh tại ô PENDING (R4.2, AC4.4) -->
                  <div v-if="reg.trangThai === 'PENDING'" class="flex gap-1 pt-1">
                    <button
                      type="button"
                      class="btn-primary !py-0.5 !px-2 text-[11px]"
                      :data-testid="`roster-approve-${reg.maDangKy}`"
                      :disabled="busy"
                      @click="$emit('quick-approve', reg)"
                    >
                      Duyệt
                    </button>
                    <button
                      type="button"
                      class="btn-danger !py-0.5 !px-2 text-[11px]"
                      :data-testid="`roster-reject-${reg.maDangKy}`"
                      :disabled="busy"
                      @click="$emit('quick-reject', reg)"
                    >
                      Từ chối
                    </button>
                  </div>
                </div>
                <span v-if="!employeeDayItems(emp.maNhanVien, day).length" class="text-[11px] text-stone-300">—</span>
              </div>
            </td>
          </tr>
        </tbody>
      </table>
    </div>
  </section>
</template>

<script setup>
import { computed, ref } from "vue";
import StatusBadge from "@/components/shared/StatusBadge.vue";
import { localDate } from "@/utils/dates";
import { formatTime } from "@/utils/formatters";

const props = defineProps({
  days: { type: Array, default: () => [] },
  shifts: { type: Array, default: () => [] },
  registrations: { type: Array, default: () => [] },
  openSlots: { type: Array, default: () => [] },
  spanDays: { type: Number, default: 7 },
  busy: { type: Boolean, default: false },
  todayIso: { type: String, default: () => localDate() },
});

defineEmits(["change-span", "quick-approve", "quick-reject"]);

const selectedShiftId = ref("");

const activeShifts = computed(() => {
  if (!selectedShiftId.value) return props.shifts;
  const id = Number(selectedShiftId.value);
  return props.shifts.filter((s) => s.maCa === id);
});

const visibleRegistrations = computed(() => {
  return props.registrations.filter((r) => {
    if (r.trangThai === "REJECTED") return false;
    if (selectedShiftId.value && r.maCa !== Number(selectedShiftId.value)) return false;
    return true;
  });
});

const employees = computed(() => {
  const map = new Map();
  for (const r of visibleRegistrations.value) {
    if (!map.has(r.maNhanVien)) {
      map.set(r.maNhanVien, {
        maNhanVien: r.maNhanVien,
        tenNhanVien: r.tenNhanVien || "Nhân viên",
        approvedCount: 0,
      });
    }
    if (r.trangThai === "APPROVED") {
      map.get(r.maNhanVien).approvedCount += 1;
    }
  }
  return Array.from(map.values()).sort((a, b) => a.maNhanVien - b.maNhanVien);
});

function slotStatus(day, maCa) {
  const slotInfo = props.openSlots.find((s) => s.ngay === day && s.maCa === maCa);
  if (typeof slotInfo?.moNhanKhach !== "boolean") return "unknown";
  if (slotInfo.moNhanKhach && slotInfo.slotDaDat === 0 && slotInfo.phutDaGiu === 0) return "empty";
  return slotInfo.moNhanKhach === false ? "closed" : "open";
}

// E27 does not identify which approved employees have CARE_UPDATE.
const understaffedSlots = computed(() => {
  const gaps = [];
  for (const day of props.days) {
    for (const shift of activeShifts.value) {
      if (slotStatus(day, shift.maCa) !== "open") continue;
      const hasApproved = props.registrations.some(
        (r) => r.ngay === day && r.maCa === shift.maCa && r.trangThai === "APPROVED",
      );
      if (!hasApproved) {
        gaps.push({ ngay: day, maCa: shift.maCa, tenCa: shift.tenCa });
      }
    }
  }
  return gaps;
});

function dayMissingShifts(day) {
  return understaffedSlots.value.filter((g) => g.ngay === day);
}

function daySlotState(day) {
  if (!activeShifts.value.length) return "unknown";
  const statuses = activeShifts.value.map((s) => slotStatus(day, s.maCa));
  if (statuses.every((st) => st === "closed")) return "closed";
  if (statuses.some((st) => st === "unknown")) return "unknown";
  return "open";
}

function employeeDayItems(maNhanVien, day) {
  return visibleRegistrations.value
    .filter((r) => r.maNhanVien === maNhanVien && r.ngay === day)
    .sort((a, b) => a.maCa - b.maCa);
}

function shiftName(maCa) {
  return props.shifts.find((s) => s.maCa === maCa)?.tenCa ?? "Ca làm việc";
}

function weekdayShort(iso) {
  if (!iso || iso.length < 10) return iso ?? "";
  const dows = ["CN", "T2", "T3", "T4", "T5", "T6", "T7"];
  const d = new Date(`${iso}T00:00:00Z`);
  return `${dows[d.getUTCDay()]} ${iso.slice(8, 10)}/${iso.slice(5, 7)}`;
}
</script>
