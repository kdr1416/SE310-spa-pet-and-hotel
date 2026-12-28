<template>
  <Dialog
    :visible="visible"
    modal
    :closable="!busy && !uncertain"
    :close-on-escape="!busy && !uncertain"
    :header="title"
    :style="{ width: 'min(92vw, 30rem)' }"
    @update:visible="handleVisibilityChange"
  >
    <form class="space-y-4" @submit.prevent="submit">
      <p v-if="description" class="text-sm text-slate-700">
        {{ description }}
      </p>

      <div v-if="error" role="alert" class="rounded-xl border border-rose-200 bg-rose-50 px-3 py-2 text-sm text-rose-800">
        {{ error }}
      </div>

      <div class="space-y-1.5">
        <label :for="inputId" class="block text-sm font-medium text-slate-800">
          {{ reasonLabel }}
          <span v-if="reasonRequired" aria-hidden="true" class="text-rose-600">*</span>
        </label>
        <textarea
          :id="inputId"
          v-model="reason"
          autofocus
          rows="3"
          :maxlength="maxLength"
          :placeholder="placeholder"
          :disabled="busy || uncertain"
          :required="reasonRequired"
          class="field w-full resize-y"
        />
        <div class="flex items-center justify-between text-xs text-slate-500">
          <span v-if="reasonRequired">Bắt buộc nhập lý do trước khi xác nhận.</span>
          <span v-else>Ghi chú tùy chọn.</span>
          <span>{{ reason.trim().length }}/{{ maxLength }}</span>
        </div>
      </div>

      <div class="flex items-center justify-end gap-2 pt-2">
        <button
          type="button"
          class="btn"
          :disabled="busy || uncertain"
          @click="close"
        >
          {{ cancelLabel }}
        </button>
        <button
          type="submit"
          class="btn-primary"
          :class="danger ? '!bg-rose-600 hover:!bg-rose-700' : ''"
          :disabled="busy || !isValid"
        >
          {{ busy ? "Đang xử lý…" : confirmLabel }}
        </button>
      </div>
    </form>
  </Dialog>
</template>

<script setup>
import { computed, ref, useId, watch } from "vue";
import Dialog from "primevue/dialog";

const props = defineProps({
  visible: { type: Boolean, default: false },
  title: { type: String, default: "Xác nhận thao tác" },
  description: { type: String, default: "" },
  reasonLabel: { type: String, default: "Lý do thực hiện" },
  placeholder: { type: String, default: "Nhập lý do cụ thể..." },
  confirmLabel: { type: String, default: "Xác nhận" },
  cancelLabel: { type: String, default: "Hủy bỏ" },
  maxLength: { type: Number, default: 1000 },
  danger: { type: Boolean, default: true },
  busy: { type: Boolean, default: false },
  reasonRequired: { type: Boolean, default: true },
  error: { type: String, default: "" },
  uncertain: { type: Boolean, default: false },
});

const emit = defineEmits(["update:visible", "confirm", "cancel"]);

const inputId = useId();
const reason = ref("");

const isValid = computed(() => {
  const len = reason.value.trim().length;
  return props.reasonRequired ? len > 0 && len <= props.maxLength : len <= props.maxLength;
});

watch(
  () => props.visible,
  (isOpen) => {
    if (isOpen) {
      reason.value = "";
    }
  }
);

function handleVisibilityChange(nextVisible) {
  if (!nextVisible && !props.busy && !props.uncertain) {
    close();
  }
}

function close() {
  if (props.busy || props.uncertain) return;
  emit("update:visible", false);
  emit("cancel");
}

function submit() {
  if (!isValid.value || props.busy) return;
  emit("confirm", reason.value.trim());
}
</script>
