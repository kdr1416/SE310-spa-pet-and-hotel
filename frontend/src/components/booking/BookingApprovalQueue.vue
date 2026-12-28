<template>
  <div class="space-y-3" :aria-busy="busy">
    <p
      v-if="statusText"
      data-testid="queue-status"
      role="status"
      class="success"
    >
      {{ statusText }}
    </p>

    <div
      v-if="errorText"
      role="alert"
      class="error"
    >
      {{ errorText }}
    </div>

    <div
      v-if="failed"
      role="alert"
      class="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-amber-200 bg-pastel-amber px-3.5 py-3 text-sm font-semibold text-amber-900"
    >
      <span>Chưa tải được danh sách đơn chờ duyệt.</span>
      <button
        type="button"
        data-testid="queue-reload"
        class="btn min-h-11"
        :disabled="locked"
        @click="$emit('reload')"
      >
        Tải lại
      </button>
    </div>

    <p
      v-if="!displayed.length && !failed"
      role="status"
      class="rounded-2xl border border-dashed border-app-border bg-app-subtle px-5 py-8 text-center text-sm font-medium text-stone-600"
    >
      Không còn đơn chờ duyệt.
    </p>

    <ul v-else-if="displayed.length" class="space-y-3">
      <li
        v-for="item in displayed"
        :key="item.maDon"
        :data-testid="`queue-item-${item.maDon}`"
        class="space-y-2.5 rounded-2xl border border-app-border bg-app-subtle p-3.5"
      >
        <div class="flex flex-wrap items-baseline justify-between gap-2">
          <span class="break-words text-sm font-extrabold text-slate-900">{{ customerName(item) }}</span>
          <span class="text-xs font-semibold text-stone-600">{{ scheduleLabel(item) }}</span>
        </div>

        <p
          v-if="isPast(item, currentNow)"
          class="text-xs font-bold text-amber-800"
        >
          Đã qua giờ hẹn
        </p>

        <ul v-if="item.thuCung?.length" class="space-y-1 text-xs leading-relaxed text-slate-700">
          <li v-for="pet in item.thuCung" :key="pet.maChiTietDon ?? pet.tenThuCung" class="break-words">
            <strong class="font-bold text-slate-900">{{ pet.tenThuCung }}</strong>,
            {{ petFacts(pet) }}<template v-if="petSummary(pet, item)">: {{ petSummary(pet, item) }}</template>
          </li>
        </ul>

        <CustomerRiskBadge v-if="item.canhBao" :warning="item.canhBao" :show-reason="false" />

        <p
          v-if="needsDeposit(item)"
          class="text-xs font-bold text-amber-800"
        >
          Chờ đủ cọc
        </p>

        <div class="flex flex-wrap items-center gap-2 pt-1">
          <button
            v-if="!needsDeposit(item)"
            type="button"
            :ref="el => setConfirmRef(item.maDon, el)"
            :data-testid="`queue-confirm-${item.maDon}`"
            class="btn-primary flex-1"
            :disabled="isConfirmDisabled(item)"
            @click="confirm(item)"
          >
            {{ isActiveUncertain(item) ? "Thử lại xác nhận đơn" : "Xác nhận" }}
          </button>
          <button
            type="button"
            :data-testid="`queue-open-${item.maDon}`"
            class="btn"
            :disabled="locked"
            @click="$emit('open', item)"
          >
            Xem chi tiết
          </button>
        </div>
      </li>
    </ul>
  </div>
</template>

<script setup>
import { computed, nextTick, ref, watch } from "vue";
import { bookingService } from "@/services/api/bookingService";
import { useSpaCommand } from "@/composables/useSpaCommand";
import CustomerRiskBadge from "./CustomerRiskBadge.vue";
import { localDate, localHourMinute, shortDate } from "@/utils/dates";
import {
  dayText,
  isPast,
  needsDeposit,
  petFacts,
  queueOrder,
} from "@/utils/bookingCalendar";

const props = defineProps({
  bookings: { type: Array, default: () => [] },
  shifts: { type: Array, default: () => [] },
  failed: { type: Boolean, default: false },
});

const emit = defineEmits(["open", "confirmed", "stale", "busy", "reload"]);

const approval = useSpaCommand();
const { busy, uncertain } = approval;
const locked = computed(() => busy.value || uncertain.value);
watch(locked, (val) => emit("busy", val));

const activeBooking = ref(null);
const statusText = ref("");
const errorText = ref("");
const confirmRefs = new Map();

function setConfirmRef(id, el) {
  if (el) confirmRefs.set(id, el);
  else confirmRefs.delete(id);
}

const currentNow = computed(() => {
  void props.bookings;
  return new Date();
});

const displayed = computed(() => {
  const list = [...(props.bookings ?? [])];
  if (activeBooking.value && !list.some((item) => item.maDon === activeBooking.value.maDon)) {
    list.unshift(activeBooking.value);
  }
  return queueOrder(list, currentNow.value);
});

function isActiveUncertain(item) {
  return uncertain.value && activeBooking.value?.maDon === item.maDon;
}

function isConfirmDisabled(item) {
  if (busy.value) return true;
  if (uncertain.value) return activeBooking.value?.maDon !== item.maDon;
  return false;
}

function customerName(item) {
  return item.khachHang?.tenKhachHang ?? item.khachHang?.hoTen ?? item.lienHe?.hoTen ?? "Thông tin khách chưa khả dụng";
}

function scheduleLabel(item) {
  const today = localDate(currentNow.value);
  const dayPart = item.date === today ? "Hôm nay" : dayText(item.date);
  const hhmm = item.thoiGianBatDau ? localHourMinute(new Date(item.thoiGianBatDau)) : "";
  const shift = props.shifts.find((s) => String(s.gioBatDau ?? "").slice(0, 5) === hhmm);
  const shiftPart = shift ? shift.tenCa.toLowerCase() : hhmm;
  return [dayPart, shiftPart].filter(Boolean).join(", ");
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

async function confirm(item) {
  if (isConfirmDisabled(item)) return;
  const confirmableIds = displayed.value.filter((b) => !needsDeposit(b)).map((b) => b.maDon);
  const idx = confirmableIds.indexOf(item.maDon);
  const nextFocusId = confirmableIds[idx + 1] ?? confirmableIds[idx - 1] ?? null;

  activeBooking.value = item;
  errorText.value = "";
  try {
    const res = await approval.run(
      { bookingId: item.maDon, decision: "CONFIRMED" },
      bookingService.reviewBooking,
    );
    if (!res) return;
    activeBooking.value = null;
    statusText.value = `Đã xác nhận đơn ${item.trackingCode}`;
    const settled = { ...item, ...(res.data ?? {}), trangThai: res.data?.trangThai ?? "CONFIRMED" };
    emit("confirmed", settled);
    await nextTick();
    if (nextFocusId != null && confirmRefs.has(nextFocusId)) {
      confirmRefs.get(nextFocusId)?.focus?.();
    } else if (typeof document !== "undefined") {
      document.querySelector('[data-testid="pane-title"]')?.focus?.();
    }
  } catch (e) {
    errorText.value = e?.errors?.[0]?.message || e?.message || "Không thể xác nhận đơn.";
    if (!uncertain.value) {
      activeBooking.value = null;
      if (["INVALID_TRANSITION", "CONFLICT"].includes(e?.errorCode)) {
        emit("stale", item);
      }
    }
  }
}

defineExpose({ locked });
</script>
