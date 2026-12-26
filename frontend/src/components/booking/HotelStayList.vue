<template>
  <div class="space-y-5" :aria-busy="loading">
    <div class="flex flex-wrap items-end justify-between gap-3">
      <div>
        <h2 class="font-heading text-xl font-black text-slate-900">Danh sách lưu trú</h2>
        <p class="muted text-sm">Phân nhóm phòng lưu trú theo tiến độ nhận/trả trong ngày {{ currentDay }}.</p>
      </div>
      <div class="flex flex-wrap items-center gap-2">
        <button
          v-for="group in groups"
          :key="group.key"
          type="button"
          class="btn !py-1.5 text-xs"
          :class="{ 'btn-primary': activeGroup === group.key }"
          :data-testid="`filter-${group.key}`"
          :disabled="loading"
          @click="selectGroup(group.key)"
        >
          {{ group.label }}
        </button>
        <button type="button" class="btn !py-1.5 text-xs" :disabled="loading" @click="load()">
          Tải lại
        </button>
      </div>
    </div>

    <div v-if="error" role="alert" class="panel border-rose-200 bg-rose-50 text-sm text-rose-800">
      <p class="font-semibold">{{ errorCode === "FORBIDDEN" ? "Không có quyền truy cập (403)" : "Lỗi tải lưu trú" }}</p>
      <p>{{ error }}</p>
    </div>

    <div class="flex flex-wrap items-center justify-between gap-2 text-xs text-stone-600">
      <p role="status" class="font-medium">
        Tổng <strong>{{ pagination.tongSo }}</strong> lượt · Trang {{ pagination.trang }}
      </p>
      <div class="flex items-center gap-2">
        <button
          type="button"
          class="btn !py-1 !px-2.5 text-xs"
          data-testid="stay-prev-page"
          :disabled="loading || pagination.trang <= 1"
          @click="load({ trang: pagination.trang - 1 })"
        >
          Trang trước
        </button>
        <button
          type="button"
          class="btn !py-1 !px-2.5 text-xs"
          data-testid="stay-next-page"
          :disabled="loading || pagination.trang * pagination.kichThuocTrang >= pagination.tongSo"
          @click="load({ trang: pagination.trang + 1 })"
        >
          Trang sau
        </button>
      </div>
    </div>

    <p v-if="loading && !items.length" role="status" class="panel text-sm text-stone-600">
      Đang tải danh sách lưu trú…
    </p>

    <p v-else-if="!items.length && !error" role="status" class="panel text-sm text-stone-600">
      Không có lượt lưu trú nào trong nhóm này.
    </p>

    <section
      v-else
      :data-testid="`stay-group-${activeGroup}`"
      class="panel space-y-3"
    >
      <div class="flex items-center justify-between border-b border-stone-200 pb-2">
        <h3 class="text-sm font-bold text-slate-900">{{ currentGroupLabel }}</h3>
        <span class="rounded-full bg-stone-100 px-2.5 py-0.5 text-xs font-semibold text-stone-700">
          {{ pagination.tongSo }}
        </span>
      </div>

      <ul class="space-y-2">
        <li
          v-for="item in items"
          :key="item.maChiTietDon"
          class="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-stone-200 bg-stone-50/70 px-3 py-2 text-sm"
        >
          <div class="space-y-0.5">
            <p class="font-semibold text-slate-900">
              {{ item.tenThuCung }}
              <span v-if="item.tenLoaiPhong" class="text-xs font-normal text-stone-500">· {{ item.tenLoaiPhong }}</span>
            </p>
            <p class="text-xs text-stone-600">
              {{ formatEnumLabel("PetCareState", item.trangThai) }}
              <span v-if="item.ngayNhan || item.ngayTra"> · {{ item.ngayNhan }} → {{ item.ngayTra }}</span>
              <span> · KTV: {{ item.tenNhanVienPhuTrach || "Chưa phân công" }}</span>
              <span v-if="item.quaHan" class="font-semibold text-rose-700"> · Quá hạn</span>
              <span v-if="item.choTraLai" class="font-semibold text-amber-700"> · Chờ trả lại</span>
            </p>
          </div>
          <button
            type="button"
            class="btn !py-1 !px-2.5 text-xs"
            :data-testid="`open-stay-${item.maChiTietDon}`"
            @click="emit('open-booking', { bookingId: item.maDon, petId: item.maChiTietDon })"
          >
            Mở chi tiết
          </button>
        </li>
      </ul>
    </section>
  </div>
</template>

<script setup>
import { computed, onMounted, ref } from "vue";
import { bookingService } from "@/services/api/bookingService";
import { localDate } from "@/utils/dates";
import { formatEnumLabel } from "@/utils/formatters";

const props = defineProps({
  today: { type: String, default: "" },
  pageSize: { type: Number, default: 20 },
  initialGroup: { type: String, default: "DANG_O" },
});
const emit = defineEmits(["open-booking"]);

const groups = [
  { key: "NHAN_HOM_NAY", label: "Nhận hôm nay" },
  { key: "DANG_O", label: "Đang ở" },
  { key: "TRA_HOM_NAY", label: "Trả hôm nay" },
  { key: "QUA_HAN", label: "Quá hạn" },
];

const validKeys = new Set(groups.map((g) => g.key));
const activeGroup = ref(validKeys.has(props.initialGroup) ? props.initialGroup : "DANG_O");
const loading = ref(false);
const error = ref("");
const errorCode = ref("");
const items = ref([]);
const pagination = ref({ trang: 1, kichThuocTrang: props.pageSize, tongSo: 0 });

const currentDay = computed(() => props.today || localDate(new Date()));
const currentGroupLabel = computed(
  () => groups.find((g) => g.key === activeGroup.value)?.label ?? activeGroup.value,
);

async function selectGroup(key) {
  if (!validKeys.has(key)) return;
  activeGroup.value = key;
  await load({ trang: 1, nhom: key });
}

async function load(query = {}) {
  loading.value = true;
  error.value = "";
  errorCode.value = "";
  try {
    const trang = query.trang ?? pagination.value.trang;
    const kichThuocTrang = query.kichThuocTrang ?? pagination.value.kichThuocTrang;
    const nhom = query.nhom ?? activeGroup.value;
    const res = await bookingService.getHotelStays({ nhom, trang, kichThuocTrang });
    if (res?.success === false) throw res;
    const data = res?.data ?? {};
    items.value = Array.isArray(data.items) ? data.items : [];
    pagination.value = {
      trang: data.trang ?? trang,
      kichThuocTrang: data.kichThuocTrang ?? kichThuocTrang,
      tongSo: data.tongSo ?? items.value.length,
    };
  } catch (e) {
    errorCode.value = e?.errorCode || (e?.status === 403 ? "FORBIDDEN" : "");
    error.value = e?.message || "Không thể tải danh sách lưu trú.";
    items.value = [];
  } finally {
    loading.value = false;
  }
}

onMounted(() => load());
</script>
