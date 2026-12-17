<template>
  <div class="overflow-x-auto">
    <table class="w-full border-collapse text-left text-sm" aria-label="Lưới slot theo ngày và ca">
      <thead class="bg-app-subtle">
        <tr>
          <th scope="col" class="p-3">Ngày</th>
          <th v-for="shift in shifts" :key="shift.maCa" scope="col" class="p-3">
            {{ shift.tenCa }} <span class="muted text-xs">{{ shift.gioBatDau.slice(0, 5) }}–{{ shift.gioKetThuc.slice(0, 5) }}</span>
          </th>
        </tr>
      </thead>
      <tbody>
        <tr v-for="day in days" :key="day" class="border-t border-app-border align-top">
          <th scope="row" class="p-3 font-medium">
            {{ displayDate(day) }}
            <span v-if="isHoliday(day)" class="mt-1 block w-fit rounded-full border border-amber-300 bg-amber-50 px-2 text-xs text-amber-900">Ngày nghỉ</span>
          </th>
          <td
            v-for="shift in shifts"
            :key="shift.maCa"
            role="group"
            :aria-label="`${displayDate(day)} – ${shift.tenCa}`"
            class="min-w-48 p-3"
          >
            <template v-for="key in [cellKey(day, shift.maCa)]" :key="key">
              <p v-if="isHoliday(day)" class="mb-1 text-xs text-amber-900">Ngày nghỉ</p>
              <div v-if="drafts[key]" class="space-y-2">
                <p v-if="slotOf(day, shift.maCa)" class="text-xs tabular-nums text-stone-700">
                  Đã đặt {{ slotOf(day, shift.maCa).slotDaDat }}/{{ slotOf(day, shift.maCa).tongSlot }} ·
                  Phút {{ slotOf(day, shift.maCa).phutDaGiu }}/{{ slotOf(day, shift.maCa).tranPhut }}
                </p>
                <label class="flex items-center gap-2 text-xs">
                  <input
                    v-model="drafts[key].moNhanKhach"
                    name="moNhanKhach"
                    type="checkbox"
                    :disabled="cellDisabled(key) || (isHoliday(day) && !drafts[key].moNhanKhach)"
                  />
                  Nhận khách
                </label>
                <p v-if="isHoliday(day)" class="text-xs text-amber-900">Bỏ ngày nghỉ trước khi mở nhận khách.</p>
                <div class="grid grid-cols-2 gap-2">
                  <div>
                    <label :for="`${baseId}-${key}-tongSlot`" class="text-xs">Tổng slot</label>
                    <input
                      :id="`${baseId}-${key}-tongSlot`"
                      v-model.number="drafts[key].tongSlot"
                      name="tongSlot"
                      class="field w-full"
                      type="number"
                      :min="slotOf(day, shift.maCa)?.slotDaDat ?? 0"
                      :disabled="cellDisabled(key)"
                      :aria-invalid="errorOf(key, 'tongSlot') ? 'true' : undefined"
                    />
                  </div>
                  <div>
                    <label :for="`${baseId}-${key}-tranPhut`" class="text-xs">Trần phút</label>
                    <input
                      :id="`${baseId}-${key}-tranPhut`"
                      v-model.number="drafts[key].tranPhut"
                      name="tranPhut"
                      class="field w-full"
                      type="number"
                      :min="slotOf(day, shift.maCa)?.phutDaGiu ?? 0"
                      :disabled="cellDisabled(key)"
                      :aria-invalid="errorOf(key, 'tranPhut') ? 'true' : undefined"
                    />
                  </div>
                </div>
                <p v-for="message in messagesOf(key)" :key="message" class="error text-xs">{{ message }}</p>
                <div class="flex gap-2">
                  <button v-if="lockedKey === key" type="button" class="btn-primary" :disabled="busy" @click="$emit('retry', key)">Thử lại</button>
                  <button v-else type="button" class="btn" :disabled="cellDisabled(key)" @click="save(day, shift)">Lưu</button>
                  <button v-if="!slotOf(day, shift.maCa) && lockedKey !== key" type="button" class="btn" :disabled="busy" @click="delete drafts[key]">Hủy</button>
                </div>
              </div>
              <button v-else type="button" class="btn" :disabled="busy || !!lockedKey" @click="startCreate(day, shift)">Tạo slot</button>
            </template>
          </td>
        </tr>
      </tbody>
    </table>
  </div>
