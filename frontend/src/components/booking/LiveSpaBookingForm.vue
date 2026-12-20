<template>
  <form
    class="grid items-start gap-5"
    :class="internalMode ? 'grid-cols-1' : 'lg:grid-cols-[1fr_340px] max-lg:[&_:is(input,select,textarea,button)]:scroll-mb-28'"
    :aria-busy="busy"
    novalidate
    @submit.prevent="submit"
  >
    <div class="space-y-5 min-w-0">
      <p class="muted text-sm">
        {{ internalMode ? "Tạo lịch hẹn trực tiếp tại quầy (Spa, Combo, Hotel)." : "Chọn dịch vụ Spa/Combo, phòng lưu trú Hotel và khung giờ còn trống." }}
      </p>
      <div v-if="error" ref="errorSummary" class="rounded-lg border border-red-200 bg-red-50 px-3.5 py-2.5 text-sm text-red-800" role="alert" tabindex="-1">
        {{ error }}<ul v-if="errors.length" class="mt-1 list-disc pl-5"><li v-for="(item, i) in errors" :key="i"><a v-if="item.id" :href="`#${item.id}`" class="underline" @click.prevent="focusField(item.id)">{{ item.message ?? item }}</a><span v-else>{{ item.message ?? item }}</span></li></ul>
      </div>

      <!-- Step 0: Counter Customer Lookup (internalMode only) -->
      <CounterCustomerStep
        v-if="internalMode"
        v-model="contact"
        :selected-pet-ids="selectedPetIds"
        :disabled="busy || uncertain"
        :can-lookup="canLookup"
        @toggle-pet="toggleSuggestedPet"
        @add-new-pet="pets.push(newPet())"
        @customer-changed="removeSuggestedPets"
      />

      <!-- Step 1: Pets & Catalog Selection -->
      <fieldset v-for="(pet, i) in pets" :key="pet.key" :id="`pet-${pet.key}-panel`" class="panel space-y-4 min-w-0" :disabled="busy || uncertain">
        <div class="flex items-center justify-between gap-2">
          <legend class="text-sm font-semibold">
            Thú cưng {{ i + 1 }}
            <span v-if="pet.maThuCung" class="ml-1.5 text-xs font-normal text-stone-600">
              {{ pet.tenThuCung }} · {{ pet.loaiPet === "MEO" ? "Mèo" : "Chó" }} · Hồ sơ đã lưu
            </span>
          </legend>
          <button v-if="pets.length > 1" type="button" class="btn !py-1 text-xs" @click="requestRemovePet(pet)">Xóa thú cưng {{ i + 1 }}</button>
        </div>

        <div class="grid gap-3 sm:grid-cols-3">
          <template v-if="!pet.maThuCung">
            <label class="label">Tên thú cưng *<input v-model="pet.tenThuCung" data-testid="pet-name" class="field min-h-[44px]" required maxlength="100" :id="`pet-${pet.key}-name`" :aria-invalid="fieldErrors[`pet-${pet.key}-name`] ? 'true' : undefined" :aria-describedby="fieldErrors[`pet-${pet.key}-name`] ? `pet-${pet.key}-name-error` : undefined" /><p v-if="fieldErrors[`pet-${pet.key}-name`]" :id="`pet-${pet.key}-name-error`" class="error text-sm mt-1">{{ fieldErrors[`pet-${pet.key}-name`] }}</p></label>
            <label class="label">Loài *<select v-model="pet.loaiPet" class="field min-h-[44px]"><option value="CHO">Chó</option><option value="MEO">Mèo</option></select></label>
          </template>
          <div v-else class="sm:col-span-2 flex items-center rounded-lg border border-stone-200 bg-stone-50 px-3 py-2 text-xs font-medium text-zinc-900">
            {{ pet.tenThuCung }} · {{ pet.loaiPet === "MEO" ? "Mèo" : "Chó" }} · Hồ sơ đã lưu
          </div>
          <label class="label">
            Cân nặng khai báo (kg) *
            <input
              v-model.number="pet.canNangKhaiBao"
              data-testid="weight"
              class="field min-h-[44px] tabular-nums"
              type="number"
              min="0.1"
              max="150"
              step="0.1"
              required
              :placeholder="pet.lastWeight != null ? `Lần trước: ${pet.lastWeight} kg` : ''"
              :id="`pet-${pet.key}-weight`"
              :aria-invalid="fieldErrors[`pet-${pet.key}-weight`] ? 'true' : undefined"
              :aria-describedby="fieldErrors[`pet-${pet.key}-weight`] ? `pet-${pet.key}-weight-error` : undefined"
            />
            <p v-if="fieldErrors[`pet-${pet.key}-weight`]" :id="`pet-${pet.key}-weight-error`" class="error text-sm mt-1">{{ fieldErrors[`pet-${pet.key}-weight`] }}</p>
          </label>
        </div>

        <!-- Visual Combo Cards -->
        <div v-if="combos.length" class="space-y-2">
          <p class="text-xs font-semibold text-stone-600">Combo tiết kiệm (chọn Combo tự loại trừ dịch vụ lẻ trùng bên trong)</p>
          <div class="grid gap-2 sm:grid-cols-2">
            <button
              v-for="combo in combos"
              :key="combo.id"
              type="button"
              class="min-h-[44px] rounded-lg border p-3 text-left text-xs transition-colors focus-visible:outline-2 focus-visible:outline-teal-600"
              :aria-pressed="Number(pet.comboId) === combo.id ? 'true' : 'false'"
              :class="Number(pet.comboId) === combo.id ? 'border-orange-700 bg-orange-50' : 'border-stone-200 bg-white hover:border-orange-400'"
              :data-testid="`combo-card-${combo.id}`"
              @click="toggleComboCard(pet, combo.id)"
            >
              <div class="flex items-baseline justify-between gap-2">
                <strong class="text-zinc-900">{{ combo.tenCombo }}</strong>
                <span class="font-semibold text-orange-700 tabular-nums">{{ formatOptionPrice(combo, pet.canNangKhaiBao) }}</span>
              </div>
              <p v-if="combo.thanhPhan?.length" class="mt-1 text-[11px] text-stone-500">
                Gồm: {{ combo.thanhPhan.map(p => p.tenDichVu).join(' + ') }}
              </p>
            </button>
          </div>
        </div>

        <!-- Visual Service Cards (multi-select) -->
        <div v-if="services.length" class="space-y-2">
          <p class="text-xs font-semibold text-stone-600">Dịch vụ Spa lẻ (chọn được nhiều dịch vụ)</p>
          <p class="muted text-xs">Cắt tỉa được thực hiện kèm tắm sấy — chọn combo khi đặt lịch.</p>
          <div class="grid gap-2 sm:grid-cols-2">
            <button
              v-for="service in services"
              :key="service.id"
              type="button"
              class="min-h-[44px] rounded-lg border p-3 text-left text-xs transition-colors focus-visible:outline-2 focus-visible:outline-teal-600"
              :aria-pressed="pet.serviceIds.includes(service.id) ? 'true' : 'false'"
              :disabled="isCoveredByCombo(pet, service.id)"
              :class="isCoveredByCombo(pet, service.id)
                ? 'cursor-not-allowed border-stone-200 bg-stone-100 text-stone-400'
                : pet.serviceIds.includes(service.id)
                  ? 'border-orange-700 bg-orange-50'
                  : 'border-stone-200 bg-white hover:border-orange-400'"
              :data-testid="`service-card-${service.id}`"
              @click="toggleServiceCard(pet, service.id)"
            >
              <div class="flex items-baseline justify-between gap-2">
                <strong class="text-zinc-900">{{ service.tenDichVu }}</strong>
                <span class="font-semibold text-orange-700 tabular-nums">{{ formatOptionPrice(service, pet.canNangKhaiBao) }}</span>
              </div>
              <div class="mt-1 flex items-center justify-between text-[11px]">
                <span v-if="service.thoiLuongPhut" class="tabular-nums text-stone-500">{{ service.thoiLuongPhut }} phút</span>
                <span v-if="isCoveredByCombo(pet, service.id)" class="rounded bg-amber-100 px-1.5 py-0.5 font-medium text-amber-900" data-testid="covered-by-combo-tag">
                  Đã có trong Combo
                </span>
              </div>
            </button>
          </div>
        </div>

        <!-- Visual Room Cards -->
        <div v-if="rooms.length" class="space-y-2">
          <p class="text-xs font-semibold text-stone-600">Lưu trú Hotel (tùy chọn)</p>
          <div class="grid gap-2 sm:grid-cols-2">
            <button
              type="button"
              data-testid="room-card-none"
              class="min-h-[44px] rounded-lg border p-3 text-left text-xs transition-colors focus-visible:outline-2 focus-visible:outline-teal-600"
              :aria-pressed="!toPositiveNumber(pet.roomId) ? 'true' : 'false'"
              :class="!toPositiveNumber(pet.roomId) ? 'border-orange-700 bg-orange-50' : 'border-stone-200 bg-white hover:border-orange-400'"
              @click="pet.roomId = ''"
            >
              <div class="flex items-baseline justify-between gap-2">
                <strong class="text-zinc-900">Không lưu trú</strong>
                <span class="font-semibold text-stone-600 tabular-nums">0 ₫</span>
              </div>
            </button>
            <button
              v-for="room in rooms"
              :key="room.id"
              type="button"
              :data-testid="`room-card-${room.id}`"
              class="min-h-[44px] rounded-lg border p-3 text-left text-xs transition-colors focus-visible:outline-2 focus-visible:outline-teal-600"
              :aria-pressed="Number(pet.roomId) === room.id ? 'true' : 'false'"
              :class="Number(pet.roomId) === room.id ? 'border-orange-700 bg-orange-50' : 'border-stone-200 bg-white hover:border-orange-400'"
              @click="pet.roomId = Number(pet.roomId) === room.id ? '' : room.id"
            >
              <div class="flex items-baseline justify-between gap-2">
                <strong class="text-zinc-900">{{ room.tenPhong }}</strong>
                <span class="font-semibold text-orange-700 tabular-nums">{{ formatVnd(room.giaTheoNgay) }}/đêm</span>
              </div>
            </button>
          </div>
        </div>

        <p v-if="fieldErrors[`pet-${pet.key}-services`]" :id="`pet-${pet.key}-services-error`" role="alert" class="error text-sm">{{ fieldErrors[`pet-${pet.key}-services`] }}</p>

        <p class="muted text-xs tabular-nums">
          Ước tính cho thú cưng này: <strong>{{ estimate(pet) }}</strong>
          <span v-if="petDurationMinutes(pet) > 0"> · Thời lượng Spa: {{ petDurationMinutes(pet) }} phút</span>
          · Giá chính thức chốt khi tiếp nhận.
        </p>

        <div class="grid gap-3 sm:grid-cols-2">
          <label class="label">Ghi chú dị ứng<input v-model="pet.ghiChuDiUng" class="field" maxlength="1000" /></label>
          <div class="label" data-testid="vaccination-upload">
            Ảnh giấy tiêm chủng (nếu có)
            <span class="flex flex-wrap items-center gap-2">
              <label class="btn cursor-pointer text-xs focus-within:outline-2 focus-within:outline-teal-600">
                <input type="file" class="sr-only" accept="image/jpeg,image/png,image/webp" @change="setFile(pet, $event)" />
                Chọn ảnh<span class="sr-only"> giấy tiêm chủng cho thú cưng {{ i + 1 }}</span>
              </label>
              <span class="min-w-0 truncate text-xs font-normal text-stone-600">{{ pet.vaccinationFile?.name || "Chưa chọn ảnh" }}</span>
            </span>
          </div>
        </div>
      </fieldset>

      <button type="button" class="btn" :disabled="busy || uncertain" @click="pets.push(newPet())">+ Thêm thú cưng</button>

      <!-- Step 2: Date, Shift & Availability -->
      <fieldset id="date-slot-section" class="panel space-y-4 min-w-0" :disabled="busy || uncertain">
        <legend class="text-sm font-semibold">Ngày &amp; ca mang thú cưng đến</legend>

        <BookingSlotPicker
          v-model="slot"
          :rows="rows"
          :today="today"
          :last-day="lastDay"
          :disabled="busy || uncertain"
          @add-day="handleAddSlotDay"
          @retry="retry"
        />

        <HotelCheckoutPicker
          v-if="hasHotel && slot"
          v-model="checkoutDate"
          :rows="rows"
          :intake-date="slot.ngay"
          :last-day="lastDay"
          :disabled="busy || uncertain"
          @add-day="handleAddCheckoutDay"
        />

        <div class="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-stone-200 bg-stone-50 px-3 py-2 text-xs" role="status" aria-live="polite">
          <span>
            <template v-if="availabilityState === 'checking'">Đang kiểm tra sức chứa ca &amp; phòng trống…</template>
            <template v-else-if="availabilityState === 'ok'">Đủ chỗ cho lịch đã chọn. Chỗ được xác nhận khi lưu thành công.</template>
            <template v-else-if="availabilityState === 'blocked'">Chưa đủ chỗ cho lịch đã chọn. Vui lòng điều chỉnh ca hoặc phòng.</template>
            <template v-else-if="availabilityState === 'error'">Không kiểm tra được sức chứa. Bấm Cập nhật lại để thử.</template>
            <template v-else>Chọn thú cưng, dịch vụ và ca để tự động kiểm tra sức chứa.</template>
            <span v-if="availabilityError" data-testid="availability-error" class="block font-medium text-red-700">{{ availabilityError }}</span>
          </span>
          <button
            type="button"
            data-testid="availability"
            class="btn min-h-[44px] text-xs focus-visible:outline-2 focus-visible:outline-teal-600"
            :disabled="availabilityState === 'checking' || !canCheck"
            @click="check"
          >
            {{ availabilityState === "checking" ? "Đang kiểm tra…" : "Cập nhật lại" }}
          </button>
        </div>

        <!-- Detailed Capacity Feedback Card from E03 -->
        <div v-if="availabilityInfo" data-testid="capacity-summary" class="rounded-lg border border-stone-200 bg-stone-50 p-3 text-xs space-y-2">
          <div class="flex flex-wrap items-center justify-between gap-2">
            <strong>Tình trạng sức chứa ca đã chọn</strong>
            <span class="tabular-nums text-stone-700">
              Còn <strong>{{ availabilityInfo.slotConLai ?? "—" }}</strong> suất Spa · <strong>{{ availabilityInfo.phutConLai ?? "—" }}</strong> phút
              <span v-if="totalSpaMinutes > 0"> (đơn cần {{ totalSpaMinutes }} phút)</span>
            </span>
          </div>
          <p v-if="minutesInsufficient" class="font-medium text-red-700 tabular-nums">
            Thiếu thời gian chăm sóc (cần {{ totalSpaMinutes }} phút, ca chỉ còn {{ availabilityInfo.phutConLai }} phút). Vui lòng chọn ca khác.
          </p>
          <div v-if="availabilityInfo.phong?.length" class="flex flex-wrap gap-1.5 pt-1">
            <span
              v-for="(rm, idx) in availabilityInfo.phong"
              :key="idx"
              class="rounded border px-2 py-0.5 tabular-nums"
              :class="rm.suatConLai <= 0 ? 'border-red-200 bg-red-50 text-red-800' : 'border-emerald-200 bg-emerald-50 text-emerald-900'"
            >
              {{ roomName(rm.maLoaiPhong) }} · Đêm {{ shortDate(rm.ngay) }}: {{ rm.suatConLai <= 0 ? "Hết phòng" : `còn ${rm.suatConLai}` }}
            </span>
          </div>
        </div>
      </fieldset>

      <!-- Step 3: Contact (public mode only; internalMode uses Step 0) -->
      <fieldset v-if="!internalMode" class="panel grid gap-4 sm:grid-cols-3 min-w-0" :disabled="busy || uncertain">
        <legend class="text-sm font-semibold">Thông tin liên hệ</legend>
        <label class="label">
          Họ và tên *
          <input v-model="contact.hoTen" data-testid="name" class="field min-h-[44px]" required maxlength="100" autocomplete="name"
            id="contact-name"
            :aria-invalid="fieldErrors['contact-name'] ? 'true' : undefined"
            :aria-describedby="fieldErrors['contact-name'] ? 'contact-name-error' : undefined"
          />
          <p v-if="fieldErrors['contact-name']" id="contact-name-error" class="error text-sm mt-1">{{ fieldErrors['contact-name'] }}</p>
        </label>
        <label class="label">
          Số điện thoại *
          <input
            v-model="contact.soDienThoai"
            data-testid="phone"
            id="contact-phone"
            class="field min-h-[44px] tabular-nums"
            type="tel"
            inputmode="numeric"
            required
            autocomplete="tel"
            pattern="[0-9]{10}"
            :aria-invalid="phoneError ? 'true' : undefined"
            :aria-describedby="phoneError ? 'public-phone-error' : undefined"
            @blur="contactTouched.phone = true"
          />
          <span v-if="phoneError" id="public-phone-error" class="mt-1 text-xs text-red-700">{{ phoneError }}</span>
        </label>
        <label class="label">
          Email *
          <input
            v-model="contact.email"
            data-testid="email"
            id="contact-email"
            class="field min-h-[44px]"
            type="email"
            required
            autocomplete="email"
            :aria-invalid="emailError ? 'true' : undefined"
            :aria-describedby="emailError ? 'public-email-error' : undefined"
            @blur="contactTouched.email = true"
          />
          <span v-if="emailError" id="public-email-error" class="mt-1 text-xs text-red-700">{{ emailError }}</span>
        </label>
      </fieldset>
    </div>

    <!-- Summary Aside -->
    <aside class="panel space-y-3 text-sm" :class="{ 'sticky top-20': !internalMode }">
      <h3 class="text-sm font-semibold">Tóm tắt đặt lịch</h3>
      <div class="space-y-1.5 text-xs text-stone-600 tabular-nums">
        <div class="flex justify-between"><span>Ngày tiếp nhận</span><strong class="text-zinc-900">{{ slot ? dateLabel(slot.ngay) : "Chưa chọn" }}</strong></div>
        <div v-if="hasHotel" class="flex justify-between"><span>Ngày trả Hotel</span><strong class="text-zinc-900">{{ checkoutDate ? dateLabel(checkoutDate) : "Chưa chọn" }}</strong></div>
        <div v-if="selectedShift" class="flex justify-between"><span>Ca tiếp nhận</span><strong class="text-zinc-900">{{ selectedShift.tenCa }}</strong></div>
        <div v-if="totalSpaMinutes > 0" class="flex justify-between"><span>Tổng thời lượng Spa</span><strong class="text-zinc-900">{{ totalSpaMinutes }} phút</strong></div>
      </div>
      <div class="border-t border-stone-200 pt-2.5 flex justify-between font-semibold tabular-nums">
        <span>Tạm tính</span>
        <span class="text-orange-700">{{ totalEstimated > 0 ? formatVnd(totalEstimated) : "Chưa có giá" }}</span>
      </div>
      <p v-if="estimatedDeposit > 0" class="rounded-lg border border-amber-200 bg-amber-50 px-3 py-2 text-xs text-amber-900 tabular-nums" data-testid="deposit-estimate">
        Đơn có lưu trú Hotel cần đặt cọc tạm tính {{ depositRatePercent }}%: <strong>{{ formatVnd(estimatedDeposit) }}</strong>. Số tiền chính xác hiển thị sau khi gửi.
      </p>
      <p v-if="uncertain" role="status" class="text-xs text-amber-800">Chưa xác định kết quả lưu. Thử lại cùng yêu cầu hoặc tra cứu trước khi đặt yêu cầu khác.</p>
      <button
        class="btn-primary min-h-[44px] w-full justify-center focus-visible:outline-2 focus-visible:outline-teal-600"
        :class="{ 'max-lg:hidden': !internalMode }"
        type="submit"
        :disabled="submitDisabled"
      >
        {{ submitLabel }}
      </button>
    </aside>
    <!-- Mobile: keep estimate + submit reachable without scrolling back to the summary. -->
    <div
      v-if="!internalMode"
      data-testid="mobile-submit-bar"
      class="lg:hidden sticky bottom-0 z-20 flex items-center justify-between gap-3 rounded-t-xl border border-stone-200 bg-white/95 px-4 pt-3 shadow-[0_-4px_12px_rgba(0,0,0,0.06)] backdrop-blur"
      style="padding-bottom: max(0.75rem, env(safe-area-inset-bottom))"
    >
      <p class="min-w-0 text-xs tabular-nums text-stone-600">
        Tạm tính<br /><strong class="text-sm text-orange-700">{{ totalEstimated > 0 ? formatVnd(totalEstimated) : "Chưa có giá" }}</strong>
      </p>
      <button
        class="btn-primary min-h-[44px] shrink-0 justify-center focus-visible:outline-2 focus-visible:outline-teal-600"
        type="submit"
        :disabled="submitDisabled"
      >
        {{ submitLabel }}
      </button>
    </div>
    <Dialog
      :visible="!!pendingRemoval"
      modal
      header="Bỏ thú cưng khỏi đơn?"
      :style="{ width: 'min(92vw, 26rem)' }"
      @update:visible="v => { if (!v) pendingRemoval = null; }"
    >
      <div v-if="pendingRemoval" data-testid="remove-pet-dialog" class="space-y-4">
        <p class="text-sm">Bỏ <strong>{{ pendingRemoval.tenThuCung || `thú cưng ${pets.indexOf(pendingRemoval) + 1}` }}</strong> khỏi đơn? Thông tin, dịch vụ, phòng và ảnh đã nhập cho bé sẽ mất.</p>
        <div class="flex flex-wrap justify-end gap-2">
          <button type="button" class="btn" data-testid="remove-pet-cancel" @click="pendingRemoval = null">Giữ lại</button>
          <button type="button" class="btn-danger" data-testid="remove-pet-confirm" @click="confirmRemoval">Bỏ khỏi đơn</button>
        </div>
      </div>
    </Dialog>
  </form>
