<template>
  <article
    class="group flex flex-col justify-between rounded-2xl border border-app-border bg-white p-4 shadow-2xs transition-all hover:border-primary-300 hover:shadow-warm-sm"
    :data-testid="`care-card-${pet.maChiTietDon}`"
  >
    <div class="space-y-3">
      <!-- Hàng 1: Tên pet + Loài + Size + Trạng thái -->
      <div class="flex flex-wrap items-start justify-between gap-2">
        <div class="min-w-0">
          <div class="flex flex-wrap items-center gap-1.5">
            <h3 class="truncate font-heading text-base font-extrabold text-slate-900">
              {{ pet.tenThuCung }}
            </h3>
            <StatusBadge
              v-if="pet.loaiPet"
              domain="PetType"
              :value="pet.loaiPet"
              :show-dot="false"
            />
            <StatusBadge
              v-if="pet.sizeChot || pet.sizeThucTe"
              domain="SizeBand"
              :value="pet.sizeChot || pet.sizeThucTe"
              :show-dot="false"
            />
          </div>
          <p class="mt-0.5 text-xs text-stone-500">
            <span v-if="customerDisplay">{{ customerDisplay }}</span>
            <span v-if="customerDisplay && pet.canNangChot"> · </span>
            <span v-if="pet.canNangChot">{{ pet.canNangChot }} kg</span>
          </p>
        </div>
        <StatusBadge domain="PetCareState" :value="pet.trangThai" />
      </div>

      <!-- Cảnh báo khách hàng rủi ro (M2 - R5.2) -->
      <div
        v-if="pet.canhBao && pet.canhBao.muc && pet.canhBao.muc !== 'NONE'"
        class="flex flex-wrap items-center gap-2 rounded-xl border border-amber-200 bg-amber-50/80 px-2.5 py-1.5 text-xs text-amber-900"
      >
        <StatusBadge domain="CustomerRiskLevel" :value="pet.canhBao.muc" />
        <span v-if="pet.canhBao.lyDo" class="line-clamp-1 font-medium">
          {{ pet.canhBao.lyDo }}
        </span>
      </div>

      <!-- Dị ứng hồ sơ (E38) -->
      <p
        data-testid="care-allergy-note"
        class="rounded-xl border border-amber-200 bg-amber-50/60 px-2.5 py-1.5 text-xs text-amber-900"
      >
        <strong>Dị ứng:</strong> {{ allergyNote }}
      </p>

      <!-- Sức khỏe lúc tiếp nhận (E38) -->
      <p
        v-if="healthNote"
        data-testid="care-health-note"
        class="rounded-xl border border-rose-200 bg-rose-50 px-2.5 py-1.5 text-xs text-rose-900"
      >
        <strong>Lưu ý sức khỏe:</strong> {{ healthNote }}
      </p>

      <!-- Danh sách dịch vụ dạng chip màu + chữ theo loại Spa / Combo / Hotel -->
      <div class="flex flex-wrap gap-1.5">
        <span
          v-for="(svc, idx) in serviceChips"
          :key="idx"
          class="inline-flex items-center gap-1 rounded-lg border px-2 py-0.5 text-xs font-semibold"
          :class="svc.chipClass"
        >
          <span>{{ svc.typeLabel }}:</span>
          <span class="font-medium">{{ svc.name }}</span>
        </span>
        <span
          v-if="roomLabel"
          class="inline-flex items-center gap-1 rounded-lg border border-indigo-200 bg-indigo-50 px-2 py-0.5 text-xs font-semibold text-indigo-800"
        >
          <span>Hotel:</span>
          <span class="font-medium">{{ roomLabel }}</span>
        </span>
      </div>

      <!-- Thông tin ca, người phụ trách, ngày trả Hotel và đếm ngược MocCuoiCa -->
      <div class="space-y-1 rounded-xl bg-stone-50 px-3 py-2 text-xs text-stone-600">
        <div v-if="shiftDisplay" class="flex items-center justify-between gap-2">
          <span class="font-medium text-stone-500">Ca thực hiện:</span>
          <span class="font-semibold text-slate-800">{{ shiftDisplay }}</span>
        </div>
        <div v-if="pet.ngayTraHotel" data-testid="care-hotel-checkout" class="flex items-center justify-between gap-2">
          <span class="font-medium text-stone-500">Ngày trả phòng:</span>
          <span class="font-semibold text-slate-800">{{ dateLabel(pet.ngayTraHotel) }}</span>
        </div>
        <div class="flex items-center justify-between gap-2">
          <span class="font-medium text-stone-500">Phụ trách:</span>
          <span class="font-semibold text-slate-800">
            {{ pet.tenNhanVienPhuTrach || "Chưa phân công" }}
          </span>
        </div>
        <div v-if="deadlineInfo" class="flex items-center justify-between gap-2">
          <span class="font-medium text-stone-500">Hạn cuối ca:</span>
          <span class="font-semibold" :class="deadlineInfo.urgentClass">
            {{ deadlineInfo.text }}
          </span>
        </div>
      </div>
    </div>

    <div class="mt-3 pt-2 border-t border-stone-100">
      <button
        type="button"
        class="btn w-full justify-center text-xs font-bold"
        :class="selected ? '!border-primary-500 !bg-primary-50 !text-primary-900' : ''"
        :data-testid="`open-${pet.maChiTietDon}`"
        :disabled="disabled"
        @click="$emit('select', pet)"
      >
        {{ selected ? "Đang xem chi tiết" : "Mở công việc" }}
      </button>
    </div>
  </article>
