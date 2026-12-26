<template>
  <div class="space-y-5" :aria-busy="loading">
    <div class="flex flex-wrap items-end justify-between gap-3">
      <div>
        <h2 class="font-heading text-xl font-black text-slate-900">Danh sách lưu trú</h2>
        <p class="muted text-sm">Phân nhóm phòng lưu trú theo tiến độ nhận/trả trong ngày {{ currentDay }}.</p>
      </div>
      <div class="flex flex-wrap items-center gap-2" role="group" aria-label="Nhóm lưu trú">
        <button
          v-for="group in groups"
          :key="group.key"
          type="button"
          class="btn !py-1.5 text-xs"
          :class="{ 'btn-primary': activeGroup === group.key }"
          :aria-pressed="activeGroup === group.key"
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

    <p v-if="statusNotice" role="status" data-testid="stay-status-notice" class="panel border-amber-200 bg-amber-50 text-sm text-amber-900">
      {{ statusNotice }}
    </p>

    <div
      v-if="activeGroup === 'QUA_HAN' && items.length"
      role="status"
      data-testid="overdue-physical-check-notice"
      class="panel border-amber-300 bg-amber-50 text-sm text-amber-900"
    >
      Có thú cưng lưu trú quá hạn ngày trả dự kiến — vui lòng kiểm tra phòng thực tế và liên hệ khách hàng trước khi thao tác.
    </div>

    <div class="flex flex-wrap items-center justify-between gap-2 text-xs text-stone-600">
      <p role="status" class="font-medium">
        Nhóm <strong>{{ currentGroupLabel }}</strong> · Tổng <strong>{{ pagination.tongSo }}</strong> lượt · Trang {{ pagination.trang }}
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
          {{ items.length }} / {{ pagination.tongSo }}
        </span>
      </div>

      <ul class="space-y-2">
        <li
          v-for="item in items"
          :key="`${item.maDon}-${item.maChiTietDon}`"
          :data-testid="`stay-row-${item.maChiTietDon}`"
          class="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-stone-200 bg-stone-50/70 px-3 py-2 text-sm"
        >
          <div class="space-y-0.5">
            <p class="font-semibold text-slate-900">
              {{ item.tenThuCung }}
              <span v-if="item.tenLoaiPhong" class="text-xs font-normal text-stone-500">· Đơn #{{ item.maDon }} · {{ item.tenLoaiPhong }}</span>
            </p>
            <p class="text-xs text-stone-600">
              {{ formatEnumLabel("PetCareState", item.trangThai) }}
              <span v-if="item.ngayNhan || item.ngayTra"> · {{ dateLabel(item.ngayNhan) }} → {{ dateLabel(item.ngayTra) }}</span>
              <span> · KTV: {{ item.tenNhanVienPhuTrach || "Chưa phân công" }}</span>
              <span v-if="item.quaHan" class="font-semibold text-rose-700"> · Quá hạn — kiểm tra phòng thực tế</span>
              <span v-if="item.choTraLai" class="font-semibold text-amber-700"> · Chờ trả lại</span>
            </p>
          </div>
          <button
            type="button"
            class="btn !py-1 !px-2.5 text-xs"
            :data-testid="`open-stay-${item.maChiTietDon}`"
            @click="emit('open-booking', { bookingId: item.maDon, petId: item.maChiTietDon, maDon: item.maDon, maChiTietDon: item.maChiTietDon })"
          >
            Mở chi tiết
          </button>
        </li>
      </ul>
    </section>
  </div>
</template>

<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { bookingService } from "@/services/api/bookingService";
import { useWorkspaceStore } from "@/stores/workspace";
import { dateLabel, localDate } from "@/utils/dates";
import { formatEnumLabel } from "@/utils/formatters";

const props = defineProps({
  today: { type: String, default: "" },
  pageSize: { type: Number, default: 20 },
  initialGroup: { type: String, default: "DANG_O" },
});
const emit = defineEmits(["open-booking"]);