</template>
<script setup>
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from "vue";
import Dialog from "primevue/dialog";
import { catalogService } from "@/services/api/catalogService";
import { callOperation } from "@/services/api/operationClient";
import { bookingService, createCustomerBooking } from "@/services/api/bookingService";
import { firstOpenCheckout, isBookable, useBookingSlots } from "@/composables/useBookingSlots";
import { addDays, dateLabel } from "@/utils/dates";
import { estimatePet } from "@/utils/pricing";
import { validateImage } from "@/utils/bookingRules";
import BookingSlotPicker from "./BookingSlotPicker.vue";
import HotelCheckoutPicker from "./HotelCheckoutPicker.vue";
import CounterCustomerStep from "./CounterCustomerStep.vue";

const props = defineProps({
  internalMode: Boolean,
  initialPhone: { type: String, default: "" },
  initialCustomerId: { type: Number, default: undefined },
  canLookup: { type: Boolean, default: true },
  preselect: { type: Object, default: null },
});
const emit = defineEmits(["created"]);

const { rows, loadInitial, addDay, retry, rowFor, today, lastDay } = useBookingSlots();
const slot = ref(null);
const checkoutDate = ref("");
const catalog = ref({ services: [], combos: [], rooms: [], khoangSize: [] });
const contact = ref({ hoTen: "", soDienThoai: props.initialPhone || "", email: "", maKhachHang: props.initialCustomerId });
const newPet = (preset = null) => ({
  key: crypto.randomUUID(),
  maThuCung: preset?.maThuCung ?? undefined,
  tenThuCung: preset?.tenThuCung ?? "",
  loaiPet: preset?.loaiPet ?? "CHO",
  giong: preset?.giong ?? undefined,
  lastWeight: preset?.canNang ?? null,
  canNangKhaiBao: null,
  serviceIds: [],
  comboId: "",
  roomId: "",
  ghiChuDiUng: preset?.ghiChuDiUng ?? "",
  savedAllergyNote: preset?.ghiChuDiUng ?? "",
  vaccinationFile: null,
});
const pets = ref([newPet()]), error = ref(""), errors = ref([]), errorSummary = ref(null), pendingRemoval = ref(null);
const fieldErrors = ref({});
const clientSummary = ref(false); // true while the summary holds client-validation errors (not server errors)
const busy = ref(false), uncertain = ref(false), availabilityState = ref("idle"), submitted = ref(false);
const contactTouched = ref({ phone: false, email: false });
const phoneError = computed(() => {
  if (!contactTouched.value.phone) return "";
  return /^[0-9]{10}$/.test(String(contact.value.soDienThoai || "").trim())
    ? ""
    : "Số điện thoại phải gồm đúng 10 chữ số.";
});
const emailError = computed(() => {
  if (!contactTouched.value.email) return "";
  return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(String(contact.value.email || "").trim())
    ? ""
    : "Email chưa đúng định dạng.";
});
const availabilityInfo = ref(null);
const availabilityError = ref(""); // capacity feedback, kept apart from the validation/server summary
let inputSequence = 0, command = null, checkTimer = null;

