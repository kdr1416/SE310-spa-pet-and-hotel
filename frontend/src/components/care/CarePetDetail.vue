<template>
  <section class="care-detail space-y-5 text-sm text-slate-800">
    <header class="flex items-start justify-between gap-3 border-b border-app-border pb-4">
      <div class="min-w-0 space-y-1.5">
        <div class="flex flex-wrap items-center gap-2">
          <h2 ref="heading" tabindex="-1" class="font-heading text-xl font-extrabold tracking-tight text-slate-900">
            {{ pet.tenThuCung }}
          </h2>
          <span class="inline-flex items-center gap-1.5 rounded-full border px-2.5 py-0.5 text-xs font-bold" :class="statusStyle.badge">
            <span class="h-1.5 w-1.5 rounded-full" :class="statusStyle.dot" aria-hidden="true"></span>
            {{ groupLabel }}
          </span>
        </div>
        <p v-if="petMeta" class="text-sm text-stone-600 tabular-nums">{{ petMeta }}</p>
      </div>
      <button type="button" class="btn shrink-0 px-3" data-testid="care-detail-close" :disabled="locked" @click="emit('close')">
        <X :size="16" aria-hidden="true" />
        <span>Đóng</span>
      </button>
    </header>

    <div v-if="hasAllergyCallout || hasHealthCallout || hasMedicineCallout" class="space-y-2">
      <p v-if="hasAllergyCallout" data-testid="care-selected-allergy"
        class="flex items-start gap-2.5 rounded-xl border border-rose-200 bg-rose-50 px-3.5 py-2.5 text-rose-900">
        <TriangleAlert :size="16" class="mt-0.5 shrink-0 text-rose-700" aria-hidden="true" />
        <span><strong class="font-bold">Dị ứng:</strong> {{ pet.ghiChuDiUng }}</span>
      </p>
      <p v-if="hasHealthCallout" data-testid="care-selected-health"
        class="flex items-start gap-2.5 rounded-xl border border-amber-200 bg-pastel-amber px-3.5 py-2.5 text-amber-900">
        <TriangleAlert :size="16" class="mt-0.5 shrink-0 text-amber-700" aria-hidden="true" />
        <span><strong class="font-bold">Sức khỏe:</strong> {{ petHealth }}</span>
      </p>
      <p v-if="hasMedicineCallout"
        class="flex items-start gap-2.5 rounded-xl border border-primary-200 bg-pastel-orange px-3.5 py-2.5 text-primary-900">
        <Pill :size="16" class="mt-0.5 shrink-0 text-primary-700" aria-hidden="true" />
        <span><strong class="font-bold">Thuốc:</strong> {{ pet.chamSocRieng.ghiChuThuoc }}</span>
      </p>
    </div>

    <dl class="grid grid-cols-[auto_minmax(0,1fr)] items-baseline gap-x-4 gap-y-2 rounded-xl border border-app-border bg-app-subtle px-4 py-3">
      <template v-if="pet.tenKhachHang || tail">
        <dt class="text-stone-600">Chủ</dt>
        <dd class="text-right font-semibold text-slate-900 tabular-nums">{{ pet.tenKhachHang }} {{ tail }}</dd>
      </template>
      <template v-if="pet.tenNhanVienPhuTrach">
        <dt class="text-stone-600">Phụ trách</dt>
        <dd class="text-right font-semibold text-slate-900">{{ pet.tenNhanVienPhuTrach }}</dd>
      </template>
      <template v-if="pet.tenLoaiPhong">
        <dt class="text-stone-600">Phòng</dt>
        <dd class="text-right font-semibold text-slate-900">{{ pet.tenLoaiPhong }}</dd>
      </template>
      <template v-if="pet.ngayTraHotel">
        <dt class="text-stone-600">Trả phòng</dt>
        <dd data-testid="care-selected-checkout" class="text-right font-semibold text-slate-900 tabular-nums">{{ dateLabel(pet.ngayTraHotel) }}</dd>
      </template>
      <template v-if="pet.tinhTrangLong?.length">
        <dt class="text-stone-600">Lông</dt>
        <dd class="text-right font-semibold text-slate-900">{{ pet.tinhTrangLong.join(', ') }}</dd>
      </template>
      <template v-if="tasks.length">
        <dt class="text-stone-600">Chăm sóc riêng</dt>
        <dd class="text-right font-semibold text-slate-900">{{ tasks.join(', ') }}</dd>
      </template>
      <template v-if="!hasAllergyCallout">
        <dt class="text-stone-600">Dị ứng</dt>
        <dd data-testid="care-selected-allergy" class="text-right font-medium text-stone-600">{{ privateNote(pet.ghiChuDiUng) }}</dd>
      </template>
      <template v-if="!hasHealthCallout">
        <dt class="text-stone-600">Sức khỏe</dt>
        <dd data-testid="care-selected-health" class="text-right font-medium text-stone-600">{{ privateNote(petHealth) }}</dd>
      </template>
      <template v-if="hasMedicine && !hasMedicineCallout">
        <dt class="text-stone-600">Thuốc</dt>
        <dd class="text-right font-medium text-stone-600">{{ privateNote(pet.chamSocRieng?.ghiChuThuoc) }}</dd>
      </template>
    </dl>

    <div v-if="sessions.length" class="space-y-3 border-t border-app-border pt-4">
      <h3 class="font-heading text-base font-extrabold text-slate-900">Dịch vụ</h3>
      <div class="divide-y divide-app-border">
        <div v-for="(session, i) in sessions" :key="i" class="space-y-2 py-2.5 first:pt-0 last:pb-0">
          <p class="flex items-center gap-1.5 text-sm font-bold text-slate-900 tabular-nums">
            <Calendar :size="14" class="shrink-0 text-primary-700" aria-hidden="true" />
            <span>{{ session.tenCa }}{{ session.ngay ? ' · ' + shortDate(session.ngay) : '' }}</span>
          </p>
          <ul class="space-y-2">
            <li v-for="svc in session.dichVu" :key="svc.maDichVuTrongDon" class="space-y-1.5">
              <div class="flex flex-wrap items-baseline justify-between gap-2">
                <span class="font-semibold text-slate-800">{{ svc.tenDichVu }}</span>
                <span v-if="svc.trangThai" class="rounded-full border px-2 py-0.5 text-xs font-bold"
                  :class="svc.trangThai === 'HOAN_TAT'
                    ? 'border-emerald-200 bg-pastel-emerald text-emerald-800'
                    : 'border-app-border bg-app-subtle text-stone-600'">
                  {{ formatEnumLabel('OrderServiceState', svc.trangThai) }}
                </span>
              </div>
              <ul v-if="svc.thanhPhan?.length" class="space-y-1 border-l border-app-border pl-3">
                <li v-for="part in svc.thanhPhan" :key="part.maThanhPhan" class="flex items-center justify-between gap-2 text-xs">
                  <span class="flex items-center gap-1.5 text-slate-700">
                    <component :is="part.trangThai === 'HOAN_TAT' ? CircleCheck : Circle" :size="14" class="shrink-0"
                      :class="part.trangThai === 'HOAN_TAT' ? 'text-emerald-600' : 'text-stone-400'" aria-hidden="true" />
                    <span :class="{ 'line-through text-stone-500': part.trangThai === 'HOAN_TAT' }">{{ part.tenDichVu }}</span>
                  </span>
                  <span class="font-semibold" :class="part.trangThai === 'HOAN_TAT' ? 'text-emerald-700' : 'text-stone-500'">
                    {{ formatEnumLabel('OrderServiceState', part.trangThai) }}
                  </span>
                </li>
              </ul>
            </li>
          </ul>
        </div>
      </div>
    </div>

    <CarePetActions v-if="canAct && (group==='STAYING' || form)" :pet="pet" :today="today" :form="form" :locked="locked"
      :busy="busy" :error="error" :uncertain="uncertain" :can-early="canLog" @act="emit('act',$event)"
      @step="emit('step',$event)" @form="emit('form',$event)" @early="showEarly" @retry="emit('retry')"
      @update:dirty="emit('form-dirty',$event)" />
    <div v-else-if="uncertain" role="alert" class="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-rose-200 bg-rose-50 px-3.5 py-2.5 text-rose-900">
      <span>Chưa rõ máy chủ đã nhận chưa.</span>
      <button class="btn" data-testid="care-retry" :disabled="busy" @click="emit('retry')">Thử lại</button>
    </div>
    <p v-else-if="error" role="alert" class="rounded-xl border border-rose-200 bg-rose-50 px-3.5 py-2.5 font-medium text-rose-900">{{ error }}</p>

    <div class="space-y-3 border-t border-app-border pt-4">
      <h3 class="font-heading text-base font-extrabold text-slate-900">Nhật ký</h3>
      <ol v-if="logs.length" class="space-y-3 border-l border-app-border pl-4">
        <li v-for="log in logs" :key="log.maNhatKy">
          <article class="relative space-y-1">
            <span class="absolute -left-[1.3125rem] top-1.5 h-2 w-2 rounded-full"
              :class="log.loaiNhatKy === 'CARE_EARLY_PROOF' ? 'bg-emerald-500' : 'bg-stone-300'" aria-hidden="true"></span>
            <div class="flex flex-wrap items-center gap-2">
              <time class="text-xs font-medium text-stone-600 tabular-nums">{{ formatDateTime(log.ghiNhanAt) }}</time>
              <strong v-if="log.loaiNhatKy==='CARE_EARLY_PROOF'" data-testid="early-proof-badge"
                class="inline-flex items-center rounded-full border border-emerald-200 bg-pastel-emerald px-2 py-0.5 text-xs font-bold text-emerald-800">
                Bằng chứng đón sớm
              </strong>
            </div>
            <p class="leading-relaxed text-slate-800">
              {{ log.loaiNhatKy==='CHECK_IN' && !isAssignee ? hidden : log.ghiChu || (log.loaiNhatKy==='CARE_EARLY_PROOF' ? 'Chứng từ hoàn tất sớm' : 'Cập nhật hình ảnh') }}
            </p>
            <div v-if="log.anhUrl" class="mt-2 h-48 overflow-hidden rounded-xl border border-app-border bg-app-subtle">
              <StoredPhoto :blob="log.anhUrl" alt="Ảnh nhật ký chăm sóc" />
            </div>
          </article>
        </li>
      </ol>
      <p v-else class="text-sm text-stone-600">Chưa có ghi nhận nào.</p>
    </div>

    <form v-if="canLog" class="space-y-3 border-t border-app-border pt-4" data-testid="log-form" @submit.prevent="submit">
      <label class="block text-sm font-bold text-slate-900">Ghi thêm
        <textarea v-model="note" maxlength="2000" placeholder="Ví dụ: bé hợp tác, da bình thường"
          class="field mt-1.5 block min-h-[4.5rem] font-normal" data-testid="log-note" :disabled="locked"></textarea>
      </label>
      <CarePhotoField :key="resetKey" v-model="photo" v-model:busy="processing" label="Chụp hoặc chọn ảnh"
        input-testid="log-photo-input" :disabled="locked" />
      <details v-if="eligible" :open="early" class="rounded-xl border border-app-border bg-app-subtle px-3.5">
        <summary ref="summary" class="flex min-h-11 cursor-pointer list-none items-center justify-between gap-2 py-2.5 text-sm font-bold text-slate-900"
          data-testid="early-proof-toggle" :aria-disabled="locked" @click.prevent="!locked && (early=!early)">
          <span>Khách muốn đón sớm</span>
          <ChevronDown :size="16" class="shrink-0 text-stone-600 transition-transform duration-200" :class="{ 'rotate-180': early }" aria-hidden="true" />
        </summary>
        <div v-if="early" class="space-y-2.5 border-t border-app-border pb-3.5 pt-3">
          <p v-if="singles.length" class="text-xs font-semibold text-stone-600">Dịch vụ đã làm</p>
          <label v-for="svc in singles" :key="svc.maDichVuTrongDon" class="flex min-h-11 cursor-pointer items-center gap-2.5 text-sm text-slate-800">
            <input v-model="ids" type="checkbox" class="h-4 w-4 accent-primary-600" :disabled="locked" :value="svc.maDichVuTrongDon"
              :data-testid="'early-done-'+svc.maDichVuTrongDon" />
            <span>{{ svc.tenDichVu }}{{ svc.ngay ? ' · ' + shortDate(svc.ngay) : '' }} {{ svc.tenCa }}</span>
          </label>
          <label class="block text-sm font-semibold text-slate-800">Mã miễn ảnh
            <input v-model.number="code" type="number" class="field mt-1 block min-h-11" data-testid="early-photo-exception-id" :disabled="locked"/>
          </label>
        </div>
      </details>
      <p v-if="invalid || logError" role="alert" class="rounded-xl border border-rose-200 bg-rose-50 px-3.5 py-2.5 text-sm font-medium text-rose-900">
        {{ invalid || logError }}
      </p>
      <div v-if="logUncertain" role="alert" class="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-rose-200 bg-rose-50 px-3.5 py-2.5 text-rose-900">
        <span>Chưa rõ máy chủ đã nhận chưa.</span>
        <button class="btn" type="button" data-testid="care-retry" :disabled="busy" @click="emit('retry')">Thử lại</button>
      </div>
      <button type="submit" :class="early && eligible ? 'btn-primary w-full' : 'btn w-full border-primary-200 bg-primary-50 text-primary-800 hover:bg-primary-100'"
        :disabled="locked || processing">
        {{ early && eligible ? 'Gửi xác nhận đón sớm' : 'Lưu nhật ký' }}
      </button>
    </form>
  </section>