const store = useWorkspaceStore();
const groups = [
  { key: "DANG_O", label: "Đang ở" },
  { key: "NHAN_HOM_NAY", label: "Nhận hôm nay" },
  { key: "TRA_HOM_NAY", label: "Trả hôm nay" },
  { key: "QUA_HAN", label: "Quá hạn" },
];

const validKeys = new Set(groups.map((g) => g.key));
const activeGroup = ref(validKeys.has(props.initialGroup) ? props.initialGroup : "DANG_O");
const loading = ref(false);
const error = ref("");
const errorCode = ref("");
const statusNotice = ref("");
const items = ref([]);
const pagination = ref({ trang: 1, kichThuocTrang: props.pageSize, tongSo: 0 });
let sequence = 0;

const currentDay = computed(() => props.today || localDate(new Date()));
const currentGroupLabel = computed(
  () => groups.find((g) => g.key === activeGroup.value)?.label ?? activeGroup.value,
);

watch(
  () => props.initialGroup,
  (next) => {
    if (validKeys.has(next) && next !== activeGroup.value) {
      activeGroup.value = next;
      load({ nhom: next, trang: 1 });
    }
  },
);

watch(
  () => store.scopeEpoch,
  () => {
    sequence++;
    items.value = [];
    error.value = "";
    errorCode.value = "";
    statusNotice.value = "";
    pagination.value = { trang: 1, kichThuocTrang: props.pageSize, tongSo: 0 };
    loading.value = false;
  },
  { flush: "sync" },
);

async function selectGroup(key) {
  if (!validKeys.has(key)) return;
  activeGroup.value = key;
  statusNotice.value = "";
  await load({ trang: 1, nhom: key });
}

async function load(query = {}) {
  const current = ++sequence;
  loading.value = true;
  error.value = "";
  errorCode.value = "";
  if (!query.preserveNotice) statusNotice.value = "";
  try {
    const trang = query.trang ?? pagination.value.trang;
    const kichThuocTrang = query.kichThuocTrang ?? pagination.value.kichThuocTrang;
    const nhom = query.nhom ?? activeGroup.value;
    const res = await bookingService.getHotelStays({ nhom, trang, kichThuocTrang });
    if (current !== sequence) return null;
    if (res?.success === false) throw res;
    const data = res?.data ?? {};
    const list = Array.isArray(data.items) ? data.items : [];
    const total = Number.isFinite(data.tongSo) ? data.tongSo : list.length;
    const resolvedTrang = data.trang ?? trang;
    const resolvedSize = data.kichThuocTrang ?? kichThuocTrang;

    if (!list.length && resolvedTrang > 1 && total > 0 && !query._steppedBack) {
      const targetPage = Math.max(1, Math.ceil(total / Math.max(1, resolvedSize)));
      if (targetPage < resolvedTrang) {
        return load({ nhom, trang: targetPage, kichThuocTrang: resolvedSize, checkPetId: query.checkPetId, preserveNotice: true, _steppedBack: true });
      }
    }

    items.value = list;
    pagination.value = {
      trang: resolvedTrang,
      kichThuocTrang: resolvedSize,
      tongSo: total,
    };

    if (query.checkPetId != null && !list.some((item) => item.maChiTietDon === query.checkPetId)) {
      statusNotice.value = "Thú cưng vừa cập nhật đã rời khỏi nhóm lọc lưu trú hiện tại.";
    }
    return list;
  } catch (e) {
    if (current !== sequence) return null;
    errorCode.value = e?.errorCode || (e?.status === 403 ? "FORBIDDEN" : "");
    error.value = e?.message || "Không thể tải danh sách lưu trú.";
    items.value = [];
    return null;
  } finally {
    if (current === sequence) loading.value = false;
  }
}

function refresh(options = {}) {
  return load({ preserveNotice: false, ...options });
}

defineExpose({ load, refresh });
onMounted(() => load());
</script>