const selectedPetIds = computed(() => pets.value.map(pet => pet.maThuCung).filter(Boolean));

const services = computed(() => catalog.value.services.filter(item => item.isActive !== false && item.loaiDichVu !== "SPA_ADVANCED"));
const combos = computed(() => (catalog.value.combos ?? []).filter(item => item.isActive !== false));
const rooms = computed(() => (catalog.value.rooms ?? []).filter(item => item.isActive !== false));
const hasHotel = computed(() => pets.value.some(pet => Number(pet.roomId) > 0));
const selectedShift = computed(() => (slot.value ? rowFor(slot.value.ngay)?.shifts.find(shift => shift.maCa === slot.value.maCa) : undefined));
const minutesInsufficient = computed(() => availabilityInfo.value?.phutConLai != null && totalSpaMinutes.value > availabilityInfo.value.phutConLai);
const canCheck = computed(() => {
  if (!slot.value || !selectedShift.value || !isBookable(selectedShift.value, slot.value.ngay)) return false;
  if (!pets.value.length) return false;
  for (const pet of pets.value) {
    const sIds = (pet.serviceIds ?? []).map(toPositiveNumber).filter(Boolean);
    const cId = toPositiveNumber(pet.comboId);
    const rId = toPositiveNumber(pet.roomId);
    if (!(pet.canNangKhaiBao > 0)) return false;
    if (!sIds.length && !cId && !rId) return false;
  }
  if (hasHotel.value && (!checkoutDate.value || checkoutDate.value <= slot.value.ngay)) return false;
  return true;
});
const submitDisabled = computed(() => {
  if (busy.value) return true;
  if (uncertain.value) return false;
  return availabilityState.value === "checking" || availabilityState.value === "blocked" || minutesInsufficient.value;
});
const submitLabel = computed(() => busy.value ? "Đang gửi…" : uncertain.value ? "Thử lại yêu cầu" : props.internalMode ? "Tạo đơn tại quầy" : "Gửi yêu cầu đặt lịch");