</template>

<script setup>
import { computed, nextTick, onMounted, ref, watch } from "vue";
import { Calendar, ChevronDown, Circle, CircleCheck, Pill, TriangleAlert, X } from "lucide-vue-next";
import { CARE_GROUPS, careGroup, careTaskLabels, healthNote, petSessions, latestLogs } from "@/utils/careTasks";
import { shortDate, dateLabel } from "@/utils/dates";
import { formatDateTime, formatEnumLabel } from "@/utils/formatters";
import StoredPhoto from "@/components/shared/StoredPhoto.vue";
import CarePetActions from "./CarePetActions.vue";
import CarePhotoField from "./CarePhotoField.vue";

const props = defineProps({
  pet:Object, today:String, locked:Boolean, busy:Boolean, form:String, uncertain:Boolean, error:String,
  isAssignee:Boolean, canAct:Boolean, canLog:Boolean, openEarly:Boolean, logUncertain:Boolean, logError:String,
});
const emit = defineEmits(["close","act","step","form","retry","log","update:dirty","update:draft","form-dirty"]);
const hidden = "Chỉ người phụ trách xem được";
const STATUS_STYLES = {
  IN_PROGRESS: { badge: "border-blue-200 bg-pastel-blue text-blue-800", dot: "bg-blue-600" },
  PAUSED: { badge: "border-primary-200 bg-pastel-orange text-primary-800", dot: "bg-primary-600" },
  WAITING: { badge: "border-amber-200 bg-pastel-amber text-amber-900", dot: "bg-amber-600" },
  STAYING: { badge: "border-stone-200 bg-stone-100 text-stone-700", dot: "bg-stone-500" },
  READY: { badge: "border-emerald-200 bg-pastel-emerald text-emerald-800", dot: "bg-emerald-600" },
};
const privateNote = value => props.isAssignee ? value?.trim() || "Chưa ghi nhận" : hidden;
const tail = computed(() => /^\d{4}$/.test(props.pet.soDienThoaiCuoi4) ? "••"+props.pet.soDienThoaiCuoi4 : "");
const group = computed(() => careGroup(props.pet, props.today));
const groupLabel = computed(() => CARE_GROUPS.find(([key]) => key === group.value)?.[1] ?? "");
const statusStyle = computed(() => STATUS_STYLES[group.value] ?? STATUS_STYLES.WAITING);
const petMeta = computed(() => {
  const { loaiPet, sizeChot, sizeThucTe, canNangChot } = props.pet;
  const size = sizeChot || sizeThucTe;
  return [
    loaiPet && formatEnumLabel("PetType", loaiPet),
    size && "size " + size,
    canNangChot && canNangChot + " kg",
  ].filter(Boolean).join(" · ");
});
const petHealth = computed(() => healthNote(props.pet));
const hasMedicine = computed(() => Boolean(props.pet.chamSocRieng?.viec?.includes("UONG_THUOC")));
const hasAllergyCallout = computed(() => Boolean(props.isAssignee && props.pet.ghiChuDiUng?.trim()));
const hasHealthCallout = computed(() => Boolean(props.isAssignee && petHealth.value));
const hasMedicineCallout = computed(() => Boolean(hasMedicine.value && props.isAssignee && props.pet.chamSocRieng?.ghiChuThuoc?.trim()));
const tasks = computed(() => careTaskLabels(props.pet));
const sessions = computed(() => petSessions(props.pet));
const logs = computed(() => latestLogs(props.pet));
const eligible = computed(() => props.canAct && props.canLog && props.pet.maLoaiPhong != null && props.pet.trangThai === "IN_PROGRESS");
const singles = computed(() => (props.pet.dichVu ?? []).filter(s =>
  !s.maCombo && !s.thanhPhan?.length && s.trangThai === "CHO_THUC_HIEN" && !s.laPhatSinh));
