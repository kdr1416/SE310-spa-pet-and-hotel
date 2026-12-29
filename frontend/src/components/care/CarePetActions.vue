<template>
  <div ref="root" class="space-y-2">
    <div v-if="!inDetail && steps.length && ['IN_PROGRESS','PAUSED'].includes(pet.trangThai)" role="group" aria-label="Các bước cần làm">
      <button v-for="step in steps" :key="step.key" type="button" role="checkbox" :aria-checked="step.done"
        class="flex min-h-11 w-full items-center gap-3 border-t border-app-border text-left text-sm font-semibold disabled:text-stone-600"
        :data-testid="step.comp ? 'complete-comp-'+step.comp.maThanhPhan : 'complete-extra-'+step.svc.maDichVuTrongDon"
        :disabled="locked || !!form || step.done || step.locked || pet.trangThai !== 'IN_PROGRESS'" @click="emit('step',step)">
        <component :is="step.done ? CircleCheck : Square" class="shrink-0" :size="20" aria-hidden="true" />
        <span :class="{ 'line-through': step.done }">{{ step.name }}{{ step.date ? (step.locked && !step.done ? ' · tích được từ ' : ' · ') + shortDate(step.date) : '' }}</span>
      </button>
      <p v-if="steps.some(step => !step.done && !step.locked)" class="text-xs text-stone-600">Tích rồi không bỏ được.</p>
    </div>
    <button v-if="['WAITING','PAUSED'].includes(pet.trangThai)" class="btn-primary w-full" :disabled="locked"
      :data-testid="'act-start-'+id" @click="emit('act',{hanhDong:pet.trangThai==='WAITING'?'START':'RESUME'})">
      <Play :size="17" />{{ pet.trangThai==='WAITING' ? 'Bắt đầu làm' : 'Làm tiếp' }}
    </button>
    <template v-else-if="pet.trangThai==='IN_PROGRESS'">
      <div v-if="!form" class="flex flex-wrap gap-2">
        <button v-if="!staying" ref="readyButton" class="btn-primary grow" :data-testid="'act-ready-'+id"
          :disabled="locked || !!reason" @click="emit('form','ready')"><Camera :size="18"/>Báo xong</button>
        <button ref="pauseButton" class="btn grow" :disabled="locked" :data-testid="'act-pause-'+id"
          @click="emit('form','pause')"><Pause :size="17"/>Tạm dừng</button>
      </div>
      <form v-else class="space-y-2 border-t border-app-border pt-3" data-testid="action-form" @submit.prevent="submit"
        @keydown.esc.stop.prevent="!locked && emit('form',null)">
        <template v-if="form==='pause'">
          <label class="block font-bold">Vì sao tạm dừng {{ pet.tenThuCung }}?
            <textarea v-model="note" class="field mt-2 block min-h-11 font-normal" data-testid="pause-note" maxlength="2000" :disabled="locked"></textarea>
          </label>
          <p v-if="invalid" role="alert" class="text-rose-800">{{ invalid }}</p>
          <div class="flex flex-wrap gap-1">
            <button v-for="text in reasons" :key="text" type="button" class="btn" :disabled="locked"
              @click="note=text; invalid=''">{{ text }}</button>
          </div>
        </template>
        <template v-else>
          <CarePhotoField v-show="!useCode" v-model="photo" v-model:busy="processing" label="Chụp hoặc chọn ảnh"
            input-testid="ready-photo-input" :disabled="locked" />
          <label v-if="useCode" class="block">Mã miễn ảnh
            <input v-model.number="code" data-testid="photo-exception-id" type="number" class="field mt-1 block min-h-11" :disabled="locked" />
          </label>
          <p v-if="useCode && photo">Sẽ gửi ảnh {{ photo.name }}.</p>
          <p v-if="invalid" role="alert" class="text-rose-800">{{ invalid }}</p>
          <button type="button" class="min-h-11 font-semibold text-primary-700 underline" data-testid="photo-exception-toggle"
            :disabled="locked" @click="useCode=!useCode">{{ useCode ? 'Chọn ảnh' : 'Không chụp được ảnh?' }}</button>
        </template>
        <div class="flex flex-wrap gap-2">
          <button class="btn-primary grow" type="submit" :disabled="locked || processing || (form==='ready' && !!reason)">
            {{ form==='pause' ? 'Tạm dừng' : 'Báo xong' }}
          </button>
          <button type="button" class="btn" :disabled="locked" @click="emit('form',null)">Hủy</button>
        </div>
      </form>
      <p v-if="reason && !staying" data-testid="ready-blocked-hint" class="text-sm text-stone-700">
        {{ reason.text }}
        <button v-if="reason.code==='HOTEL' && canEarly" class="min-h-11 text-left font-bold text-primary-700 underline"
          data-testid="early-open" :disabled="locked" @click="emit('early')">Khách muốn đón sớm</button>
      </p>
    </template>
    <div v-if="uncertain" role="alert">Chưa rõ máy chủ đã nhận chưa.
      <button class="btn" data-testid="care-retry" :disabled="busy" @click="emit('retry')">Thử lại</button>
    </div>
    <p v-else-if="error" role="alert" class="text-rose-800">{{ error }}</p>
  </div>
