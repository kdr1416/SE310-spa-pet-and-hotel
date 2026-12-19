<template>
  <form class="panel space-y-4" aria-label="Form combo" novalidate @submit.prevent="submit">
    <h2>{{ combo ? `Sửa combo: ${combo.tenCombo}` : "Thêm combo" }}</h2>
    <div class="space-y-1">
      <label :for="ids.ten" class="label">Tên combo</label>
      <input :id="ids.ten" v-model="form.tenCombo" class="field w-full" maxlength="150" :disabled="locked"
        :aria-invalid="err('tenCombo') ? 'true' : undefined" :aria-describedby="err('tenCombo') ? `${ids.ten}-err` : undefined" />
      <p v-if="err('tenCombo')" :id="`${ids.ten}-err`" class="error text-sm">{{ err("tenCombo") }}</p>
    </div>

    <fieldset class="space-y-2" :aria-describedby="err('maDichVu') ? `${ids.ten}-svc-err` : undefined">
      <legend class="label">Dịch vụ trong combo (chỉ dịch vụ đang bán)</legend>
      <div data-testid="combo-services" class="grid gap-1 sm:grid-cols-2">
        <label v-for="service in activeServices" :key="service.maDichVu" class="flex items-center gap-2 text-sm">
          <input v-model="form.maDichVu" type="checkbox" :value="service.maDichVu" :disabled="locked" />
          {{ service.tenDichVu }}
        </label>
      </div>
      <div v-if="inactiveSelected.length" role="alert" class="rounded-xl border border-amber-200 bg-amber-50 p-3 text-sm text-amber-900">
        <p>Combo đang chứa dịch vụ đã tắt. Gỡ các dịch vụ này trước khi lưu.</p>
        <ul class="mt-2 space-y-1">
          <li v-for="service in inactiveSelected" :key="service.maDichVu" class="flex items-center justify-between gap-2">
            <span>{{ service.tenDichVu }}</span>
            <button type="button" class="btn" :disabled="locked" @click="remove(service.maDichVu)">Gỡ</button>
          </li>
        </ul>
      </div>
      <p v-if="err('maDichVu')" :id="`${ids.ten}-svc-err`" class="error text-sm">{{ err("maDichVu") }}</p>
    </fieldset>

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
      <button v-else type="submit" class="btn-primary" :disabled="busy || inactiveSelected.length > 0">{{ busy ? "Đang lưu…" : "Lưu" }}</button>
    </div>
  </form>
</template>

<script setup>
import { computed, reactive, ref, useId } from "vue";
import SizePriceInputs from "./SizePriceInputs.vue";

const SIZES = ["S", "M", "L", "XL"];
const MAX_SERVICES = 50;
const props = defineProps({
  combo: { type: Object, default: null },
  services: { type: Array, default: () => [] },
  busy: { type: Boolean, default: false },
  errors: { type: Object, default: () => ({}) },
  locked: { type: Boolean, default: false },
});
const emit = defineEmits(["submit", "cancel", "retry"]);

const ids = { ten: useId(), moTa: useId() };
const initial = props.combo;
const initialIds = (initial?.thanhPhan ?? []).map((s) => s.maDichVu);
const form = reactive({
  tenCombo: initial?.tenCombo ?? "",
  maDichVu: [...initialIds],
  bangGia: SIZES.map((maSize) => ({ maSize, donGia: initial?.bangGia.find((p) => p.maSize === maSize)?.donGia ?? null })),
  moTa: initial?.moTa ?? "",
});
const localErrors = ref({});
const notice = ref("");

const activeServices = computed(() => props.services.filter((s) => s.dangHoatDong));
// Components that are no longer sellable: from the catalog, or from the combo itself for a service missing in the catalog.
const inactiveSelected = computed(() =>
  form.maDichVu
    .filter((id) => !activeServices.value.some((s) => s.maDichVu === id))
    .map((id) => props.services.find((s) => s.maDichVu === id) ?? initial?.thanhPhan.find((s) => s.maDichVu === id) ?? { maDichVu: id, tenDichVu: `#${id}` }),
);

const err = (field) => localErrors.value[field] || props.errors[field] || "";
const invalidSizes = computed(() => {
  if (!localErrors.value.bangGia && !props.errors.bangGia) return [];
  return form.bangGia.filter((p) => p.donGia === null || !(p.donGia >= 0)).map((p) => p.maSize);
});

function remove(id) {
  form.maDichVu = form.maDichVu.filter((x) => x !== id);
}

function validate() {
  const errors = {};
  if (!form.tenCombo.trim()) errors.tenCombo = "Nhập tên combo.";
  if (form.maDichVu.length < 1 || form.maDichVu.length > MAX_SERVICES) errors.maDichVu = `Chọn từ 1 đến ${MAX_SERVICES} dịch vụ.`;
  if (form.bangGia.some((p) => p.donGia === null || !(p.donGia >= 0))) errors.bangGia = "Nhập đủ giá cho cả 4 size.";
  localErrors.value = errors;
  return Object.keys(errors).length === 0;
}

const sameIds = (a, b) => a.length === b.length && [...a].sort((x, y) => x - y).every((id, i) => id === [...b].sort((x, y) => x - y)[i]);
const samePrices = (a, b) => SIZES.every((size) => a.find((p) => p.maSize === size)?.donGia === b.find((p) => p.maSize === size)?.donGia);

function submit() {
  notice.value = "";
  if (inactiveSelected.value.length || !validate()) return;
  const moTa = form.moTa.trim();
  const maDichVu = [...form.maDichVu];
  if (!props.combo) {
    emit("submit", {
      tenCombo: form.tenCombo.trim(), maDichVu, bangGia: form.bangGia.map((p) => ({ ...p })),
      ...(moTa ? { moTa } : {}), dangHoatDong: true, // create DTO rejects explicit null moTa
    });
    return;
  }
  const changes = {};
  if (form.tenCombo.trim() !== props.combo.tenCombo) changes.tenCombo = form.tenCombo.trim();
  if (!sameIds(maDichVu, initialIds)) changes.maDichVu = maDichVu;
  if (!samePrices(form.bangGia, props.combo.bangGia)) changes.bangGia = form.bangGia.map((p) => ({ ...p }));
  if (moTa !== (props.combo.moTa ?? "")) changes.moTa = moTa;
  if (!Object.keys(changes).length) {
    notice.value = "Chưa có thay đổi nào để lưu.";
    return;
  }
  emit("submit", changes);
}
</script>
