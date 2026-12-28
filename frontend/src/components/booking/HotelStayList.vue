<template>
  <div class="min-w-0 space-y-4" :aria-busy="loading">
    <div class="flex flex-wrap items-center justify-between gap-3">
      <div class="flex flex-wrap items-center gap-2" role="group" aria-label="Nhóm lưu trú">
        <button
          v-for="group in groups"
          :key="group.key"
          type="button"
          class="inline-flex min-h-11 items-center gap-1.5 rounded-xl border px-3 py-2 text-sm font-semibold transition-colors duration-150"
          :class="
            activeGroup === group.key
              ? 'border-primary-500 bg-primary-50 text-primary-700'
              : 'border-app-border bg-app-surface text-stone-700 hover:border-primary-300 hover:bg-app-subtle'
          "
          :aria-pressed="activeGroup === group.key"
          :data-testid="`filter-${group.key}`"
          @click="selectGroup(group.key)"
        >
          <span>{{ group.label }}</span>
          <span
            :data-testid="`stay-count-${group.key}`"
            class="tabular-nums text-xs font-bold"
            :class="activeGroup === group.key ? 'text-primary-700' : 'text-stone-500'"
          >
            {{ groupCounts[group.key] == null ? "–" : groupCounts[group.key] }}
          </span>
        </button>
      </div>

      <button type="button" class="btn" :disabled="loading" @click="load()">
        Tải lại
      </button>
    </div>

    <div v-if="error" role="alert" class="error space-y-1">
      <p class="font-semibold">{{ errorCode === "FORBIDDEN" ? "Không có quyền truy cập (403)" : "Lỗi tải lưu trú" }}</p>
      <p>{{ error }}</p>
    </div>

    <p v-if="statusNotice" role="status" data-testid="stay-status-notice" class="rounded-xl border border-amber-200 bg-pastel-amber px-4 py-3 text-sm font-semibold text-amber-900">
      {{ statusNotice }}
    </p>

    <div
      v-if="activeGroup === 'QUA_HAN' && items.length"
      role="status"
      data-testid="overdue-physical-check-notice"
      class="rounded-xl border border-amber-200 bg-pastel-amber px-4 py-3 text-sm font-semibold text-amber-900"
    >
      Có thú cưng lưu trú quá hạn ngày trả dự kiến — vui lòng kiểm tra phòng thực tế và liên hệ khách hàng trước khi thao tác.
    </div>

    <div class="flex flex-wrap items-center justify-between gap-2 text-xs text-stone-600">
      <p role="status" class="font-medium">
        Nhóm <strong>{{ currentGroupLabel }}</strong> · Tổng <strong class="tabular-nums">{{ pagination.tongSo }}</strong> lượt · Trang {{ pagination.trang }}
      </p>
      <div class="flex items-center gap-2">
        <button
          type="button"
          class="btn text-xs"
          data-testid="stay-prev-page"
          :disabled="loading || pagination.trang <= 1"
          @click="load({ trang: pagination.trang - 1, skipOtherCounts: true })"
        >
          Trang trước
        </button>
        <button
          type="button"
          class="btn text-xs"
          data-testid="stay-next-page"
          :disabled="loading || pagination.trang * pagination.kichThuocTrang >= pagination.tongSo"
          @click="load({ trang: pagination.trang + 1, skipOtherCounts: true })"
        >
          Trang sau
        </button>
      </div>
    </div>

    <LoadingState v-if="loading && !items.length" message="Đang tải danh sách lưu trú…" />

    <p v-else-if="!items.length && !error" role="status" class="rounded-2xl border border-dashed border-app-border bg-app-subtle px-6 py-10 text-center text-sm font-medium text-stone-600">
      Không có lượt lưu trú nào trong nhóm này.
    </p>

    <section
      v-else
      :data-testid="`stay-group-${activeGroup}`"
      class="panel space-y-3"
    >
      <div class="flex items-center justify-between border-b border-app-border pb-2.5">
        <h3 class="text-base font-extrabold text-slate-900">{{ currentGroupLabel }}</h3>
        <span class="rounded-full border border-app-border bg-app-subtle px-2.5 py-0.5 text-xs font-bold tabular-nums text-stone-700">
          {{ items.length }} / {{ pagination.tongSo }}
        </span>
      </div>

      <ul class="space-y-3">
        <li
          v-for="item in items"
          :key="`${item.maDon}-${item.maChiTietDon}`"
          :data-testid="`stay-row-${item.maChiTietDon}`"
          class="space-y-2.5 rounded-2xl border border-app-border bg-app-subtle p-4 text-sm"
        >
          <div class="flex flex-wrap items-start justify-between gap-3">
            <div class="min-w-0 flex-1 space-y-1">
              <div class="flex flex-wrap items-center gap-2">
                <strong class="break-words text-base font-extrabold text-slate-900">{{ item.tenThuCung }}</strong>
                <span
                  v-if="item.trangThai === 'READY'"
                  class="inline-flex items-center rounded-full border border-emerald-200 bg-pastel-emerald px-2.5 py-0.5 text-xs font-bold text-emerald-800"
                >
                  Sẵn sàng đón
                </span>
                <span
                  v-else
                  class="text-xs font-semibold text-stone-600"
                >
                  {{ formatEnumLabel("PetCareState", item.trangThai) }}
                </span>
                <span v-if="item.choTraLai" class="text-xs font-bold text-amber-800">· Chờ trả lại</span>
              </div>

              <p v-if="item.tenKhachHang || item.soDienThoai" class="flex flex-wrap items-center gap-x-2 gap-y-0.5 text-sm text-slate-700">
                <span v-if="item.tenKhachHang" class="break-words font-semibold text-slate-900">{{ item.tenKhachHang }}</span>
                <a
                  v-if="item.soDienThoai"
                  :href="`tel:${item.soDienThoai}`"
                  class="inline-flex min-h-11 items-center font-bold tabular-nums text-primary-700 underline decoration-primary-300 underline-offset-2 hover:text-primary-800"
                >
                  {{ item.soDienThoai }}
                </a>
              </p>

              <p class="text-xs text-stone-600">
                <span v-if="item.tenLoaiPhong" class="font-semibold text-stone-800">{{ item.tenLoaiPhong }}</span>
                <span v-if="item.ngayNhan || item.ngayTra" class="tabular-nums">
                  <template v-if="item.tenLoaiPhong"> · </template>{{ dateLabel(item.ngayNhan) }} → {{ dateLabel(item.ngayTra) }}
                </span>
                <span> · KTV: {{ item.tenNhanVienPhuTrach || "Chưa phân công" }}</span>
              </p>
            </div>

            <div class="flex flex-wrap items-center gap-2">
              <a
                v-if="isOverdue(item) && item.soDienThoai"
                :href="`tel:${item.soDienThoai}`"
                :data-testid="`stay-call-${item.maChiTietDon}`"
                class="btn-danger"
              >
                Gọi {{ item.tenKhachHang || "khách" }}
              </a>
              <button
                type="button"
                class="btn"
                :data-testid="`open-stay-${item.maChiTietDon}`"
                @click="emit('open-booking', { bookingId: item.maDon, petId: item.maChiTietDon, maDon: item.maDon, maChiTietDon: item.maChiTietDon })"
              >
                Chi tiết
              </button>
            </div>
          </div>

          <div v-if="progressOf(item).total > 0" class="space-y-1.5">
            <p class="text-xs font-semibold tabular-nums text-stone-700">
              Đã ở {{ progressOf(item).stayed }} trên {{ progressOf(item).total }} đêm
            </p>
            <div
              :data-testid="`stay-nights-bar-${item.maChiTietDon}`"
              aria-hidden="true"
              class="flex max-w-xs gap-1"
            >
              <span
                v-for="bar in nightSegments(item)"
                :key="bar.index"
                class="h-2 flex-1 rounded-full"
                :class="bar.cls"
              />
            </div>
          </div>

          <p
            v-if="isOverdue(item)"
            class="rounded-xl border border-rose-200 bg-rose-50 px-3 py-2 text-xs font-bold text-rose-800"
          >
            <template v-if="progressOf(item).lateDays > 0">Trễ {{ progressOf(item).lateDays }} ngày</template>
            <template v-else>Quá hạn trả</template>
            <template v-if="item.quaHan"> · Kiểm tra phòng thực tế</template>
          </p>
        </li>
      </ul>
    </section>
  </div>