</template>

<script setup>
import { computed, onBeforeUnmount, ref, watch } from "vue";
import { Play, Pause, Camera, CircleCheck, Square } from "lucide-vue-next";
import { careSteps, blockReason } from "@/utils/careTasks";
import { shortDate } from "@/utils/dates";
import CarePhotoField from "./CarePhotoField.vue";

const props = defineProps({
  pet:Object, today:String, locked:Boolean, form:String, uncertain:Boolean, busy:Boolean, error:String,
  canEarly:{type:Boolean,default:true}, inDetail:Boolean,
});
const emit = defineEmits(["act","step","form","retry","early","update:dirty"]);
const id = computed(() => props.pet.maChiTietDon);
const steps = computed(() => careSteps(props.pet,props.today));
const reason = computed(() => blockReason(props.pet,props.today));
// Khung chi tiết đã có ngày trả phòng và mục đón sớm riêng.
const staying = computed(() => props.inDetail && reason.value?.code === "HOTEL");
const reasons = ["Bé căng thẳng, cần nghỉ","Chờ khách đồng ý","Lông rối nặng"];
const root = ref(), readyButton = ref(), pauseButton = ref();
const invalid = ref(""), note = ref(""), photo = ref(null), code = ref(null);
const useCode = ref(false), processing = ref(false);
const hasDraft = computed(() => Boolean(
  props.form && (note.value.trim() || photo.value || processing.value || (code.value != null && code.value !== "")),
));

watch(hasDraft, value => emit("update:dirty", value), { flush: "sync", immediate: true });
onBeforeUnmount(() => {
  if (hasDraft.value) emit("update:dirty", false);
});

watch(() => props.form, (kind, old) => {
  note.value = "";
  invalid.value = "";
  photo.value = null;
  code.value = null;
  useCode.value = false;
  processing.value = false;
  if (kind) root.value.querySelector("textarea,input")?.focus();
  else (old === "pause" ? pauseButton : readyButton).value?.focus();
}, { flush:"post" });

function submit() {
  if (props.locked || processing.value) return;
  invalid.value = "";
  if (props.form === "pause") {
    if (!note.value.trim()) invalid.value = "Nhập lý do tạm dừng.";
    else emit("act",{hanhDong:"PAUSE",ghiChu:note.value.trim()});
  } else if (!reason.value) {
    if (photo.value) emit("act",{hanhDong:"READY",anhThanhPham:photo.value});
    else if (useCode.value && Number.isInteger(code.value) && code.value > 0)
      emit("act",{hanhDong:"READY",maNgoaiLeAnh:code.value});
    else invalid.value = "Chọn ảnh hoặc nhập mã miễn ảnh đã duyệt.";
  }
}
</script>
