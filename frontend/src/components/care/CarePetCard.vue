<template>
  <article class="flex min-w-0 flex-col gap-3 rounded-2xl border border-app-border bg-app-surface p-4 shadow-card"
    :class="{'ring-2 ring-primary-600':selected}" :data-testid="'care-card-'+pet.maChiTietDon">
    <div class="flex flex-wrap items-center gap-x-3">
      <button class="inline-flex min-h-11 min-w-0 items-center gap-1 text-left font-heading text-xl font-extrabold hover:underline"
        :disabled="locked" :data-testid="'open-'+pet.maChiTietDon" :aria-label="'Xem chi tiết '+pet.tenThuCung"
        @click="emit('open',pet)">{{ pet.tenThuCung }}<ChevronRight :size="18" class="shrink-0"/></button>
      <span class="text-sm text-stone-600">{{ info }}</span>
    </div>
    <p v-if="showAssignee" class="text-sm">Phụ trách: {{ pet.tenNhanVienPhuTrach || 'Chưa phân công' }}
      <span v-if="tail"> · {{ pet.tenKhachHang }} {{ tail }}</span>
    </p>
    <p v-if="isAssignee && pet.ghiChuDiUng?.trim()" class="warning border-rose-200 bg-rose-50 text-rose-900" data-testid="care-allergy-note">
      <TriangleAlert :size="18"/><span><b>Dị ứng:</b> {{ pet.ghiChuDiUng }}</span>
    </p>
    <p v-if="isAssignee && healthNote(pet)" class="warning border-amber-200 bg-pastel-amber text-amber-900" data-testid="care-health-note">
      <TriangleAlert :size="18"/><span><b>Lưu ý sức khỏe:</b> {{ healthNote(pet) }}</span>
    </p>
    <p v-if="tasks.length"><b>Chăm sóc riêng:</b> {{ tasks.join(', ') }}</p>
    <p v-if="pet.canhBao?.muc && pet.canhBao.muc!=='NONE'" class="warning border-amber-200 bg-pastel-amber text-amber-900">
      <span><b>{{ formatEnumLabel('CustomerRiskLevel',pet.canhBao.muc) }}</b> {{ pet.canhBao.lyDo }}</span>
    </p>
    <p v-if="pet.trangThai==='PAUSED' && pauseReason(pet)" class="warning border-primary-200 bg-pastel-orange text-primary-900">
      <Pause :size="17"/><span><b>Đang dừng vì:</b> {{ pauseReason(pet) }}</span>
    </p>
    <div class="grow space-y-1">
      <p v-for="(svc,i) in services" :key="i" class="font-bold">{{ svc.maCombo || svc.thanhPhan?.length ? 'Combo:' : 'Spa:' }} {{ svc.tenDichVu }}</p>
      <p v-if="session" class="text-sm text-stone-600">
        {{ session.tenCa }}<span v-if="deadline && !late">, xong trước {{ localHourMinute(new Date(deadline)) }} ({{ duration }})</span><span v-else-if="session.ngay">{{ ' ' + shortDate(session.ngay) }}</span>
      </p>
      <p v-if="late" class="font-bold text-rose-800" data-testid="care-late">Trễ từ {{ shortDate(late) }}</p>
      <p v-if="pet.tenLoaiPhong || pet.maLoaiPhong"><b>Hotel:</b> {{ pet.tenLoaiPhong || 'Phòng lưu trú' }}</p>
      <p v-if="pet.ngayTraHotel" data-testid="care-hotel-checkout">Trả phòng: {{ shortDate(pet.ngayTraHotel) }}</p>
    </div>
    <CarePetActions v-if="canAct" :pet="pet" :today="today" :locked="locked" :busy="busy" :form="form" :can-early="canLog"
      :uncertain="uncertain" :error="error" @act="emit('act',$event)" @step="emit('step',$event)" @form="emit('form',$event)"
      @early="emit('early')" @retry="emit('retry')" @update:dirty="emit('form-dirty',$event)" />
  </article>
</template>
<script setup>
import { computed } from "vue";
import { ChevronRight, Pause, TriangleAlert } from "lucide-vue-next";
import { careTaskLabels, deadlineOf, healthNote, lateSince, nextSession, pauseReason, petSessions } from "@/utils/careTasks";
import { shortDate, localHourMinute } from "@/utils/dates";
import { formatEnumLabel } from "@/utils/formatters";
import CarePetActions from "./CarePetActions.vue";

const props = defineProps({
  pet:Object, today:String, nowMs:Number, showAssignee:Boolean, selected:Boolean, isAssignee:{type:Boolean,default:true},
  canAct:Boolean, canLog:Boolean, locked:Boolean, busy:Boolean, form:String, uncertain:Boolean, error:String,
});
const emit = defineEmits(["open","act","form","step","early","retry","form-dirty"]);
const tasks = computed(()=>careTaskLabels(props.pet));
const services = computed(()=>petSessions(props.pet).flatMap(s=>s.dichVu));
const session = computed(()=>nextSession(props.pet));
const deadline = computed(()=>deadlineOf(props.pet));
const late = computed(()=>lateSince(props.pet,props.today));
const tail = computed(()=>/^\d{4}$/.test(props.pet.soDienThoaiCuoi4) ? "••"+props.pet.soDienThoaiCuoi4 : "");
const info = computed(()=>{
  const {loaiPet,sizeChot,sizeThucTe,canNangChot} = props.pet;
  return [loaiPet && formatEnumLabel("PetType",loaiPet), (sizeChot || sizeThucTe) && "size "+(sizeChot || sizeThucTe),
    canNangChot && canNangChot+" kg"].filter(Boolean).join(", ");
});
const duration = computed(()=>{
  const mins = Math.round((Date.parse(deadline.value)-props.nowMs)/60000);
  return (mins < 0 ? "Quá hạn " : "Còn ")+formatDuration(Math.abs(mins));
});
function formatDuration(mins) {
  const days = Math.floor(mins / 1440);
  const hours = Math.floor((mins % 1440) / 60);
  const rem = mins % 60;
  if (days > 0) return hours > 0 ? `${days} ngày ${hours} giờ` : `${days} ngày`;
  if (hours > 0) return rem > 0 ? `${hours} giờ ${rem} phút` : `${hours} giờ`;
  return `${mins} phút`;
}
</script>
<style scoped>
.warning { @apply flex items-start gap-2 rounded-xl border p-3 text-sm; }
.warning svg { flex-shrink: 0; }
</style>