function isCoveredByCombo(pet, serviceId) {
  const cId = Number(pet.comboId);
  if (!cId) return false;
  const combo = combos.value.find(c => c.id === cId);
  return Boolean(combo?.thanhPhan?.some(part => (part.maDichVu ?? part.id) === serviceId));
}
function toggleComboCard(pet, comboId) {
  if (Number(pet.comboId) === comboId) {
    pet.comboId = "";
    return;
  }
  pet.comboId = comboId;
  const combo = combos.value.find(c => c.id === comboId);
  const covered = new Set((combo?.thanhPhan ?? []).map(part => part.maDichVu ?? part.id));
  pet.serviceIds = (pet.serviceIds ?? []).filter(id => !covered.has(id));
}
function toggleServiceCard(pet, serviceId) {
  if (isCoveredByCombo(pet, serviceId)) return;
  const list = pet.serviceIds ?? [];
  if (list.includes(serviceId)) {
    pet.serviceIds = list.filter(id => id !== serviceId);
  } else {
    pet.serviceIds = [...list, serviceId];
  }
}
function formatOptionPrice(item, weight) {
  if (!(Number(weight) > 0)) return "Nhập cân nặng để xem giá";
  try {
    if (Array.isArray(item.bangGia) && item.bangGia.length && catalog.value.khoangSize?.length) {
      const band = catalog.value.khoangSize.find(({ tuKg, denKg }) => weight >= tuKg && (denKg === null || weight < denKg));
      const matched = item.bangGia.find(({ maSize }) => maSize === band?.maSize);
      if (matched) return formatVnd(matched.donGia);
    }
    const min = item.giaCombo ?? item.giaCoBan;
    return min != null ? `Từ ${formatVnd(min)}` : "";
  } catch {
    return "";
  }
}
function petDurationMinutes(pet) {
  let total = 0;
  const cId = toPositiveNumber(pet.comboId);
  if (cId) {
    const combo = combos.value.find(c => c.id === cId);
    total += (combo?.thanhPhan ?? []).reduce((sum, p) => sum + (p.thoiLuongPhut ?? 0), 0);
  }
  for (const sId of (pet.serviceIds ?? []).map(toPositiveNumber).filter(Boolean)) {
    total += services.value.find(s => s.id === sId)?.thoiLuongPhut ?? 0;
  }
  return total;
}
const totalSpaMinutes = computed(() => pets.value.reduce((sum, pet) => sum + petDurationMinutes(pet), 0));

