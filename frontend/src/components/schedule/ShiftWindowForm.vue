<template>
  <form data-testid="shift-window-form" class="space-y-4 text-sm" @submit.prevent="submit">
    <div v-for="[key, label, type] in fields" :key="key">
      <label class="block font-semibold" :for="key">{{ label }}</label>
      <input :id="key" v-model="form[key]" :type="type" :disabled="locked" required
        class="field mt-1 min-h-11 w-full min-w-0" :aria-invalid="!!errors[key]"
        :aria-describedby="errors[key] ? key + '-error' : undefined" />
      <p v-if="errors[key]" :id="key + '-error'" role="alert" class="mt-1 text-rose-800">{{ errors[key] }}</p>
    </div>
    <button type="submit" class="btn-primary min-h-11" :disabled="locked || !valid">Mở đợt đăng ký</button>
  </form>
</template>

<script setup>
import { computed, reactive } from "vue";
import { addDays, weekDays } from "@/utils/dates";

const props = defineProps({ today: String, locked: Boolean });
const emit = defineEmits(["submit"]);
const fields = [
  ["tuNgay", "Từ ngày", "date"], ["denNgay", "Đến ngày", "date"],
  ["moAt", "Mở lúc", "datetime-local"], ["dongAt", "Hạn chót", "datetime-local"],
];
const monday = addDays(weekDays(props.today)[0], 7);
const form = reactive({
  tuNgay: monday, denNgay: addDays(monday, 6),
  moAt: props.today + "T08:00", dongAt: addDays(props.today, 5) + "T18:00",
});
const errors = computed(() => ({
  denNgay: form.denNgay && form.tuNgay > form.denNgay ? "Ngày kết thúc không được trước ngày bắt đầu." : "",
  dongAt: form.dongAt && form.moAt >= form.dongAt ? "Hạn chót phải sau giờ mở." : "",
}));
const valid = computed(() => Object.values(form).every(Boolean) && !Object.values(errors.value).some(Boolean));
function submit() {
  if (props.locked || !valid.value) return;
  emit("submit", { ...form, moAt: form.moAt + ":00+07:00", dongAt: form.dongAt + ":00+07:00" });
}
</script>
