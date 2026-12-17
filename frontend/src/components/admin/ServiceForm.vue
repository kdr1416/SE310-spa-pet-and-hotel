<template>
  <form class="panel space-y-4" aria-label="Form dịch vụ" novalidate @submit.prevent="submit">
    <h2>{{ service ? `Sửa dịch vụ: ${service.tenDichVu}` : "Thêm dịch vụ" }}</h2>
    <div class="grid gap-3 sm:grid-cols-2">
      <div class="space-y-1">
        <label :for="ids.ten" class="label">Tên dịch vụ</label>
        <input :id="ids.ten" v-model="form.tenDichVu" class="field w-full" maxlength="150" :disabled="locked"
          :aria-invalid="err('tenDichVu') ? 'true' : undefined" :aria-describedby="err('tenDichVu') ? `${ids.ten}-err` : undefined" />
        <p v-if="err('tenDichVu')" :id="`${ids.ten}-err`" class="error text-sm">{{ err("tenDichVu") }}</p>
      </div>
      <div v-if="!service" class="space-y-1">
        <label :for="ids.loai" class="label">Loại dịch vụ</label>
        <input :id="ids.loai" v-model="form.loaiDichVu" class="field w-full" maxlength="40" :disabled="locked"
          :aria-invalid="err('loaiDichVu') ? 'true' : undefined" :aria-describedby="err('loaiDichVu') ? `${ids.loai}-err` : undefined" />
        <p v-if="err('loaiDichVu')" :id="`${ids.loai}-err`" class="error text-sm">{{ err("loaiDichVu") }}</p>
      </div>
      <div class="space-y-1">
        <label :for="ids.phut" class="label">Thời lượng (phút)</label>
        <input :id="ids.phut" v-model.number="form.thoiLuongPhut" class="field w-full" type="number" min="1" :disabled="locked"
          :aria-invalid="err('thoiLuongPhut') ? 'true' : undefined" :aria-describedby="err('thoiLuongPhut') ? `${ids.phut}-err` : undefined" />
        <p v-if="err('thoiLuongPhut')" :id="`${ids.phut}-err`" class="error text-sm">{{ err("thoiLuongPhut") }}</p>
      </div>
      <label class="label flex items-center gap-2">
        <input v-model="form.yeuCauTiemChung" type="checkbox" :disabled="locked" />
        Yêu cầu tiêm chủng
      </label>
    </div>
    <SizePriceInputs v-model="form.bangGia" :disabled="locked" :invalid="invalidSizes" />
    <p v-if="err('bangGia')" class="error text-sm">{{ err("bangGia") }}</p>
    <div class="space-y-1">
      <label :for="ids.moTa" class="label">Mô tả</label>
      <textarea :id="ids.moTa" v-model="form.moTa" class="field w-full" rows="2" maxlength="2000" :disabled="locked"
        :aria-invalid="err('moTa') ? 'true' : undefined" :aria-describedby="err('moTa') ? `${ids.moTa}-err` : undefined" />
      <p v-if="err('moTa')" :id="`${ids.moTa}-err`" class="error text-sm">{{ err("moTa") }}</p>
    </div>
    <p v-if="notice" role="status" class="muted text-sm">{{ notice }}</p>
    <div class="flex justify-end gap-2">
      <button type="button" class="btn" :disabled="busy" @click="$emit('cancel')">Hủy</button>
      <button v-if="locked" type="button" class="btn-primary" :disabled="busy" @click="$emit('retry')">Thử lại</button>
      <button v-else type="submit" class="btn-primary" :disabled="busy">{{ busy ? "Đang lưu…" : "Lưu" }}</button>
    </div>
  </form>
</template>

<script setup>
import { computed, reactive, ref, useId } from "vue";
import SizePriceInputs from "./SizePriceInputs.vue";

const SIZES = ["S", "M", "L", "XL"];
const props = defineProps({
  service: { type: Object, default: null },
  busy: { type: Boolean, default: false },
  // Server field errors ({ field: message }); `locked` freezes inputs while a command outcome is uncertain.
  errors: { type: Object, default: () => ({}) },
  locked: { type: Boolean, default: false },
});
const emit = defineEmits(["submit", "cancel", "retry"]);

const ids = { ten: useId(), loai: useId(), phut: useId(), moTa: useId() };
const initial = props.service;
const form = reactive({
  tenDichVu: initial?.tenDichVu ?? "",
  loaiDichVu: initial?.loaiDichVu ?? "",
  thoiLuongPhut: initial?.thoiLuongPhut ?? null,
  yeuCauTiemChung: initial?.yeuCauTiemChung ?? false,
  bangGia: SIZES.map((maSize) => ({ maSize, donGia: initial?.bangGia.find((p) => p.maSize === maSize)?.donGia ?? null })),
  moTa: initial?.moTa ?? "",
});
const localErrors = ref({});
const notice = ref("");

const err = (field) => localErrors.value[field] || props.errors[field] || "";
const invalidSizes = computed(() => {
  if (!localErrors.value.bangGia && !props.errors.bangGia) return [];
  return form.bangGia.filter((p) => !(p.donGia >= 0 && p.donGia !== null)).map((p) => p.maSize);
});

function validate() {
  const errors = {};
  if (!form.tenDichVu.trim()) errors.tenDichVu = "Nhập tên dịch vụ.";
  if (!props.service && !form.loaiDichVu.trim()) errors.loaiDichVu = "Nhập loại dịch vụ.";
  if (!(Number.isInteger(form.thoiLuongPhut) && form.thoiLuongPhut > 0)) errors.thoiLuongPhut = "Thời lượng phải lớn hơn 0.";
  if (form.bangGia.some((p) => p.donGia === null || !(p.donGia >= 0))) errors.bangGia = "Nhập đủ giá cho cả 4 size.";
  localErrors.value = errors;
  return Object.keys(errors).length === 0;
}

const samePrices = (a, b) => SIZES.every((size) => a.find((p) => p.maSize === size)?.donGia === b.find((p) => p.maSize === size)?.donGia);

function submit() {
  notice.value = "";
  if (!validate()) return;
  const moTa = form.moTa.trim();
  if (!props.service) {
    emit("submit", {
      tenDichVu: form.tenDichVu.trim(), loaiDichVu: form.loaiDichVu.trim(), thoiLuongPhut: form.thoiLuongPhut,
      yeuCauTiemChung: form.yeuCauTiemChung, bangGia: form.bangGia.map((p) => ({ ...p })),
      ...(moTa ? { moTa } : {}), dangHoatDong: true, // create DTO rejects explicit null moTa
    });
    return;
  }
  // PATCH: only changed fields, never null (the backend rejects explicit nulls).
  const changes = {};
  if (form.tenDichVu.trim() !== props.service.tenDichVu) changes.tenDichVu = form.tenDichVu.trim();
  if (form.thoiLuongPhut !== props.service.thoiLuongPhut) changes.thoiLuongPhut = form.thoiLuongPhut;
  if (form.yeuCauTiemChung !== props.service.yeuCauTiemChung) changes.yeuCauTiemChung = form.yeuCauTiemChung;
  if (!samePrices(form.bangGia, props.service.bangGia)) changes.bangGia = form.bangGia.map((p) => ({ ...p }));
  if (moTa !== (props.service.moTa ?? "")) changes.moTa = moTa;
  if (!Object.keys(changes).length) {
    notice.value = "Chưa có thay đổi nào để lưu.";
    return;
  }
  emit("submit", changes);
}
</script>
