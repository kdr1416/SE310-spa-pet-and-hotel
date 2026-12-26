<template>
  <section class="care-detail space-y-4 text-sm text-stone-800">
    <header class="flex items-center justify-between gap-2">
      <div>
        <h2 ref="heading" tabindex="-1" class="font-heading text-xl font-extrabold">{{ pet.tenThuCung }}</h2>
        {{ CARE_GROUPS.find(([key])=>key===group)?.[1] }}
      </div>
      <button class="btn" data-testid="care-detail-close" :disabled="locked" @click="emit('close')">Đóng</button>
    </header>
    <div class="space-y-1">
      <p>{{ pet.loaiPet && formatEnumLabel('PetType',pet.loaiPet) }} {{ pet.sizeChot || pet.sizeThucTe }} {{ pet.canNangChot ? pet.canNangChot+' kg' : '' }}</p>
      <p v-if="pet.tenKhachHang || tail">Chủ bé: {{ pet.tenKhachHang }} {{ tail }}</p>
      <p v-if="pet.tenNhanVienPhuTrach">Phụ trách: {{ pet.tenNhanVienPhuTrach }}</p>
      <p v-if="pet.tenLoaiPhong">Phòng: {{ pet.tenLoaiPhong }}</p>
      <p v-if="pet.ngayTraHotel" data-testid="care-selected-checkout">Ngày trả phòng: {{ dateLabel(pet.ngayTraHotel) }}</p>
      <p v-if="pet.tinhTrangLong?.length">Lông: {{ pet.tinhTrangLong.join(', ') }}</p>
      <p data-testid="care-selected-allergy" class="font-semibold text-rose-900">Dị ứng: {{ privateNote(pet.ghiChuDiUng) }}</p>
      <p data-testid="care-selected-health">Sức khỏe: {{ privateNote(healthNote(pet)) }}</p>
      <p v-if="tasks.length">Chăm sóc riêng: {{ tasks.join(', ') }}</p>
      <p v-if="pet.chamSocRieng?.viec?.includes('UONG_THUOC')">Ghi chú thuốc: {{ privateNote(pet.chamSocRieng.ghiChuThuoc) }}</p>
    </div>
    <div v-for="(session,i) in petSessions(pet)" :key="i" class="border-t pt-3">
      <strong>{{ session.tenCa }} {{ session.ngay && shortDate(session.ngay) }}</strong>
      <p v-for="svc in session.dichVu" :key="svc.maDichVuTrongDon">
        {{ svc.tenDichVu }} {{ svc.trangThai ? ' · '+formatEnumLabel('OrderServiceState',svc.trangThai) : '' }}
        <span v-for="part in svc.thanhPhan" :key="part.maThanhPhan" class="block pl-3">{{ part.tenDichVu }} · {{ formatEnumLabel('OrderServiceState',part.trangThai) }}</span>
      </p>
    </div>
    <CarePetActions v-if="canAct && (group==='STAYING' || form)" :pet="pet" :today="today" :form="form" :locked="locked"
      :busy="busy" :error="error" :uncertain="uncertain" :can-early="canLog" @act="emit('act',$event)"
      @step="emit('step',$event)" @form="emit('form',$event)" @early="showEarly" @retry="emit('retry')" />
    <div v-else-if="uncertain" role="alert">Chưa rõ máy chủ đã nhận chưa.
      <button class="btn" data-testid="care-retry" :disabled="busy" @click="emit('retry')">Thử lại</button>
    </div>
    <p v-else-if="error" role="alert">{{ error }}</p>
    <h3 class="border-t pt-4 text-base font-extrabold">Nhật ký</h3>
    <article v-for="log in latestLogs(pet)" :key="log.maNhatKy">
      <time class="text-stone-600">{{ formatDateTime(log.ghiNhanAt) }}</time>
      <strong v-if="log.loaiNhatKy==='CARE_EARLY_PROOF'" class="block" data-testid="early-proof-badge">Bằng chứng đón sớm</strong>
      <p>{{ log.loaiNhatKy==='CHECK_IN' && !isAssignee ? hidden : log.ghiChu || (log.loaiNhatKy==='CARE_EARLY_PROOF' ? 'Chứng từ hoàn tất sớm' : 'Cập nhật hình ảnh') }}</p>
      <div v-if="log.anhUrl" class="mt-2 h-48"><StoredPhoto :blob="log.anhUrl" alt="Ảnh nhật ký chăm sóc" /></div>
    </article>
    <form v-if="canLog" class="space-y-3" data-testid="log-form" @submit.prevent="submit">
      <label class="block font-semibold">Ghi thêm
        <textarea v-model="note" maxlength="2000" class="mt-2 block w-full rounded-xl border p-3 font-normal" data-testid="log-note" :disabled="locked"></textarea>
      </label>
      <CarePhotoField :key="resetKey" v-model="photo" v-model:busy="processing" label="Chụp hoặc chọn ảnh nhật ký"
        input-testid="log-photo-input" :disabled="locked" />
      <details v-if="eligible" :open="early">
        <summary ref="summary" class="min-h-11 cursor-pointer py-3 font-bold" data-testid="early-proof-toggle"
          :aria-disabled="locked" @click.prevent="!locked && (early=!early)">Khách muốn đón sớm</summary>
        <template v-if="early">
          <p>Chọn dịch vụ lẻ đã làm</p>
          <label v-for="svc in singles" :key="svc.maDichVuTrongDon" class="flex min-h-11 items-center gap-2">
            <input v-model="ids" type="checkbox" :disabled="locked" :value="svc.maDichVuTrongDon"
              :data-testid="'early-done-'+svc.maDichVuTrongDon" /> {{ svc.tenDichVu }} {{ svc.ngay && shortDate(svc.ngay) }} {{ svc.tenCa }}
          </label>
          <label>Mã miễn ảnh
            <input v-model.number="code" type="number" class="block min-h-11 w-full rounded-xl border px-3" data-testid="early-photo-exception-id" :disabled="locked"/>
          </label>
        </template>
      </details>
      <p v-if="invalid || logError" role="alert" class="text-rose-800">{{ invalid || logError }}</p>
      <div v-if="logUncertain" role="alert">Chưa rõ máy chủ đã nhận chưa.
        <button class="btn" type="button" data-testid="care-retry" :disabled="busy" @click="emit('retry')">Thử lại</button>
      </div>
      <button type="submit" class="btn w-full" :disabled="locked || processing">{{ early && eligible ? 'Gửi xác nhận đón sớm' : 'Lưu nhật ký' }}</button>
    </form>
  </section>