watch([() => props.initialPhone, () => props.initialCustomerId], ([phone, customerId]) => {
  if (!phone) return;
  contact.value = { ...contact.value, soDienThoai: phone, maKhachHang: customerId };
}, { immediate: true });

function isBlankPet(pet) {
  return !pet.maThuCung && !hasPetData(pet); // W2-R06: same "has data" rule as removal, so a photo or allergy note is never replaced
}

function toggleSuggestedPet(suggested) {
  const existingIndex = pets.value.findIndex(pet => pet.maThuCung === suggested.maThuCung);
  if (existingIndex !== -1) {
    requestRemovePet(pets.value[existingIndex]);
    return;
  }
  const entry = newPet(suggested);
  if (pets.value.length === 1 && isBlankPet(pets.value[0])) {
    pets.value = [entry];
  } else {
    pets.value.push(entry);
  }
}

// W2-R02: anything the user typed or picked asks first; a saved profile alone is restorable with one click.
function hasPetData(pet) {
  return Boolean((!pet.maThuCung && (pet.tenThuCung || pet.giong)) || pet.canNangKhaiBao > 0 || pet.serviceIds?.length
    || pet.comboId || pet.roomId || pet.vaccinationFile || pet.ghiChuDiUng !== pet.savedAllergyNote);
}
function requestRemovePet(pet) {
  if (hasPetData(pet)) pendingRemoval.value = pet;
  else removePet(pet);
}
function removePet(pet) {
  const index = pets.value.indexOf(pet);
  if (index !== -1) pets.value.splice(index, 1);
  if (!pets.value.length) pets.value = [newPet()];
}
function confirmRemoval() {
  if (pendingRemoval.value) removePet(pendingRemoval.value);
  pendingRemoval.value = null;
}

