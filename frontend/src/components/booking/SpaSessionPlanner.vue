<template>
  <fieldset class="ses" :aria-label="`Lịch ${item.name}`" :disabled="disabled">
    <div class="row">
      <div class="row">
        <span class="qty">
          <button type="button" class="btn" :data-testid="`sessions-less-${item.itemKey}`" :aria-label="`Bớt một buổi ${item.name}`" :disabled="plan.slots.length <= 1" @click="$emit('count', plan.slots.length - 1)">−</button>
          <output aria-live="polite">{{ plan.slots.length }}</output>
          <button type="button" class="btn" :data-testid="`sessions-more-${item.itemKey}`" :aria-label="`Thêm một buổi ${item.name}`" :disabled="plan.slots.length >= maxCount" @click="$emit('count', plan.slots.length + 1)">+</button>
        </span>
        <span class="b">buổi</span>
      </div>
      <select v-if="maxCount > 1" class="field" style="width: auto" :data-testid="`sessions-gap-${item.itemKey}`" :aria-label="`Khoảng cách giữa các buổi ${item.name}`" :value="plan.gap" @change="$emit('gap', Number($event.target.value))">
        <option v-for="gap in MAX_GAP" :key="gap" :value="gap">{{ gap === 1 ? "Mỗi ngày một buổi" : `${gap} ngày một buổi` }}</option>
      </select>
    </div>
    <ol>
      <li v-for="(slot, index) in plan.slots" :key="index">
        <div>
          <label :for="fieldId(index)">Buổi {{ index + 1 }}</label>
          <select
            :id="fieldId(index)"
            class="field"
            :data-testid="`session-${item.itemKey}-${index}`"
            :value="valueOf(slot)"
            :aria-invalid="issueAt(index) ? 'true' : undefined"
            :aria-describedby="issueAt(index) ? `${fieldId(index)}-error` : undefined"
            @change="move(index, $event.target.value)"
          >
            <option v-if="!slot" value="" disabled>Chọn ngày và ca</option>
            <option v-for="option in optionsFor(slot)" :key="option.value" :value="option.value" :disabled="Boolean(option.reason)">{{ option.label }}{{ option.reason ? ` · ${option.reason}` : "" }}</option>
          </select>
        </div>
        <p v-if="issueAt(index)" :id="`${fieldId(index)}-error`" class="fe">Buổi {{ index + 1 }}: {{ issueAt(index).message }}</p>
      </li>
    </ol>
    <p v-if="fitting < plan.slots.length" role="status" class="fe">Kỳ này chỉ xếp được {{ fitting }} buổi với khoảng cách đã chọn. Hãy bớt buổi, chọn khoảng cách ngắn hơn hoặc tự chọn ca.</p>
    <p v-if="plan.slots.length > 1" class="mut">Đổi buổi 1 thì các buổi sau dời theo.</p>
  </fieldset>
</template>

<script setup>
import { computed } from "vue";
import { shiftName } from "@/composables/useBookingSlots";
import { addDays, nights, shortDay } from "@/utils/dates";
import { MAX_GAP, slotIssue } from "@/utils/stayPlan";

const props = defineProps({
  item: { type: Object, required: true }, // { petKey, itemKey, name, combo, minutes }
  plan: { type: Object, required: true }, // { gap, slots }
  others: { type: Array, required: true }, // sessions of every other service in the order
  issues: { type: Array, required: true },
  stay: { type: Object, required: true },
  dayFor: { type: Function, required: true },
  disabled: Boolean,
});
const emit = defineEmits(["count", "gap", "move"]);

const maxCount = computed(() => nights(props.stay.from.ngay, props.stay.to.ngay) + 1);
const fitting = computed(() => props.plan.slots.filter(Boolean).length);
const valueOf = (slot) => (slot ? `${slot.ngay}|${slot.maCa}` : "");
const fieldId = (index) => `pet-${props.item.petKey}-${props.item.itemKey}-${index}`;
const issueAt = (index) => props.issues.find((issue) => issue.index === index);

const options = computed(() => Array.from({ length: maxCount.value }, (_, i) => addDays(props.stay.from.ngay, i)).flatMap((ngay) =>
  (props.dayFor(ngay)?.ca ?? []).map((shift) => ({
    value: `${ngay}|${shift.maCa}`,
    label: `${shortDay(ngay)}, ${shiftName(shift)}`,
    reason: slotIssue({ ...props.item, slot: { ngay, maCa: shift.maCa } }, props.others, props.stay, props.dayFor),
  }))).filter(({ reason }) => reason !== "ngoài kỳ ở"));

// A slot that a new date pushed out of the stay stays visible until the customer changes it.
function optionsFor(slot) {
  const value = valueOf(slot);
  if (!slot || options.value.some((option) => option.value === value)) return options.value;
  const shift = props.dayFor(slot.ngay)?.ca.find(({ maCa }) => maCa === slot.maCa);
  return [{ value, label: `${shortDay(slot.ngay)}, ${shiftName(shift)}`, reason: "ngoài kỳ ở" }, ...options.value];
}
function move(index, value) {
  const [ngay, maCa] = value.split("|");
  emit("move", index, { ngay, maCa: Number(maCa) });
}
</script>
