<template>
  <div ref="root" class="space-y-2">
    <div v-if="steps.length && ['IN_PROGRESS','PAUSED'].includes(pet.trangThai)" role="group" aria-label="Các bước cần làm">
      <button v-for="step in steps" :key="step.key" type="button" role="checkbox" :aria-checked="step.done"
        class="flex min-h-11 w-full items-center gap-3 border-t border-stone-200 text-left text-sm font-semibold disabled:text-stone-600"
        :data-testid="step.comp ? 'complete-comp-'+step.comp.maThanhPhan : 'complete-extra-'+step.svc.maDichVuTrongDon"
        :disabled="locked || !!form || step.done || step.locked || pet.trangThai !== 'IN_PROGRESS'" @click="emit('step',step)">
        <component :is="step.done ? CircleCheck : Square" class="shrink-0" :size="20" aria-hidden="true" />
        <span :class="{ 'line-through': step.done }">{{ step.name }} {{ step.date ? ' · ' + shortDate(step.date) : '' }}</span>
      </button>
      <p class="text-xs text-stone-600">Tích rồi không bỏ được.</p>
    </div>
    <button v-if="['WAITING','PAUSED'].includes(pet.trangThai)" class="btn-primary w-full" :disabled="locked"
      :data-testid="'act-start-'+id" @click="emit('act',{hanhDong:pet.trangThai==='WAITING'?'START':'RESUME'})">
      <Play :size="17" />{{ pet.trangThai==='WAITING' ? 'Bắt đầu làm' : 'Làm tiếp' }}
    </button>
    <template v-else-if="pet.trangThai==='IN_PROGRESS'">
      <div v-if="!form" class="flex flex-wrap gap-2">
        <button ref="readyButton" class="btn-primary grow" :data-testid="'act-ready-'+id"
          :disabled="locked || !!reason" @click="emit('form','ready')"><Camera :size="18"/>Báo xong</button>
        <button ref="pauseButton" class="btn grow" :disabled="locked" :data-testid="'act-pause-'+id"
          @click="emit('form','pause')"><Pause :size="17"/>Tạm dừng</button>
      </div>
      <form v-else class="space-y-2 border-t pt-3" data-testid="action-form" @submit.prevent="submit"
        @keydown.esc.stop.prevent="!locked && emit('form',null)">
        <template v-if="form==='pause'">
          <label class="block font-bold">Vì sao tạm dừng {{ pet.tenThuCung }}?
            <textarea v-model="note" class="mt-2 block w-full rounded-xl border p-3 font-normal" data-testid="pause-note" maxlength="2000" :disabled="locked"></textarea>
          </label>
          <p v-if="invalid" role="alert" class="text-rose-800">{{ invalid }}</p>
          <div class="flex flex-wrap gap-1">
            <button v-for="text in reasons" :key="text" type="button" class="btn" :disabled="locked"
              @click="note=text; invalid=''">{{ text }}</button>
          </div>
        </template>
        <template v-else>
          <CarePhotoField v-show="!useCode" v-model="photo" v-model:busy="processing" label="Chụp hoặc chọn ảnh thành phẩm"
            input-testid="ready-photo-input" :disabled="locked" />
          <label v-if="useCode" class="block">Mã miễn ảnh do quản lý cấp
            <input v-model.number="code" data-testid="photo-exception-id" type="number" class="block min-h-11 w-full rounded-xl border px-3" :disabled="locked" />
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
      <p v-if="reason" data-testid="ready-blocked-hint" class="text-sm text-stone-700">
        {{ reason.text }}
        <button v-if="reason.code==='HOTEL' && canEarly" class="min-h-11 text-left font-bold text-primary-700 underline"
          data-testid="early-open" :disabled="locked" @click="emit('early')">Khách đón sớm thì bấm Khách muốn đón sớm.</button>
      </p>
    </template>
    <div v-if="uncertain" role="alert">Chưa rõ máy chủ đã nhận chưa.
      <button class="btn" data-testid="care-retry" :disabled="busy" @click="emit('retry')">Thử lại</button>
    </div>
    <p v-else-if="error" role="alert" class="text-rose-800">{{ error }}</p>
  </div>
</template>

<script setup>
import { computed, ref, watch } from "vue";
import { Play, Pause, Camera, CircleCheck, Square } from "lucide-vue-next";
import { careSteps, blockReason } from "@/utils/careTasks";
import { shortDate } from "@/utils/dates";
import CarePhotoField from "./CarePhotoField.vue";

const props = defineProps({
  pet:Object, today:String, locked:Boolean, form:String, uncertain:Boolean, busy:Boolean, error:String,
  canEarly:{type:Boolean,default:true},
});
const emit = defineEmits(["act","step","form","retry","early"]);
const id = computed(() => props.pet.maChiTietDon);
const steps = computed(() => careSteps(props.pet,props.today));
const reason = computed(() => blockReason(props.pet,props.today));
const reasons = ["Bé căng thẳng, cần nghỉ","Chờ khách đồng ý","Lông rối nặng"];
const root = ref(), readyButton = ref(), pauseButton = ref();
const invalid = ref(""), note = ref(""), photo = ref(null), code = ref(null);
const useCode = ref(false), processing = ref(false);

watch(() => props.form, (kind, old) => {
  note.value = invalid.value = "";
  photo.value = code.value = null;
  useCode.value = processing.value = false;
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
    else invalid.value = "Chọn ảnh thành phẩm hợp lệ hoặc nhập mã ngoại lệ ảnh đã duyệt.";
  }
}
</script>