// Public services page → /booking?dichVu|combo|phong=<id>: applied once, to pet 1, only while untouched.
let preselectApplied = false;
function applyPreselect() {
  const q = props.preselect;
  // Called only after a successful catalog load; each id is matched against its own active list (W2-R04).
  if (preselectApplied || props.internalMode || !q) return;
  preselectApplied = true;
  const pet = pets.value[0];
  if (!pet || !isBlankPet(pet)) return;
  const serviceId = toPositiveNumber(q.dichVu), comboId = toPositiveNumber(q.combo), roomId = toPositiveNumber(q.phong);
  if (serviceId && services.value.some(s => s.id === serviceId)) pet.serviceIds = [serviceId];
  else if (comboId && combos.value.some(c => c.id === comboId)) pet.comboId = comboId;
  else if (roomId && rooms.value.some(r => r.id === roomId)) pet.roomId = roomId;
}

function removeSuggestedPets() {
  if (!pets.value.some(pet => pet.maThuCung)) return;
  pets.value = pets.value.filter(pet => !pet.maThuCung);
  if (!pets.value.length) pets.value = [newPet()];
}

watch([hasHotel, slot], () => {
  if (hasHotel.value && slot.value && (!checkoutDate.value || checkoutDate.value <= slot.value.ngay)) {
    checkoutDate.value = firstOpenCheckout(rows.value, slot.value.ngay) || addDays(slot.value.ngay, 1);
  }
}, { flush: "sync" });

function roomName(maLoaiPhong) {
  return catalog.value.rooms.find(room => room.id === Number(maLoaiPhong))?.tenPhong || `Loại phòng ${maLoaiPhong}`;
}

function shortDate(ngay) {
  return dateLabel(ngay).slice(0, 5);
}

async function handleAddSlotDay(ngay) {
  try {
    await addDay(ngay);
  } catch (e) {
    await showError(e);
  }
}

async function handleAddCheckoutDay(ngay) {
  try {
    const row = await addDay(ngay);
    if (row?.status === "ready" && row.open) checkoutDate.value = ngay;
    else if (row?.status === "ready") await showError(new Error("Ngày trả đã chọn nghỉ nhận/trả khách."));
  } catch (e) {
    await showError(e);
  }
}

async function showError(e) { clientSummary.value = false; error.value = e.message || "Không thể xử lý yêu cầu."; errors.value = e.errors ?? []; await nextTick(); errorSummary.value?.focus(); }

function scheduleCheck() {
  if (checkTimer) {
    clearTimeout(checkTimer);
    checkTimer = null;
  }
  availabilityError.value = "";
  if (!canCheck.value) {
    availabilityState.value = "idle";
    availabilityInfo.value = null;
    return;
  }
  availabilityState.value = "checking";
  checkTimer = setTimeout(() => {
    checkTimer = null;
    check();
  }, 250);
}

watch([slot, checkoutDate, pets], () => {
  inputSequence++;
  if (!uncertain.value) command = null;
  scheduleCheck();
}, { deep: true, flush: "sync" });

watch(contact, () => {
  if (!uncertain.value) command = null;
}, { deep: true, flush: "sync" });

