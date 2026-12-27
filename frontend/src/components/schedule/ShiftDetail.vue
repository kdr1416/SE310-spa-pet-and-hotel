<template>
  <p v-if="!reg">Ca này không còn trong lịch.</p>
  <div v-else class="space-y-4 text-sm">
    <div class="space-y-1">
      <strong class="text-lg">{{ reg.tenNhanVien || "Nhân viên" }}</strong>
      <p class="font-semibold" :class="pending ? 'text-amber-800' : 'text-emerald-800'">
        {{ pending ? "Chờ duyệt" : reg.trangThai === "APPROVED" ? "Đã chốt" : "Bị từ chối" }}
      </p>
      <p>{{ dayText(reg.ngay) }} · {{ shift.tenCa }}
        <span v-if="shift.gioBatDau">{{ shift.gioBatDau.slice(0,5) }}–{{ shift.gioKetThuc.slice(0,5) }}</span>
      </p>
    </div>
    <div class="space-y-2 border-y border-stone-200 py-4">
      <p v-if="slot">{{ slot.moNhanKhach ? bookedText(slot) : "Không nhận khách" }}</p>
      <p v-if="reg.soPetDuocGan != null">{{ reg.soPetDuocGan }} bé được giao</p>
      <p v-if="coworkers.length">Cùng ca · {{ coworkers.map(r => r.tenNhanVien || "Nhân viên").join(", ") }}</p>
      <p v-if="reg.lyDoDieuChuyen">Lý do chuyển ca · {{ reg.lyDoDieuChuyen }}</p>
    </div>
    <template v-if="canApprove && pending">
      <details>
        <summary class="cursor-pointer py-3">Thao tác khác</summary>
        <button class="btn min-h-11 text-rose-800" type="button" :disabled="locked"
          :data-testid="'cancel-shift-' + reg.maDangKy" @click="emit('cancel', reg)">Hủy yêu cầu</button>
      </details>
      <div class="flex flex-wrap justify-end gap-2">
        <button class="btn min-h-11" type="button" :disabled="locked"
          :data-testid="'reject-' + reg.maDangKy" @click="emit('reject', reg)">Từ chối</button>
        <button v-if="!shift.inactive" class="btn-primary min-h-11" type="button" :disabled="locked"
          :data-testid="'approve-' + reg.maDangKy" @click="emit('approve', reg)">Duyệt ca</button>
      </div>
    </template>
    <template v-else-if="canApprove && reg.trangThai === 'APPROVED'">
      <div class="flex flex-wrap gap-2">
        <button class="btn min-h-11" type="button" :disabled="locked" :aria-expanded="editing"
          :data-testid="'open-transfer-' + reg.maDangKy" @click="editing = !editing">Chuyển ca</button>
        <button class="btn min-h-11 text-rose-800" type="button" :disabled="locked"
          :data-testid="'cancel-shift-' + reg.maDangKy" @click="emit('cancel', reg)">Hủy ca này</button>
      </div>
      <form v-if="editing" data-testid="transfer-shift-form" class="space-y-3" @submit.prevent="transfer">
        <label class="block">Ngày chuyển đến
          <input v-model="date" type="date" required class="field w-full min-h-11" :disabled="locked" />
        </label>
        <label class="block">Ca chuyển đến
          <select v-model.number="target" class="field w-full min-h-11" :disabled="locked" required>
            <option v-for="s in active" :key="s.maCa" :value="s.maCa">{{ s.tenCa }}</option>
          </select>
        </label>
        <label class="block">Lý do chuyển ca
          <textarea v-model="reason" data-testid="transfer-reason" rows="3" required maxlength="1000"
            class="field w-full" :disabled="locked" />
        </label>
        <button type="submit" class="btn-primary min-h-11" :disabled="!valid">Xác nhận chuyển ca</button>
      </form>
    </template>
  </div>
</template>

<script setup>
import { computed, ref, watch } from "vue";
import { bookedText, dayText } from "@/utils/workSchedule";

const props = defineProps({
  reg: Object, shift: Object, shifts: Array, slot: Object, coworkers: Array, canApprove: Boolean, locked: Boolean,
});
const emit = defineEmits(["approve", "reject", "cancel", "transfer"]);
const pending = computed(() => props.reg?.trangThai === "PENDING");
const active = computed(() => props.shifts.filter(s => !s.inactive && s.gioBatDau));
const editing = ref(false), date = ref(""), target = ref(null), reason = ref("");
watch(() => props.reg?.maDangKy, () => {
  editing.value = false;
  reason.value = "";
  date.value = props.reg?.ngay;
  target.value = props.reg?.maCa;
}, { immediate: true });
const valid = computed(() => !props.locked && date.value && reason.value.trim().length > 0 &&
  reason.value.length <= 1000 && active.value.some(s => s.maCa === target.value) &&
  (date.value !== props.reg.ngay || target.value !== props.reg.maCa));
function transfer() {
  if (valid.value) emit("transfer", {
    maDangKy: props.reg.maDangKy, ngay: date.value, maCa: target.value, lyDo: reason.value.trim(),
  });
}
</script>