</template>

<script setup>
import { computed, nextTick, onMounted, ref, watch } from "vue";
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
const emit = defineEmits(["close","act","step","form","retry","early","log","update:dirty"]);
const hidden = "Chỉ người phụ trách xem được";
const privateNote = value => props.isAssignee ? value?.trim() || "Chưa ghi nhận" : hidden;
const tail = computed(() => /^\d{4}$/.test(props.pet.soDienThoaiCuoi4) ? "••"+props.pet.soDienThoaiCuoi4 : "");
const group = computed(() => careGroup(props.pet, props.today));
const tasks = computed(() => careTaskLabels(props.pet));
const eligible = computed(() => props.canAct && props.canLog && props.pet.maLoaiPhong != null && props.pet.trangThai === "IN_PROGRESS");
const singles = computed(() => (props.pet.dichVu ?? []).filter(s =>
  !s.maCombo && !s.thanhPhan?.length && s.trangThai === "CHO_THUC_HIEN" && !s.laPhatSinh));
const heading = ref(), summary = ref(), resetKey = ref(0);
const early = ref(props.openEarly && eligible.value), processing = ref(false), ids = ref([]), note = ref(""), invalid = ref("");
const photo = ref(null), code = ref(null);
watch(() => !!(note.value || photo.value || processing.value || early.value || ids.value.length || code.value),
  value => emit("update:dirty",value), {flush:"sync", immediate:true});
function showEarly() {
  if (!eligible.value) return;
  early.value = true;
  nextTick(() => summary.value?.focus());
}
onMounted(() => props.openEarly ? showEarly() : heading.value.focus());
watch(() => props.openEarly, value => { if (value) showEarly() });
function clearDraft() {
  note.value = invalid.value = "";
  photo.value = code.value = null;
  ids.value = [];
  early.value = processing.value = false;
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
        invalid.value = "Cần ảnh mới hoặc mã miễn ảnh đã duyệt.";
        return;
      }
      payload.maNgoaiLeAnh = code.value;
    }
    payload.xacNhanHoanTatSom = true;
    payload.maDichVuDaLam = singles.value.map(s=>s.maDichVuTrongDon).filter(id=>ids.value.includes(id));
  } else if (!payload.ghiChu && !payload.anh) {
    invalid.value = "Nhập ghi chú hoặc chọn ảnh nhật ký.";
    return;
  }
  emit("log",payload);
}
</script>