// After the first submit, drop errors the user has fixed (inline and summary). Errors not yet
// reported (e.g. a pet added later) wait for the next submit; server summaries are left alone.
watch([pets, slot, checkoutDate, contact], () => {
  if (!submitted.value) return;
  const { list, fe } = validateForm();
  const next = {};
  for (const key of Object.keys(fieldErrors.value)) {
    if (fe[key]) next[key] = fe[key];
  }
  fieldErrors.value = next;
  if (!clientSummary.value) return;
  const shown = new Set(errors.value.map(e => e.id));
  errors.value = list.filter(e => shown.has(e.id));
  if (!errors.value.length) { error.value = ""; clientSummary.value = false; }
}, { deep: true, flush: "sync" });

function toPositiveNumber(value) {
  const n = Number(value);
  return Number.isInteger(n) && n > 0 ? n : undefined;
}

function demand() {
  if (!slot.value || !selectedShift.value || !isBookable(selectedShift.value, slot.value.ngay)) throw new Error("Chọn ca còn nhận khách.");
  if (!pets.value.length) throw new Error("Cần ít nhất một thú cưng.");
  for (const pet of pets.value) {
    const sIds = (pet.serviceIds ?? []).map(toPositiveNumber).filter(Boolean);
    const cId = toPositiveNumber(pet.comboId);
    const rId = toPositiveNumber(pet.roomId);
    if (!(pet.canNangKhaiBao > 0)) throw new Error("Nhập cân nặng hợp lệ cho từng thú cưng.");
    if (!sIds.length && !cId && !rId) throw new Error("Chọn ít nhất một dịch vụ Spa, Combo hoặc phòng Hotel cho từng thú cưng.");
  }
  const effectiveNgayTra = hasHotel.value ? checkoutDate.value : slot.value.ngay;
  if (hasHotel.value && effectiveNgayTra <= slot.value.ngay) {
    throw new Error("Ngày trả Hotel phải sau ngày nhận.");
  }
  return {
    maKhungGio: selectedShift.value.maKhungGio,
    ngayTra: effectiveNgayTra,
    maKhachHang: props.internalMode ? contact.value.maKhachHang : undefined,
    thuCung: pets.value.map((pet) => {
      const sIds = (pet.serviceIds ?? []).map(toPositiveNumber).filter(Boolean);
      const cId = toPositiveNumber(pet.comboId);
      const rId = toPositiveNumber(pet.roomId);
      const dichVu = [];
      if (cId) dichVu.push({ maCombo: cId, maKhungGio: selectedShift.value.maKhungGio });
      for (const sId of sIds) dichVu.push({ maDichVu: sId, maKhungGio: selectedShift.value.maKhungGio });
      const entry = {
        maThuCung: pet.maThuCung,
        giong: pet.giong,
        canNangKhaiBao: pet.canNangKhaiBao,
        ghiChuDiUng: pet.ghiChuDiUng,
        maLoaiPhong: rId,
        dichVu,
        vaccinationFile: pet.vaccinationFile,
      };
      if (!pet.maThuCung) {
        entry.tenThuCung = pet.tenThuCung;
        entry.loaiPet = pet.loaiPet;
      }
      return entry;
    }),
  };
}
async function check() {
  if (checkTimer) {
    clearTimeout(checkTimer);
    checkTimer = null;
  }
  const sequence = inputSequence; availabilityError.value = ""; availabilityState.value = "checking"; availabilityInfo.value = null;
  if (!clientSummary.value) error.value = "";
  try {
    const response = await callOperation("checkAvailability", demand(), true);
    if (sequence !== inputSequence) return;
    if (response?.data) availabilityInfo.value = response.data;
    if (!response.success) throw new Error(response.message || "Chưa thể kiểm tra sức chứa.");
    if (!response.data.coTheDat) {
      availabilityState.value = "blocked";
      availabilityError.value = response.data.lyDo || "Chưa thể đặt ca này.";
      return;
    }
    availabilityState.value = minutesInsufficient.value ? "blocked" : "ok";
  }
  catch (e) {
    if (sequence === inputSequence) {
      availabilityState.value = "error";
      // Keep validation errors the user still has to fix; otherwise report as before.
      if (clientSummary.value) availabilityError.value = e.message || "Chưa thể kiểm tra sức chứa.";
      else await showError(e);
    }
  }
}
// Router scrollBehavior resets to top on hash navigation, so move focus manually.
function focusField(id) {
  const el = document.getElementById(id);
  if (!el) return;
  const target = el.matches("input, select, textarea, button") ? el : el.querySelector("input:not([disabled]), select:not([disabled]), button:not([disabled])");
  el.scrollIntoView?.({ block: "center" });
  (target ?? el).focus?.();
}
function validateForm() {
  const list = [], fe = {};
  for (let i = 0; i < pets.value.length; i++) {
    const pet = pets.value[i];
    const label = `Thú cưng ${i + 1}`;
    if (!pet.maThuCung && !String(pet.tenThuCung ?? "").trim()) {
      list.push({ id: `pet-${pet.key}-name`, message: `${label}: Nhập tên thú cưng` });
      fe[`pet-${pet.key}-name`] = "Tên thú cưng là bắt buộc";
    }
    if (!(pet.canNangKhaiBao > 0)) {
      list.push({ id: `pet-${pet.key}-weight`, message: `${label}: Nhập cân nặng` });
      fe[`pet-${pet.key}-weight`] = "Cân nặng phải lớn hơn 0";
    } else if (!/^\d+(\.\d{1,2})?$/.test(String(pet.canNangKhaiBao))) {
      list.push({ id: `pet-${pet.key}-weight`, message: `${label}: Cân nặng tối đa 2 chữ số thập phân` });
      fe[`pet-${pet.key}-weight`] = "Cân nặng tối đa 2 chữ số thập phân";
    } else if (pet.canNangKhaiBao > 150) {
      list.push({ id: `pet-${pet.key}-weight`, message: `${label}: Cân nặng tối đa 150 kg` });
      fe[`pet-${pet.key}-weight`] = "Cân nặng tối đa 150 kg";
    }
    const sIds = (pet.serviceIds ?? []).map(toPositiveNumber).filter(Boolean);
    if (!sIds.length && !toPositiveNumber(pet.comboId) && !toPositiveNumber(pet.roomId)) {
      list.push({ id: `pet-${pet.key}-panel`, message: `${label}: Chọn ít nhất một dịch vụ hoặc phòng` });
      fe[`pet-${pet.key}-services`] = "Chọn ít nhất một dịch vụ, Combo hoặc phòng Hotel";
    }
  }
  if (!slot.value) list.push({ id: "date-slot-section", message: "Chọn ngày và ca" });
  if (hasHotel.value && slot.value && (!checkoutDate.value || checkoutDate.value <= slot.value.ngay)) {
    list.push({ id: "date-slot-section", message: "Ngày trả Hotel phải sau ngày tiếp nhận" });
  }
  if (!props.internalMode) {
    if (!String(contact.value.hoTen ?? "").trim()) {
      list.push({ id: "contact-name", message: "Nhập họ và tên" });
      fe["contact-name"] = "Họ và tên là bắt buộc";
    }
    if (!/^[0-9]{10}$/.test(String(contact.value.soDienThoai ?? "").trim())) list.push({ id: "contact-phone", message: "Nhập số điện thoại hợp lệ (10 chữ số)" });
    if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(String(contact.value.email ?? "").trim())) list.push({ id: "contact-email", message: "Nhập email hợp lệ" });
  }
  return { list, fe };
}

