<template>
  <div class="space-y-2">
    <label class="label">
      {{ label }} *
      <select v-model.number="selectedId" :data-testid="testId" class="field" required>
        <option value="">Chọn nhân viên</option>
        <option v-for="candidate in candidates" :key="candidate.maNhanVien" :value="candidate.maNhanVien">
          {{ optionLabel(candidate) }}
        </option>
      </select>
    </label>
    <p v-if="shift && !loading && !candidates.length" role="status" class="muted text-sm">
      Không có nhân viên được duyệt trong ca này.
    </p>
    <button v-if="recommended" type="button" class="btn" @click="selectedId = recommended.maNhanVien">
      Gán người đề xuất
    </button>
    <div v-if="preview?.taiViec" class="space-y-1 text-sm">
      <p class="font-semibold">
        {{ preview.tenNhanVien }} · {{ preview.diemGoiY }}/100
        <span v-if="preview.laGoiY" class="rounded-full bg-emerald-50 px-2 py-1 text-emerald-800">Đề xuất</span>
      </p>
      <div v-if="shift" class="space-y-1">
        <p>Tải ca {{ loadPercent }}% · {{ preview.taiViec.phutTrongCa }} phút việc còn lại</p>
        <progress :value="loadPercent" max="100" class="block h-2 w-full accent-primary-600" aria-label="Tải việc trong ca" />
      </div>
      <p>{{ preview.taiViec.soPetDangXuLy }} pet đang xử lý hôm nay · {{ preview.taiViec.soPet7Ngay }} pet hoàn tất trong 7 ngày trước</p>
      <ul v-if="preview.lyDo?.length" class="list-disc space-y-1 pl-5">
        <li v-for="reason in preview.lyDo" :key="reason">{{ reason }}</li>
      </ul>
    </div>
  </div>
</template>

<script setup>
import { computed } from "vue";

const props = defineProps({
  candidates: { type: Array, required: true },
  shift: Object,
  label: { type: String, required: true },
  testId: String,
  loading: Boolean,
});
const selectedId = defineModel({ type: [Number, String], required: true });

const recommended = computed(() => props.candidates.find(candidate => candidate.laGoiY));
const preview = computed(() => props.candidates.find(candidate => candidate.maNhanVien === selectedId.value) ?? recommended.value);

function minutesOfDay(time) {
  const [hours, minutes, seconds = 0] = time.split(":").map(Number);
  return hours * 60 + minutes + seconds / 60;
}

const loadPercent = computed(() => {
  if (!props.shift?.gioBatDau || !props.shift?.gioKetThuc || !preview.value?.taiViec) return 0;
  const shiftMinutes = minutesOfDay(props.shift.gioKetThuc) - minutesOfDay(props.shift.gioBatDau);
  const load = shiftMinutes > 0 ? Math.min(1, preview.value.taiViec.phutTrongCa / shiftMinutes) : 1;
  return Math.round(load * 100);
});

function optionLabel(candidate) {
  const score = Number.isInteger(candidate.diemGoiY) ? ` · ${candidate.diemGoiY}/100` : "";
  return candidate.tenNhanVien + score + (candidate.laGoiY ? " · Đề xuất" : "");
}
</script>