</template>

<script setup>
import { reactive, useId, watch } from "vue";

const props = defineProps({
  days: { type: Array, default: () => [] },
  shifts: { type: Array, default: () => [] },
  slots: { type: Array, default: () => [] },
  holidays: { type: Array, default: () => [] },
  busy: { type: Boolean, default: false },
  // { [cellKey]: { [field]: message, _: message } } — server errors for a cell.
  errors: { type: Object, default: () => ({}) },
  // Cell whose save outcome is uncertain: only it may act, and only by retrying.
  lockedKey: { type: String, default: null },
});
const emit = defineEmits(["save", "retry"]);
const baseId = useId();
const drafts = reactive({});
const localErrors = reactive({});

const cellKey = (day, maCa) => `${day}:${maCa}`;
const slotOf = (day, maCa) => props.slots.find((s) => s.ngay === day && s.maCa === maCa);
const isHoliday = (day) => props.holidays.includes(day);
const displayDate = (day) => day.split("-").reverse().join("/");
const cellDisabled = (key) => props.busy || !!props.lockedKey;
const errorOf = (key, field) => localErrors[key]?.[field] || props.errors[key]?.[field] || "";
const messagesOf = (key) => [...new Set([...Object.values(localErrors[key] ?? {}), ...Object.values(props.errors[key] ?? {})])];

function resetDrafts() {
  for (const key of Object.keys(drafts)) delete drafts[key];
  for (const key of Object.keys(localErrors)) delete localErrors[key];
  for (const slot of props.slots) {
    drafts[cellKey(slot.ngay, slot.maCa)] = { moNhanKhach: slot.moNhanKhach, tongSlot: slot.tongSlot, tranPhut: slot.tranPhut };
  }
}
watch(() => props.slots, resetDrafts, { immediate: true });

function startCreate(day, shift) {
  drafts[cellKey(day, shift.maCa)] = { moNhanKhach: !isHoliday(day), tongSlot: shift.sucChuaPet, tranPhut: shift.tranPhut };
}

function save(day, shift) {
  const key = cellKey(day, shift.maCa);
  const draft = drafts[key];
  const slot = slotOf(day, shift.maCa);
  const errors = {};
  const minSlot = slot?.slotDaDat ?? 0, minMinutes = slot?.phutDaGiu ?? 0;
  if (!Number.isInteger(draft.tongSlot) || draft.tongSlot < minSlot) errors.tongSlot = `Tổng slot phải là số nguyên ≥ ${minSlot}.`;
  if (!Number.isInteger(draft.tranPhut) || draft.tranPhut < minMinutes) errors.tranPhut = `Trần phút phải là số nguyên ≥ ${minMinutes}.`;
  if (draft.moNhanKhach && isHoliday(day) && !slot?.moNhanKhach) errors.moNhanKhach = "Bỏ ngày nghỉ trước khi mở nhận khách.";
  localErrors[key] = errors;
  if (Object.keys(errors).length) return;
  const isReduction = !!slot && ((slot.moNhanKhach && !draft.moNhanKhach) || draft.tongSlot < slot.tongSlot || draft.tranPhut < slot.tranPhut);
  emit("save", { date: day, shiftId: shift.maCa, moNhanKhach: draft.moNhanKhach, tongSlot: draft.tongSlot, tranPhut: draft.tranPhut, isReduction });
}
</script>