async function submit() {
  submitted.value = true;
  if (busy.value || availabilityState.value === "checking") return;
  error.value = ""; errors.value = []; clientSummary.value = false;
  if (!uncertain.value) {
    const { list, fe } = validateForm();
    if (list.length) {
      fieldErrors.value = fe;
      if (list.some(e => e.id === "contact-phone")) contactTouched.value.phone = true;
      if (list.some(e => e.id === "contact-email")) contactTouched.value.email = true;
      error.value = "Có lỗi nhập liệu, vui lòng kiểm tra:";
      errors.value = list;
      clientSummary.value = true;
      await nextTick();
      errorSummary.value?.focus();
      return;
    }
    fieldErrors.value = {};
  }
  try {
    if (!command) {
      const payload = demand();
      if (availabilityState.value !== "ok") throw new Error(availabilityInfo.value?.lyDo || "Chưa thể đặt ca này.");
      command = {
        ...payload,
        lienHe: { hoTen: contact.value.hoTen, soDienThoai: contact.value.soDienThoai, email: contact.value.email },
        requestId: crypto.randomUUID(),
      };
    }
    busy.value = true;
    const response = props.internalMode
      ? await bookingService.createInternalBooking(command)
      : await createCustomerBooking(command);
    if (!response.success) throw response;
    uncertain.value = false; command = null; emit("created", response.data);
  } catch (e) {
    if (busy.value && (!e.errorCode || e.errorCode === "TEMPORARY_FAILURE")) uncertain.value = true;
    else if (busy.value) {
      uncertain.value = false;
      command = null;
      availabilityState.value = "idle";
      if (["CAPACITY_EXCEEDED", "INVALID_TRANSITION"].includes(e.errorCode) && slot.value) {
        const currentSlot = slot.value;
        await retry(currentSlot.ngay);
        const refreshed = rowFor(currentSlot.ngay)?.shifts.find(s => s.maCa === currentSlot.maCa);
        if (!refreshed || !isBookable(refreshed, currentSlot.ngay)) slot.value = null;
      }
    }
    await showError(e);
  } finally { busy.value = false; }
}
function petAmount(pet) {
  const sIds = (pet.serviceIds ?? []).map(toPositiveNumber).filter(Boolean);
  const cId = toPositiveNumber(pet.comboId);
  const rId = toPositiveNumber(pet.roomId);
  const hasSpa = Boolean(cId || sIds.length);
  const type = rId && hasSpa ? "COMBO_SPA_HOTEL" : rId ? "HOTEL" : "SPA";
  const baseDate = slot.value?.ngay || today;
  const effectiveCheckout = checkoutDate.value && checkoutDate.value > baseDate ? checkoutDate.value : addDays(baseDate, 1);
  return estimatePet({ type, serviceIds: sIds, comboId: cId, roomId: rId, weight: pet.canNangKhaiBao, checkout: effectiveCheckout }, baseDate, catalog.value).amount;
}
function formatVnd(amount) {
  return new Intl.NumberFormat("vi-VN", { style: "currency", currency: "VND" }).format(amount);
}
function estimate(pet) { try { return formatVnd(petAmount(pet)); } catch { return "Chưa có giá"; } }
const totalEstimated = computed(() => {
  try { return pets.value.reduce((sum, pet) => sum + petAmount(pet), 0); }
  catch { return 0; }
});
const estimatedDeposit = computed(() => {
  const policy = catalog.value?.chinhSachCoc;
  if (!hasHotel.value || !policy?.yeuCauCocHotel || !(policy?.tyLe > 0) || !(totalEstimated.value > 0)) return 0;
  return Math.round(totalEstimated.value * policy.tyLe);
});
const depositRatePercent = computed(() => {
  const tyLe = catalog.value?.chinhSachCoc?.tyLe;
  return tyLe != null ? Math.round(tyLe * 100) : null;
});
function setFile(pet, event) {
  const file = event.target.files?.[0];
  if (!file) { pet.vaccinationFile = null; return; }
  try { validateImage(file); pet.vaccinationFile = file; }
  catch (e) { pet.vaccinationFile = null; event.target.value = ""; showError(e); }
}
onMounted(async () => {
  loadInitial();
  try { const response = await catalogService.catalog(); if (response.success === false) throw response; catalog.value = response.data; applyPreselect(); }
  catch (e) { await showError(e); }
});
onBeforeUnmount(() => {
  if (checkTimer) clearTimeout(checkTimer);
});
</script>