const heading = ref(), summary = ref(), resetKey = ref(0);
const early = ref(props.openEarly && eligible.value), processing = ref(false), ids = ref([]), note = ref(""), invalid = ref("");
const photo = ref(null), code = ref(null);
const earlyDraft = computed(() => eligible.value && (ids.value.length > 0 || (code.value != null && code.value !== "")));
watch(
  () => Boolean(note.value || photo.value || processing.value || (eligible.value && early.value) || earlyDraft.value),
  value => emit("update:dirty", value),
  { flush: "sync", immediate: true },
);
watch(
  () => Boolean(note.value.trim() || photo.value || processing.value || earlyDraft.value),
  value => emit("update:draft", value),
  { flush: "sync", immediate: true },
);
function showEarly() {
  if (!eligible.value) return;
  early.value = true;
  nextTick(() => summary.value?.focus());
}
onMounted(() => props.openEarly ? showEarly() : heading.value.focus());
watch(() => props.openEarly, value => { if (value) showEarly() });
function clearDraft() {
  note.value = "";
  invalid.value = "";
  photo.value = null;
  code.value = null;
  ids.value = [];
  early.value = false;
  processing.value = false;
  resetKey.value++;
}
defineExpose({clearDraft,showEarly});

function submit() {
  if (props.locked || processing.value) return;
  invalid.value = "";
  const payload = {};
  if (note.value.trim()) payload.ghiChu = note.value.trim();
  if (photo.value) payload.anh = photo.value;
  if (early.value && eligible.value) {
    if (!photo.value) {
      if (!Number.isInteger(code.value) || code.value <= 0) {
        invalid.value = "Chọn ảnh hoặc nhập mã miễn ảnh đã duyệt.";
        return;
      }
      payload.maNgoaiLeAnh = code.value;
    }
    payload.xacNhanHoanTatSom = true;
    payload.maDichVuDaLam = singles.value.map(s=>s.maDichVuTrongDon).filter(id=>ids.value.includes(id));
  } else if (!payload.ghiChu && !payload.anh) {
    invalid.value = "Nhập ghi chú hoặc chọn ảnh.";
    return;
  }
  emit("log",payload);
}
</script>