</template>

<script setup>
import { computed, onMounted, ref, watch } from "vue";
import { bookingService } from "@/services/api/bookingService";
import { useWorkspaceStore } from "@/stores/workspace";
import LoadingState from "@/components/shared/LoadingState.vue";
import { dateLabel, localDate } from "@/utils/dates";
import { formatEnumLabel } from "@/utils/formatters";
import { stayProgress } from "@/utils/bookingCalendar";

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
  { key: "QUA_HAN", label: "Quá hạn trả" },
];

const validKeys = new Set(groups.map((g) => g.key));
const activeGroup = ref(validKeys.has(props.initialGroup) ? props.initialGroup : "DANG_O");
const loading = ref(false);
const error = ref("");
const errorCode = ref("");
const statusNotice = ref("");
const items = ref([]);
const pagination = ref({ trang: 1, kichThuocTrang: props.pageSize, tongSo: 0 });
const groupCounts = ref({ DANG_O: null, NHAN_HOM_NAY: null, TRA_HOM_NAY: null, QUA_HAN: null });
let sequence = 0;
let countsSequence = 0;

const currentDay = computed(() => props.today || localDate(new Date()));
const currentGroupLabel = computed(
  () => groups.find((g) => g.key === activeGroup.value)?.label ?? activeGroup.value,
);

