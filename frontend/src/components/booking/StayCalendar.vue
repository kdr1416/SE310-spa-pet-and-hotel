<template>
  <div :aria-busy="loading">
    <div class="row sp">
      <p class="b" aria-live="polite">{{ prompt }}</p>
      <div class="row">
        <button type="button" class="btn" data-testid="calendar-prev-month" :disabled="offset === 0" @click="offset--">Tháng trước</button>
        <button type="button" class="btn" data-testid="calendar-next-month" :disabled="offset >= maxOffset" @click="offset++">Tháng sau</button>
      </div>
    </div>
    <div v-if="error" class="err row sp" role="alert" style="margin-top: 14px">
      {{ error }}
      <button type="button" class="btn" data-testid="calendar-retry" @click="$emit('retry')">Tải lại lịch</button>
    </div>
    <p v-else-if="loading" class="mut" role="status">Đang tải lịch…</p>
    <div class="mons">
      <div v-for="month in months" :key="month.title" class="mon">
        <h3>{{ month.title }}</h3>
        <div class="cal">
          <span v-for="name in WEEKDAYS" :key="name" class="dow" aria-hidden="true">{{ name }}</span>
          <button
            v-for="(day, i) in month.days"
            :key="day.ngay"
            type="button"
            class="day"
            :class="day.shape"
            :style="i ? undefined : { gridColumn: month.start }"
            :data-testid="`day-${day.ngay}`"
            :aria-pressed="day.picked ? 'true' : 'false'"
            :aria-label="day.name"
            :disabled="day.disabled"
            @click="$emit('pick', day.ngay)"
          ><b>{{ i + 1 }}</b><span :class="day.tone">{{ day.label }}</span></button>
        </div>
      </div>
    </div>
    <p v-if="hotel" class="mut">Gửi trong ngày: bấm ngày nhận hai lần.</p>
    <p v-if="crossesHoliday" class="mut">Ngày nghỉ trong kỳ vẫn có người chăm bé.</p>
  </div>
</template>

<script setup>
import { computed, ref } from "vue";
import { isBookable } from "@/composables/useBookingSlots";
import { addDays, dateLabel, dateNumber, heldNights, shortDay } from "@/utils/dates";
import { isSpaFull } from "@/utils/stayPlan";

const props = defineProps({
  hotel: Boolean,
  picking: { type: String, default: "from" }, // the end of the stay the next click sets
  from: { type: String, default: "" },
  to: { type: String, default: "" },
  today: { type: String, required: true },
  lastDay: { type: String, required: true },
  dayFor: { type: Function, required: true },
  loading: Boolean,
  error: { type: String, default: "" },
});
defineEmits(["pick", "retry"]);

const WEEKDAYS = ["T2", "T3", "T4", "T5", "T6", "T7", "CN"];
const monthOf = (ngay) => Number(ngay.slice(0, 4)) * 12 + Number(ngay.slice(5, 7)) - 1;
const offset = ref(props.from ? monthOf(props.from) - monthOf(props.today) : 0);
const maxOffset = computed(() => monthOf(props.lastDay) - monthOf(props.today));

const prompt = computed(() => {
  if (!props.hotel) return "Chọn ngày mang bé đến";
  return props.picking === "to" && props.from ? `Nhận ${dateLabel(props.from).slice(0, 5)}. Giờ chọn ngày trả bé` : "Chọn ngày nhận bé";
});
const crossesHoliday = computed(() => props.hotel && heldNights(props.from, props.to).slice(1).some((ngay) => props.dayFor(ngay)?.ngayNghi));
const roomsLeft = (ngay) => (props.dayFor(ngay)?.phong ?? []).reduce((sum, { suatConLai }) => sum + Math.max(0, suatConLai), 0);

function describe(ngay) {
  const day = props.dayFor(ngay);
  const old = ngay < props.today;
  const open = (day?.ca ?? []).filter((shift) => isBookable(shift, ngay));
  const left = roomsLeft(ngay);
  const full = Boolean(day) && (props.hotel ? !left : open.length > 0 && open.every(isSpaFull));
  const isReturn = props.hotel && props.picking === "to" && props.from && ngay >= props.from;
  const noRoom = isReturn ? heldNights(props.from, ngay).some((night) => !roomsLeft(night)) : full;
  const isFrom = ngay === props.from, isTo = props.hotel && ngay === props.to;
  const isStay = props.hotel && props.to > props.from;
  let label = "", state = "";
  if (old) state = ", đã qua";
  else if (day?.ngayNghi) { label = "Nghỉ"; state = ", tiệm nghỉ"; }
  else if (full) { label = "Hết"; state = props.hotel ? ", hết phòng" : ", hết chỗ Spa"; }
  else if (day && !open.length) state = ", hết ca nhận";
  else if (day && props.hotel) { label = left < 3 ? `Còn ${left}` : ""; state = `, còn ${left} phòng`; }
  return {
    ngay,
    label,
    tone: day?.ngayNghi ? "" : full ? "full" : "few",
    picked: isFrom || isTo,
    shape: { rng: isStay && ngay > props.from && ngay < props.to, st: isStay && isFrom, en: isStay && isTo },
    name: `${shortDay(ngay)}${state}${isFrom ? ", ngày nhận" : ""}${isTo ? ", ngày trả" : ""}`,
    disabled: old || !day || day.ngayNghi || !open.length || noRoom,
  };
}
const months = computed(() => [offset.value, offset.value + 1].map((shift) => {
  const month = monthOf(props.today) + shift;
  const year = Math.floor(month / 12), number = (month % 12) + 1;
  const first = `${year}-${String(number).padStart(2, "0")}-01`;
  const count = new Date(Date.UTC(year, number, 0)).getUTCDate();
  return {
    title: `Tháng ${number}, ${year}`,
    start: ((new Date(dateNumber(first)).getUTCDay() + 6) % 7) + 1,
    days: Array.from({ length: count }, (_, i) => describe(addDays(first, i))),
  };
}));
</script>