</template>

<script setup>
import { computed } from "vue";
import StatusBadge from "@/components/shared/StatusBadge.vue";
import { dateLabel } from "@/utils/dates";
import { formatTime } from "@/utils/formatters";

const props = defineProps({
  pet: { type: Object, required: true },
  selected: { type: Boolean, default: false },
  disabled: { type: Boolean, default: false },
  nowMs: { type: Number, default: () => Date.now() },
});

defineEmits(["select"]);

const customerDisplay = computed(() => {
  const name = props.pet.tenKhachHang || "";
  const digits = String(props.pet.soDienThoaiCuoi4 || "").replace(/\D/g, "");
  const tail = digits.length === 4 ? `••${digits}` : "";
  if (name && tail) return `${name} (${tail})`;
  return name || tail || "";
});

const serviceChips = computed(() => {
  const list = Array.isArray(props.pet.dichVu) ? props.pet.dichVu : [];
  return list
    .filter((s) => s.trangThai !== "HUY")
    .map((s) => {
      const isCombo = Boolean(s.maCombo) || (Array.isArray(s.thanhPhan) && s.thanhPhan.length > 0);
      return {
        typeLabel: isCombo ? "Combo" : "Spa",
        name: s.tenDichVu || "Dịch vụ chăm sóc",
        chipClass: isCombo
          ? "border-purple-200 bg-purple-50 text-purple-800"
          : "border-sky-200 bg-sky-50 text-sky-800",
      };
    });
});

const allergyNote = computed(() => props.pet.ghiChuDiUng?.trim() || "Chưa ghi nhận");
const healthNote = computed(
  () =>
    props.pet.ghiChuSucKhoe?.trim() ||
    props.pet.nhatKy?.find((log) => log.loaiNhatKy === "CHECK_IN")?.ghiChu?.trim() ||
    "",
);
const roomLabel = computed(() => {
  if (props.pet.tenLoaiPhong) return props.pet.tenLoaiPhong;
  if (props.pet.maLoaiPhong) return "Phòng lưu trú";
  return "";
});

const shiftDisplay = computed(() => {
  const name = props.pet.tenCa || "";
  const start = props.pet.gioBatDauCa ? formatTime(props.pet.gioBatDauCa) : "";
  const end = props.pet.gioKetThucCa ? formatTime(props.pet.gioKetThucCa) : "";
  const range = start && end ? `${start}–${end}` : "";
  if (name && range) return `${name} (${range})`;
  return name || range || "";
});

function formatDuration(mins) {
  const days = Math.floor(mins / 1440);
  const hours = Math.floor((mins % 1440) / 60);
  const rem = mins % 60;
  if (days > 0) return hours > 0 ? `${days} ngày ${hours} giờ` : `${days} ngày`;
  if (hours > 0) return rem > 0 ? `${hours} giờ ${rem} phút` : `${hours} giờ`;
  return `${mins} phút`;
}

const deadlineInfo = computed(() => {
  if (!props.pet.mocCuoiCa) return null;
  const targetMs = Date.parse(props.pet.mocCuoiCa);
  if (Number.isNaN(targetMs)) return null;
  const diffMins = Math.round((targetMs - props.nowMs) / 60000);
  if (diffMins < 0) {
    return {
      text: `Quá hạn ${formatDuration(Math.abs(diffMins))}`,
      urgentClass: "text-rose-700",
    };
  }
  if (diffMins <= 30) {
    return {
      text: `Còn ${formatDuration(diffMins)}`,
      urgentClass: "text-amber-700",
    };
  }
  return {
    text: `Còn ${formatDuration(diffMins)}`,
    urgentClass: "text-emerald-700",
  };
});
</script>