function progressOf(item) {
  return stayProgress(item, currentDay.value);
}

function isOverdue(item) {
  return Boolean(item.quaHan || progressOf(item).lateDays > 0);
}

function nightSegments(item) {
  const { total, stayed, lateDays } = progressOf(item);
  const segCount = Math.min(total, 14);
  const filled = total > 0 ? Math.round((stayed / total) * segCount) : 0;
  return Array.from({ length: segCount }, (_, index) => ({
    index,
    cls: lateDays > 0 ? "bg-rose-500" : index < filled ? "bg-teal-500" : "bg-stone-200",
  }));
}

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
    countsSequence++;
    items.value = [];
    error.value = "";
    errorCode.value = "";
    statusNotice.value = "";
    pagination.value = { trang: 1, kichThuocTrang: props.pageSize, tongSo: 0 };
    groupCounts.value = { DANG_O: null, NHAN_HOM_NAY: null, TRA_HOM_NAY: null, QUA_HAN: null };
    loading.value = false;
  },
  { flush: "sync" },
);

async function loadOtherCounts(excludeGroup) {
  const seq = ++countsSequence;
  const epoch = store.scopeEpoch;
  const others = groups.map((g) => g.key).filter((key) => key !== excludeGroup);
  await Promise.all(
    others.map(async (key) => {
      try {
        const res = await bookingService.getHotelStays({ nhom: key, trang: 1, kichThuocTrang: 1 });
        if (seq !== countsSequence || epoch !== store.scopeEpoch) return;
        if (res?.success === false) {
          groupCounts.value = { ...groupCounts.value, [key]: null };
          return;
        }
        const total = Number.isFinite(res?.data?.tongSo) ? res.data.tongSo : 0;
        groupCounts.value = { ...groupCounts.value, [key]: total };
      } catch {
        if (seq !== countsSequence || epoch !== store.scopeEpoch) return;
        groupCounts.value = { ...groupCounts.value, [key]: null };
      }
    }),
  );
}

async function selectGroup(key) {
  if (!validKeys.has(key)) return;
  activeGroup.value = key;
  statusNotice.value = "";
  await load({ trang: 1, nhom: key });
}

async function load(query = {}) {
  const current = ++sequence;
  const nhom = query.nhom ?? activeGroup.value;
  loading.value = true;
  error.value = "";
  errorCode.value = "";
  if (!query.preserveNotice) statusNotice.value = "";
  const countPromise = !query._steppedBack && !query.skipOtherCounts ? loadOtherCounts(nhom) : null;
  try {
    const trang = query.trang ?? pagination.value.trang;
    const kichThuocTrang = query.kichThuocTrang ?? pagination.value.kichThuocTrang;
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
    groupCounts.value = { ...groupCounts.value, [nhom]: total };

    if (query.checkPetId != null && !list.some((item) => item.maChiTietDon === query.checkPetId)) {
      statusNotice.value = "Thú cưng vừa cập nhật đã rời khỏi nhóm lọc lưu trú hiện tại.";
    }
    await countPromise;
    return list;
  } catch (e) {
    if (current !== sequence) return null;
    errorCode.value = e?.errorCode || (e?.status === 403 ? "FORBIDDEN" : "");
    error.value = e?.message || "Không thể tải danh sách lưu trú.";
    groupCounts.value = { ...groupCounts.value, [nhom]: null };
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
