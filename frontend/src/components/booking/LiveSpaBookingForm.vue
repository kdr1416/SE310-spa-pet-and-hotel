<template>
  <div class="bk">
    <ol class="steps" aria-label="Các bước đặt lịch">
      <li v-for="(name, i) in stepNames" :key="i" :class="{ on: step === i + 1, ok: step > i + 1 }" :aria-current="step === i + 1 ? 'step' : undefined">
        <span class="no" aria-hidden="true">{{ step > i + 1 ? "✓" : i + 1 }}</span><span>{{ name }}<span v-if="step > i + 1" class="sr-only"> (đã xong)</span></span>
      </li>
    </ol>
    <form class="two" :aria-busy="busy" novalidate @submit.prevent="submit">
      <div class="flow">
        <section class="step">
          <h2 v-show="step === 1" ref="heading1" tabindex="-1">{{ hotelMode ? "Chọn ngày và phòng" : "Chọn ngày mang bé đến" }}</h2>
          <h2 v-show="step === 2" ref="heading2" tabindex="-1">Thông tin từng bé</h2>
          <h2 v-show="step === 3" ref="heading3" tabindex="-1">Người liên hệ</h2>
          <div class="body">
            <div v-if="sessionIssues.length" data-testid="session-notice" role="status" class="note am">
              <p class="b">Đổi ngày hoặc ca làm {{ sessionIssues.length }} buổi Spa không còn hợp lệ:</p>
              <p v-for="issue in sessionIssues" :key="issue.id">
                <a v-if="step === 2" :href="`#${issue.id}`" @click.prevent="focusField(issue.id)">{{ issue.text }}</a><template v-else>{{ issue.text }}</template>
              </p>
              <button type="button" class="btn" data-testid="replan-sessions" style="margin-top: 8px" :disabled="locked" @click="replanSessions">Xếp lại các buổi</button>
            </div>

            <div v-show="step === 1" class="part">
              <CounterCustomerStep
                v-if="internalMode"
                v-model="contact"
                :selected-pet-ids="selectedPetIds"
                :disabled="locked"
                :can-lookup="canLookup"
                @toggle-pet="toggleSuggestedPet"
                @add-new-pet="pets.push(newPet())"
                @customer-changed="removeSuggestedPets"
              />
              <div class="modes" role="group" aria-label="Loại lịch">
                <button v-for="mode in modes" :key="mode.id" type="button" class="mode" :data-testid="mode.id" :aria-pressed="hotelMode === mode.hotel ? 'true' : 'false'" :disabled="locked" @click="setMode(mode.hotel)">
                  <b>{{ mode.name }}</b><span>{{ mode.hint }}</span>
                </button>
              </div>
              <fieldset class="grp" :disabled="locked">
                <legend class="sr-only">Ngày và ca</legend>
                <StayCalendar
                  id="date-slot-section"
                  :hotel="hotelMode"
                  :picking="picking"
                  :from="slot?.ngay"
                  :to="hotelMode ? checkout?.ngay : ''"
                  :today="today"
                  :last-day="lastDay"
                  :day-for="dayFor"
                  :loading="stayLoading"
                  :error="stayError"
                  @pick="pickDay"
                  @retry="load"
                />
                <div v-if="intakeShifts.length" class="g2" style="margin-top: 16px">
                  <fieldset v-for="seg in shiftSegments" :id="seg.id" :key="seg.name" class="seg">
                    <legend>{{ seg.legend }}</legend>
                    <div>
                      <label v-for="shift in seg.shifts" :key="shift.maCa">
                        <input type="radio" :name="seg.name" :data-testid="`${seg.name}-${shift.maCa}`" :value="shift.maCa" :checked="shift.picked" :disabled="shift.disabled" @change="seg.pick(shift.maCa)" />
                        <span><b>{{ shift.name }}</b><small>{{ shift.hint }}</small></span>
                      </label>
                    </div>
                    <span v-if="seg.problem" class="fe" :data-testid="`${seg.name}-problem`">{{ seg.problem }}</span>
                  </fieldset>
                </div>
              </fieldset>
              <fieldset v-if="hotelMode" id="room-section" class="grp" :disabled="locked">
                <legend>Chọn phòng <span>mỗi bé một phòng</span></legend>
                <div v-if="roomRows.length" class="opts">
                  <div v-for="room in roomRows" :key="room.id" class="rt" :class="{ has: room.count }" :data-testid="`room-${room.id}`">
                    <div class="row sp">
                      <div class="grow"><b>{{ room.tenPhong }}</b><template v-if="room.text"><br /><span :class="room.tone">{{ room.text }}</span></template></div>
                      <span class="pr"><template v-if="room.fee"><b>{{ room.fee }}</b><br /></template><span class="mut">{{ formatVnd(room.giaTheoNgay) }}/đêm</span></span>
                      <div class="qty">
                        <button type="button" class="btn" :data-testid="`room-less-${room.id}`" :aria-label="`Bớt ${room.tenPhong}`" :disabled="!room.count" @click="removeRoom(room.id)">−</button>
                        <output aria-live="polite">{{ room.count }}</output>
                        <button type="button" class="btn" :data-testid="`room-more-${room.id}`" :aria-label="`Thêm ${room.tenPhong}`" :disabled="room.left !== null && room.count >= room.left" @click="addRoom(room.id)">+</button>
                      </div>
                    </div>
                    <ul v-if="room.nights.length" class="nt" aria-label="Tình trạng từng đêm">
                      <li v-for="night in room.nights" :key="night.text" :class="night.tone">{{ night.text }}</li>
                    </ul>
                    <p v-if="room.problem" class="fe">{{ room.problem }}</p>
                  </div>
                </div>
                <p v-if="fieldErrors['room-section']" class="fe" data-testid="room-error">{{ fieldErrors["room-section"] }}</p>
              </fieldset>
            </div>

            <div v-show="step === 2" class="part">
              <div v-for="(pet, i) in pets" :id="`pet-${pet.key}-panel`" :key="pet.key" class="pet" role="group" :aria-label="petLabel(pet, i)">
                <div v-if="pets.length > 1 || petRoom(pet)" class="row sp">
                  <div class="grow">
                    <h3>{{ petLabel(pet, i) }}</h3>
                    <p v-if="hasHotel" class="mut">{{ stayLine(pet) }}</p>
                  </div>
                  <button v-if="pets.length > 1" type="button" class="btn" data-testid="remove-pet" :disabled="locked" @click="requestRemovePet(pet)">Bỏ bé này<span class="sr-only">: {{ petLabel(pet, i) }}</span></button>
                </div>
                <div class="g3">
                  <div v-if="pet.maThuCung" class="f"><span>Hồ sơ đã lưu</span><p class="row" style="min-height: 44px">{{ pet.tenThuCung }} · {{ pet.loaiPet === "MEO" ? "Mèo" : "Chó" }}</p></div>
                  <template v-else>
                    <label class="f">
                      <span>Tên bé *</span>
                      <input :id="`pet-${pet.key}-name`" v-model="pet.tenThuCung" data-testid="pet-name" class="field" required maxlength="100" :disabled="locked" v-bind="invalid(`pet-${pet.key}-name`)" />
                      <span v-if="fieldErrors[`pet-${pet.key}-name`]" :id="`pet-${pet.key}-name-error`" class="fe">{{ fieldErrors[`pet-${pet.key}-name`] }}</span>
                    </label>
                    <fieldset class="seg" :disabled="locked">
                      <legend>Loài</legend>
                      <div>
                        <label v-for="(name, loai) in SPECIES" :key="loai"><input v-model="pet.loaiPet" type="radio" :name="`pet-${pet.key}-species`" :data-testid="`species-${loai}`" :value="loai" /><span><b>{{ name }}</b></span></label>
                      </div>
                    </fieldset>
                  </template>
                  <label class="f">
                    <span>Cân nặng ước tính (kg) *</span>
                    <input
                      :id="`pet-${pet.key}-weight`"
                      v-model.number="pet.canNangKhaiBao"
                      data-testid="weight"
                      class="field"
                      type="number"
                      min="0.1"
                      max="150"
                      step="0.1"
                      required
                      :disabled="locked"
                      :placeholder="pet.lastWeight ? `Lần trước: ${pet.lastWeight} kg` : undefined"
                      v-bind="invalid(`pet-${pet.key}-weight`)"
                    />
                    <span v-if="fieldErrors[`pet-${pet.key}-weight`]" :id="`pet-${pet.key}-weight-error`" class="fe">{{ fieldErrors[`pet-${pet.key}-weight`] }}</span>
                  </label>
                </div>

                <fieldset v-if="petRoom(pet)" class="grp" :disabled="locked">
                  <legend>Chăm sóc riêng <span>trọn gói {{ formatVnd(PRIVATE_CARE_PER_NIGHT) }}/đêm, không bắt buộc</span></legend>
                  <div class="chips">
                    <label v-for="(name, task) in CARE_TASKS" :key="task"><input v-model="pet.care.viec" type="checkbox" :value="task" :data-testid="`care-${task}`" /><span>{{ name }}</span></label>
                  </div>
                  <template v-if="needsMedicine(pet)">
                    <label class="f">
                      <span>Tên thuốc *</span>
                      <input :id="`pet-${pet.key}-medicine-name`" v-model="pet.care.tenThuoc" data-testid="medicine-name" class="field" maxlength="500" required v-bind="invalid(`pet-${pet.key}-medicine-name`)" />
                      <span v-if="fieldErrors[`pet-${pet.key}-medicine-name`]" :id="`pet-${pet.key}-medicine-name-error`" class="fe">{{ fieldErrors[`pet-${pet.key}-medicine-name`] }}</span>
                    </label>
                    <label class="f">
                      <span>Liều và giờ uống *</span>
                      <input :id="`pet-${pet.key}-medicine-dose`" v-model="pet.care.lieuThuoc" data-testid="medicine-dose" class="field" maxlength="500" required v-bind="invalid(`pet-${pet.key}-medicine-dose`)" />
                      <span v-if="fieldErrors[`pet-${pet.key}-medicine-dose`]" :id="`pet-${pet.key}-medicine-dose-error`" class="fe">{{ fieldErrors[`pet-${pet.key}-medicine-dose`] }}</span>
                    </label>
                  </template>
                  <label v-if="pet.care.viec.length" class="f">
                    <span>Dặn dò cho người chăm</span>
                    <input :id="`pet-${pet.key}-medicine-note`" v-model="pet.care.ghiChuThuoc" data-testid="medicine-note" class="field" maxlength="500" v-bind="invalid(`pet-${pet.key}-medicine-note`)" />
                    <span v-if="fieldErrors[`pet-${pet.key}-medicine-note`]" :id="`pet-${pet.key}-medicine-note-error`" class="fe">{{ fieldErrors[`pet-${pet.key}-medicine-note`] }}</span>
                  </label>
                </fieldset>

                <component :is="petRoom(pet) ? 'details' : 'fieldset'" :id="`pet-${pet.key}-services`" class="grp">
                  <component :is="petRoom(pet) ? 'summary' : 'legend'"><template v-if="petRoom(pet)">Thêm Spa trong lúc ở <span>không bắt buộc</span></template><template v-else>Dịch vụ Spa</template></component>
                  <div v-if="spaItems.length" class="opts">
                    <template v-for="item in spaItems" :key="item.testId">
                      <label class="opt" :class="{ off: isCovered(pet, item) }">
                        <input type="checkbox" :data-testid="item.testId" :checked="isPicked(pet, item)" :disabled="locked || isCovered(pet, item)" @change="toggleItem(pet, item)" />
                        <span class="grow"><b>{{ item.name }}</b><small v-if="isCovered(pet, item)" data-testid="covered-by-combo-tag">Đã có trong combo</small><small v-else>{{ item.detail }}</small></span>
                        <span class="pr"><b>{{ formatOptionPrice(item.source, pet.canNangKhaiBao) }}</b><span v-if="petRoom(pet)" class="mut">/buổi</span></span>
                      </label>
                      <template v-for="planned in stay ? petItems(pet).filter(({ itemKey }) => itemKey === item.itemKey) : []" :key="planned.itemKey">
                        <SpaSessionPlanner
                          v-if="pet.plans[planned.itemKey]"
                          :item="planned"
                          :plan="pet.plans[planned.itemKey]"
                          :others="otherSessions(planned)"
                          :issues="sessionIssues.filter(({ petKey, itemKey }) => petKey === pet.key && itemKey === planned.itemKey)"
                          :stay="stay"
                          :day-for="dayFor"
                          :disabled="locked"
                          @count="count => replan(planned, { count })"
                          @gap="gap => replan(planned, { gap, keep: 1 })"
                          @move="(index, at) => moveSession(planned, index, at)"
                        />
                      </template>
                    </template>
                  </div>
                  <p v-if="fieldErrors[`pet-${pet.key}-services`]" class="fe">{{ fieldErrors[`pet-${pet.key}-services`] }}</p>
                </component>

                <div class="g2">
                  <label class="f"><span>Dị ứng</span><input v-model="pet.ghiChuDiUng" data-testid="allergy" class="field" maxlength="1000" :disabled="locked" /></label>
                  <div class="f" data-testid="vaccination-upload">
                    <span>Ảnh giấy tiêm</span>
                    <span class="row">
                      <label class="btn cursor-pointer focus-within:outline focus-within:outline-2 focus-within:outline-offset-2 focus-within:outline-teal-600">
                        <input type="file" class="sr-only" accept="image/jpeg,image/png,image/webp" :disabled="locked" @change="setFile(pet, $event)" />
                        Chọn ảnh<span class="sr-only"> giấy tiêm chủng cho {{ petLabel(pet, i) }}</span>
                      </label>
                      <span class="mut grow truncate">{{ pet.vaccinationFile?.name }}</span>
                    </span>
                  </div>
                </div>
              </div>
              <div><button type="button" class="btn" data-testid="add-pet" :disabled="locked" @click="pets.push(newPet())">{{ hotelMode ? "Thêm bé chỉ làm Spa" : "Thêm một bé" }}</button></div>
            </div>

            <div v-show="step === 3" class="part">
              <dl v-if="internalMode" class="g3" data-testid="contact-summary">
                <div v-for="[label, value] in [['Họ tên', contact.hoTen], ['Số điện thoại', contact.soDienThoai], ['Email nhận xác nhận', contact.email]]" :key="label" class="f"><dt>{{ label }}</dt><dd class="font-normal break-words">{{ value }}</dd></div>
              </dl>
              <div v-else class="g3">
                <label class="f">
                  <span>Họ tên *</span>
                  <input id="contact-name" v-model="contact.hoTen" data-testid="name" class="field" required maxlength="100" autocomplete="name" :disabled="locked" v-bind="invalid('contact-name')" />
                  <span v-if="fieldErrors['contact-name']" id="contact-name-error" class="fe">{{ fieldErrors["contact-name"] }}</span>
                </label>
                <label class="f">
                  <span>Số điện thoại *</span>
                  <input
                    id="contact-phone"
                    v-model="contact.soDienThoai"
                    data-testid="phone"
                    class="field"
                    type="tel"
                    inputmode="numeric"
                    required
                    autocomplete="tel"
                    pattern="[0-9]{10}"
                    :disabled="locked"
                    :aria-invalid="phoneError ? 'true' : undefined"
                    :aria-describedby="phoneError ? 'public-phone-error' : undefined"
                    @blur="contactTouched.phone = true"
                  />
                  <span v-if="phoneError" id="public-phone-error" class="fe">{{ phoneError }}</span>
                </label>
                <label class="f">
                  <span>Email nhận xác nhận *</span>
                  <input
                    id="contact-email"
                    v-model="contact.email"
                    data-testid="email"
                    class="field"
                    type="email"
                    required
                    autocomplete="email"
                    :disabled="locked"
                    :aria-invalid="emailError ? 'true' : undefined"
                    :aria-describedby="emailError ? 'public-email-error' : undefined"
                    @blur="contactTouched.email = true"
                  />
                  <span v-if="emailError" id="public-email-error" class="fe">{{ emailError }}</span>
                </label>
              </div>
              <p v-if="capacity.problems.length" class="note ro narrow">{{ capacity.problems[0] }}</p>
            </div>

            <div v-if="error" ref="errorSummary" class="err" role="alert" tabindex="-1">
              {{ error }}
              <ul v-if="errors.length"><li v-for="(item, i) in errors" :key="i"><a v-if="item.step === step" :href="`#${item.id}`" @click.prevent="focusField(item.id)">{{ item.message ?? item }}</a><span v-else>{{ item.message ?? item }}</span></li></ul>
            </div>
            <div class="go">
              <button v-if="step > 1" type="button" class="btn" data-testid="back" :disabled="locked" @click="goTo(step - 1)">Quay lại</button>
              <span class="gt">Tạm tính<b>{{ bill.total }}</b></span>
              <button type="submit" class="btn pri" :disabled="submitDisabled">{{ submitLabel }}</button>
            </div>
          </div>
        </section>
      </div>

      <aside class="pass stick" aria-label="Tóm tắt đặt lịch" data-testid="ticket">
        <div class="tk">
          <div><span>Nhận bé</span><b>{{ slot ? shortDay(slot.ngay) : "Chưa chọn" }}</b><span>{{ slot ? shiftLabel(slot) : "" }}</span></div>
          <template v-if="hotelMode">
            <div class="mid">{{ slot && checkout ? stayUnits : "" }}</div>
            <div><span>Trả bé</span><b>{{ checkout ? shortDay(checkout.ngay) : "Chưa chọn" }}</b><span>{{ checkout?.maCa ? shiftLabel(checkout) : "" }}</span></div>
          </template>
        </div>
        <div class="tear"></div>
        <dl class="sum">
          <template v-for="line in bill.lines" :key="line.key"><dt>{{ line.text }}</dt><dd>{{ line.amount }}</dd></template>
          <dt class="b">Tạm tính</dt><dd class="tot" data-testid="estimate-total">{{ bill.total }}</dd>
          <template v-if="estimatedDeposit > 0"><dt>Cọc trước {{ depositRatePercent }}%</dt><dd data-testid="deposit-estimate">{{ formatVnd(estimatedDeposit) }}</dd></template>
        </dl>
        <p class="mut" style="margin-top: 12px">{{ [hasSpa && "Giá Spa chốt theo cân nặng khi nhận bé.", hasHotel && "Giữ phòng 30 phút để chuyển cọc."].filter(Boolean).join(" ") }}</p>
        <div class="cap" aria-live="polite" data-testid="capacity">
          <p v-if="availabilityState === 'checking'" class="mut">Đang kiểm tra chỗ…</p>
          <p v-else-if="capacity.problems.length" class="note ro" data-testid="availability-error"><template v-for="(text, i) in capacity.problems" :key="text"><br v-if="i" />{{ text }}</template></p>
          <p v-else-if="capacity.ok" class="okc b">Còn chỗ</p>
        </div>
        <button v-if="['blocked', 'error'].includes(availabilityState)" type="button" class="btn" data-testid="availability" style="margin-top: 10px" @click="refresh">Kiểm tra lại chỗ</button>
      </aside>
    </form>
    <Dialog
      :visible="!!pendingRemoval"
      modal
      header="Bỏ bé khỏi đơn?"
      :style="{ width: 'min(92vw, 26rem)' }"
      @update:visible="v => { if (!v) pendingRemoval = null; }"
    >
      <div v-if="pendingRemoval" data-testid="remove-pet-dialog" class="space-y-4">
        <p class="text-sm">Bỏ <strong>{{ pendingRemoval.tenThuCung || `bé ${pets.indexOf(pendingRemoval) + 1}` }}</strong> khỏi đơn? Thông tin, dịch vụ, phòng và ảnh đã nhập cho bé sẽ mất.</p>
        <div class="flex flex-wrap justify-end gap-2">
          <button type="button" class="btn" data-testid="remove-pet-cancel" @click="pendingRemoval = null">Giữ lại</button>
          <button type="button" class="btn-danger" data-testid="remove-pet-confirm" @click="confirmRemoval">Bỏ khỏi đơn</button>
        </div>
      </div>
    </Dialog>
    <BookingOtpDialog :contact="otpContact" @close="otpContact = null" @verified="useProof" />
  </div>
</template>

<script setup>
import "@/assets/booking.css";
import { computed, nextTick, onActivated, onBeforeUnmount, onDeactivated, onMounted, ref, watch } from "vue";
import Dialog from "primevue/dialog";
import { catalogService } from "@/services/api/catalogService";
import { callOperation } from "@/services/api/operationClient";
import { bookingService, createCustomerBooking } from "@/services/api/bookingService";
import { isBookable, shiftName } from "@/composables/useBookingSlots";
import { useStayAvailability } from "@/composables/useStayAvailability";
import { addDays, heldNights, nights, shortDate, shortDay } from "@/utils/dates";
import { estimateDeposit, estimateStay, LATE_RETURN_FROM, PRIVATE_CARE_PER_NIGHT } from "@/utils/pricing";
import { isSpaFull, planIssues, returnIssue, roomStay, suggestSlots } from "@/utils/stayPlan";
import { validateImage } from "@/utils/bookingRules";
import BookingOtpDialog from "./BookingOtpDialog.vue";
import CounterCustomerStep from "./CounterCustomerStep.vue";
import SpaSessionPlanner from "./SpaSessionPlanner.vue";
import StayCalendar from "./StayCalendar.vue";

const props = defineProps({
  internalMode: Boolean,
  initialPhone: { type: String, default: "" },
  initialCustomerId: { type: Number, default: undefined },
  canLookup: { type: Boolean, default: true },
  preselect: { type: Object, default: null },
});
const emit = defineEmits(["created"]);

import { CARE_TASKS } from "@/utils/careTasks";
const SPECIES = { CHO: "Chó", MEO: "Mèo" };
const NIGHTS_SHOWN = 14;

const { load, dayFor, today, lastDay, loading: stayLoading, error: stayError } = useStayAvailability();
const step = ref(1);
const heading1 = ref(null), heading2 = ref(null), heading3 = ref(null);
const hotelMode = ref(true);
const slot = ref(null); // intake { ngay, maCa }
const checkout = ref(null); // return { ngay, maCa | null }, Hotel only
const picking = ref("from"); // which end of the stay the next calendar click sets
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
  hadRoom: false, // its room was taken back in step 1, so it gets the next one first
  plans: {}, // itemKey -> { gap, slots: [{ ngay, maCa } | null] }, Hotel orders only
  care: { viec: [], tenThuoc: "", lieuThuoc: "", ghiChuThuoc: "" },
  ghiChuDiUng: preset?.ghiChuDiUng ?? "",
  savedAllergyNote: preset?.ghiChuDiUng ?? "",
  vaccinationFile: null,
});
const pets = ref([newPet()]), error = ref(""), errors = ref([]), errorSummary = ref(null), pendingRemoval = ref(null);
const fieldErrors = ref({});
const clientSummary = ref(false); // true while the summary holds client validation errors
const serverSummary = ref(false); // true while it holds the reason the server refused the booking
const busy = ref(false), uncertain = ref(false), availabilityState = ref("idle"), submitted = ref(false);
const contactTouched = ref({ phone: false, email: false });
const phoneError = computed(() => {
  if (!contactTouched.value.phone) return "";
  return /^[0-9]{10}$/.test(String(contact.value.soDienThoai || "").trim())
    ? ""
    : "Số điện thoại cần đúng 10 số.";
});
const emailError = computed(() => {
  if (!contactTouched.value.email) return "";
  return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(String(contact.value.email || "").trim())
    ? ""
    : "Email chưa đúng, ví dụ ten@gmail.com.";
});
const availabilityInfo = ref(null);
const availabilityError = ref(""); // capacity feedback, kept apart from the validation/server summary
let inputSequence = 0, command = null, checkTimer = null;

const selectedPetIds = computed(() => pets.value.map(pet => pet.maThuCung).filter(Boolean));

const services = computed(() => catalog.value.services.filter(item => item.isActive !== false && item.loaiDichVu !== "SPA_ADVANCED"));
const combos = computed(() => (catalog.value.combos ?? []).filter(item => item.isActive !== false));
const rooms = computed(() => (catalog.value.rooms ?? []).filter(item => item.isActive !== false));
// Rooms stay on the pets when the customer switches to Spa only, they just leave the order.
const petRoom = pet => (hotelMode.value ? toPositiveNumber(pet.roomId) : undefined);
const hasHotel = computed(() => pets.value.some(petRoom));
const hasSpa = computed(() => pets.value.some(pet => petItems(pet).length));
const modes = computed(() => {
  const prices = rooms.value.map(({ giaTheoNgay }) => giaTheoNgay).filter(price => price > 0);
  return [
    { id: "mode-hotel", hotel: true, name: "Ở Hotel", hint: prices.length ? `Từ ${formatVnd(Math.min(...prices))}/đêm` : "Ở qua đêm hoặc gửi trong ngày" },
    { id: "mode-spa", hotel: false, name: "Chỉ làm Spa", hint: "Đón về trong ngày" },
  ];
});
const locked = computed(() => busy.value || uncertain.value);
const shiftOf = at => dayFor(at?.ngay)?.ca.find(({ maCa }) => maCa === at.maCa);
const selectedShift = computed(() => shiftOf(slot.value));
const intakeProblem = computed(() => {
  if (!slot.value) return "Chọn ngày và ca";
  if (dayFor(slot.value.ngay)?.ngayNghi || !isBookable(selectedShift.value, slot.value.ngay)) return "Ca nhận đã chọn không còn nhận khách. Chọn ca khác.";
  return !hotelMode.value && isSpaFull(selectedShift.value) ? "Ca nhận đã chọn hết chỗ Spa. Chọn ca khác." : "";
});
const returnProblem = computed(() => (hotelMode.value && slot.value ? returnIssue(slot.value, checkout.value, dayFor) : ""));
const stay = computed(() => (hasHotel.value && !intakeProblem.value && !returnProblem.value ? { from: slot.value, to: checkout.value } : null));
const allSessions = computed(() => pets.value.flatMap(petSessions));
const sessionIssues = computed(() => (stay.value ? planIssues(allSessions.value, stay.value, dayFor) : []).map(issue => ({ ...issue, ...describeIssue(issue) })));
const stepNames = computed(() => (hotelMode.value ? ["Ngày và phòng", "Bé và chăm sóc", "Liên hệ"] : ["Ngày gửi", "Bé và dịch vụ", "Liên hệ"]));
const minutesInsufficient = computed(() => availabilityInfo.value?.phutConLai != null && intakeMinutes.value > availabilityInfo.value.phutConLai);
const canCheck = computed(() => !intakeProblem.value && !returnProblem.value && !sessionIssues.value.length && (!hotelMode.value || hasHotel.value)
  && pets.value.every(pet => pet.canNangKhaiBao > 0 && (petRoom(pet) || petSessions(pet).length) && !careErrors(pet).length));
const submitDisabled = computed(() => {
  if (busy.value) return true;
  if (uncertain.value || step.value < 3) return false;
  return availabilityState.value === "checking" || availabilityState.value === "blocked" || minutesInsufficient.value;
});
const submitLabel = computed(() => step.value < 3 ? "Tiếp tục" : busy.value ? "Đang gửi…" : uncertain.value ? "Thử lại yêu cầu" : props.internalMode ? "Tạo đơn" : "Gửi đặt lịch");

const spaItems = computed(() => [
  ...combos.value.map((source) => {
    const parts = source.thanhPhan ?? [];
    const names = parts.map(({ tenDichVu }) => tenDichVu?.toLowerCase()).filter(Boolean);
    const minutes = parts.reduce((sum, part) => sum + (part.thoiLuongPhut ?? 0), 0);
    const list = names.length > 1 ? `${names.slice(0, -1).join(", ")} và ${names.at(-1)}` : names[0];
    return { source, itemKey: `c${source.id}`, id: source.id, combo: true, testId: `combo-card-${source.id}`, name: source.tenCombo, detail: [list && `Gồm ${list}`, minutes && `${minutes} phút`].filter(Boolean).join(", ") };
  }),
  ...services.value.map(source => ({ source, itemKey: `d${source.id}`, id: source.id, testId: `service-card-${source.id}`, name: source.tenDichVu, detail: source.thoiLuongPhut ? `${source.thoiLuongPhut} phút` : "" })),
]);
const isPicked = (pet, item) => (item.combo ? Number(pet.comboId) === item.id : pet.serviceIds.includes(item.id));
const isCovered = (pet, item) => !item.combo && isCoveredByCombo(pet, item.id);
const toggleItem = (pet, item) => (item.combo ? toggleComboCard : toggleServiceCard)(pet, item.id);
const invalid = id => (fieldErrors.value[id] ? { "aria-invalid": "true", "aria-describedby": `${id}-error` } : {});
function isCoveredByCombo(pet, serviceId) {
  const cId = Number(pet.comboId);
  if (!cId) return false;
  const combo = combos.value.find(c => c.id === cId);
  return Boolean(combo?.thanhPhan?.some(part => (part.maDichVu ?? part.id) === serviceId));
}
function toggleComboCard(pet, comboId) {
  if (Number(pet.comboId) === comboId) {
    pet.comboId = "";
    return syncPlans();
  }
  pet.comboId = comboId;
  const combo = combos.value.find(c => c.id === comboId);
  const covered = new Set((combo?.thanhPhan ?? []).map(part => part.maDichVu ?? part.id));
  pet.serviceIds = (pet.serviceIds ?? []).filter(id => !covered.has(id));
  syncPlans();
}
function toggleServiceCard(pet, serviceId) {
  if (isCoveredByCombo(pet, serviceId)) return;
  const list = pet.serviceIds ?? [];
  if (list.includes(serviceId)) {
    pet.serviceIds = list.filter(id => id !== serviceId);
  } else {
    pet.serviceIds = [...list, serviceId];
  }
  syncPlans();
}
const bandOf = weight => catalog.value.khoangSize?.find(({ tuKg, denKg }) => weight >= tuKg && (denKg === null || weight < denKg));
function formatOptionPrice(item, weight) {
  const priced = item.bangGia?.find(({ maSize }) => maSize === bandOf(weight)?.maSize);
  if (weight > 0 && priced) return formatVnd(priced.donGia);
  const min = item.giaCombo ?? item.giaCoBan ?? Math.min(...(item.bangGia ?? []).map(({ donGia }) => donGia));
  return Number.isFinite(min) ? `từ ${formatVnd(min)}` : "";
}
const minutesOf = sessions => sessions.reduce((sum, { minutes }) => sum + minutes, 0);
// The capacity check only reports minutes for the intake shift.
const intakeMinutes = computed(() => minutesOf(allSessions.value.filter(({ slot: at }) => at && at.ngay === slot.value?.ngay && at.maCa === slot.value.maCa)));

watch([() => props.initialPhone, () => props.initialCustomerId], ([phone, customerId]) => {
  if (!phone) return;
  contact.value = { ...contact.value, soDienThoai: phone, maKhachHang: customerId };
}, { immediate: true });

function isBlankPet(pet) {
  return !pet.maThuCung && !hasPetData({ ...pet, roomId: "" }); // W2-R06: same "has data" rule as removal, so a photo or allergy note is never replaced
}

function toggleSuggestedPet(suggested) {
  const existingIndex = pets.value.findIndex(pet => pet.maThuCung === suggested.maThuCung);
  if (existingIndex !== -1) {
    requestRemovePet(pets.value[existingIndex]);
    return;
  }
  const entry = newPet(suggested);
  if (pets.value.length === 1 && isBlankPet(pets.value[0])) {
    pets.value = [{ ...entry, roomId: pets.value[0].roomId }];
  } else {
    pets.value.push(entry);
  }
}

// W2-R02: anything the user typed or picked asks first; a saved profile alone is restorable with one click.
function hasPetData(pet) {
  return Boolean((!pet.maThuCung && (pet.tenThuCung || pet.giong)) || pet.canNangKhaiBao > 0 || pet.serviceIds?.length
    || pet.comboId || pet.roomId || pet.care.viec.length || pet.vaccinationFile || pet.ghiChuDiUng !== pet.savedAllergyNote);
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
  else if (roomId && rooms.value.some(r => r.id === roomId)) {
    pet.roomId = roomId;
    return;
  } else return;
  setMode(false);
}

function removeSuggestedPets() {
  if (!pets.value.some(pet => pet.maThuCung)) return;
  pets.value = pets.value.filter(pet => !pet.maThuCung);
  if (!pets.value.length) pets.value = [newPet()];
}

const petLabel = (pet, i) => pet.tenThuCung?.trim() || `Bé ${i + 1}`;
const held = computed(() => (slot.value && checkout.value && !returnProblem.value ? heldNights(slot.value.ngay, checkout.value.ngay) : []));
const nightCount = computed(() => (slot.value && checkout.value ? nights(slot.value.ngay, checkout.value.ngay) : 0));
const stayUnits = computed(() => (nightCount.value > 0 ? `${nightCount.value} đêm` : "Trong ngày"));
const careUnits = computed(() => (nightCount.value > 0 ? `${nightCount.value} đêm` : "1 lần"));
const roomRows = computed(() => rooms.value.map((room) => {
  const count = pets.value.filter(pet => petRoom(pet) === room.id).length;
  const { left, short } = held.value.length ? roomStay(room.id, slot.value.ngay, checkout.value.ngay, dayFor, 1) : { left: null, short: [] };
  const states = held.value.map((ngay) => {
    const suat = Math.max(0, dayFor(ngay)?.phong?.find(({ maLoaiPhong }) => maLoaiPhong === room.id)?.suatConLai ?? 0);
    return { suat, text: `${shortDay(ngay)} · ${suat ? `còn ${suat}` : "hết"}`, tone: suat ? (suat < 3 ? "few" : "") : "full" };
  });
  return {
    ...room, count, left,
    text: left === null ? ""
      : short.length ? `Hết phòng ${nightCount.value ? "đêm" : "ngày"} ${short.map(shortDate).join(", ")}`
        : `Còn ${left}${room.soLuongPhong ? ` trên ${room.soLuongPhong}` : ""} phòng`,
    tone: left === null ? "mut" : short.length ? "full" : left < 3 ? "few" : "okc",
    fee: held.value.length ? roomFee(room.id) : "",
    nights: new Set(states.map(({ suat }) => suat)).size < 2 ? [] : states.length > NIGHTS_SHOWN ? [...states.slice(0, NIGHTS_SHOWN), { text: `và ${states.length - NIGHTS_SHOWN} đêm nữa`, tone: "more" }] : states,
    problem: left !== null && count > left ? `Bạn đang chọn ${count} phòng nhưng kỳ này chỉ còn ${left}. Hãy bớt phòng hoặc đổi ngày.` : "",
  };
}));
function roomFee(roomId) {
  try { return formatVnd(estimateStay({ roomId, sessions: [] }, stayPeriod(), catalog.value).amount); } catch { return ""; }
}
function addRoom(roomId) {
  const next = pets.value.find(pet => !petRoom(pet) && (pet.hadRoom || !(pet.canNangKhaiBao > 0 || (!pet.maThuCung && pet.tenThuCung))));
  if (next) next.roomId = roomId;
  else pets.value.push({ ...newPet(), roomId });
}
function removeRoom(roomId) {
  const inRoom = pets.value.filter(pet => petRoom(pet) === roomId);
  const pet = inRoom.findLast(isBlankPet) ?? inRoom.at(-1);
  if (isBlankPet(pet) && pets.value.length > 1) pets.value.splice(pets.value.indexOf(pet), 1);
  else Object.assign(pet, { roomId: "", hadRoom: true });
}
const stayLine = pet => (petRoom(pet)
  ? `${roomName(petRoom(pet))}, ${nightCount.value ? `${nightCount.value} đêm` : "gửi trong ngày"}`
  : "Không ở lại, chỉ làm Spa");

function roomName(maLoaiPhong) {
  return catalog.value.rooms.find(room => room.id === Number(maLoaiPhong))?.tenPhong || `Loại phòng ${maLoaiPhong}`;
}

const shiftLabel = at => (shiftOf(at) ? shiftName(shiftOf(at)) : "Ca");

function setMode(hotel) {
  hotelMode.value = hotel;
  picking.value = hotel && slot.value && !checkout.value ? "to" : "from";
}
const canTake = (shift, ngay) => isBookable(shift, ngay) && (hotelMode.value || !isSpaFull(shift));
function pickDay(ngay) {
  const shifts = dayFor(ngay).ca;
  if (hotelMode.value && picking.value === "to" && slot.value && ngay >= slot.value.ngay) {
    const fits = shifts.map(({ maCa }) => maCa).filter(maCa => !returnIssue(slot.value, { ngay, maCa }, dayFor));
    const usual = ngay === slot.value.ngay ? fits.at(-1) : fits[0];
    checkout.value = { ngay, maCa: fits.includes(checkout.value?.maCa) ? checkout.value.maCa : usual ?? null };
    picking.value = "from";
    return;
  }
  const open = shifts.filter(shift => canTake(shift, ngay)).map(({ maCa }) => maCa);
  slot.value = { ngay, maCa: open.includes(slot.value?.maCa) ? slot.value.maCa : open.at(-1) };
  if (checkout.value?.ngay <= ngay) checkout.value = null; // never moved on its own, the customer picks it again
  picking.value = hotelMode.value ? "to" : "from";
}
function pickShift(maCa) {
  slot.value = { ...slot.value, maCa };
  if (checkout.value?.ngay !== slot.value.ngay || !returnProblem.value) return;
  const fits = dayFor(slot.value.ngay).ca.filter(shift => !returnIssue(slot.value, { ngay: slot.value.ngay, maCa: shift.maCa }, dayFor));
  if (fits.length === 1) checkout.value = { ...checkout.value, maCa: fits[0].maCa };
}
const intakeShifts = computed(() => (dayFor(slot.value?.ngay ?? today)?.ca ?? []).map((shift) => {
  const closed = Boolean(slot.value) && !isBookable(shift, slot.value.ngay);
  const full = !hotelMode.value && isSpaFull(shift);
  return {
    maCa: shift.maCa,
    name: shiftName(shift),
    hint: closed ? "Không nhận khách" : full ? "Hết chỗ Spa" : [shift.gioBatDau, shift.gioKetThuc].map(time => time.slice(0, 5)).join("–"),
    picked: slot.value?.maCa === shift.maCa,
    disabled: !slot.value || closed || full,
  };
}));
const returnShifts = computed(() => (dayFor(checkout.value?.ngay ?? slot.value?.ngay ?? today)?.ca ?? []).map((shift) => {
  const at = checkout.value && { ngay: checkout.value.ngay, maCa: shift.maCa };
  const closed = Boolean(at) && !isBookable(shift, at.ngay);
  return {
    maCa: shift.maCa,
    name: shiftName(shift),
    hint: closed ? "Không trả khách" : at && nightCount.value === 0 ? "Tính nửa giá đêm" : shift.gioBatDau.slice(0, 5) >= LATE_RETURN_FROM.slice(0, 5) ? "Thêm 50% giá đêm" : "Không phụ thu",
    picked: checkout.value?.maCa === shift.maCa,
    disabled: !slot.value || !at || Boolean(returnIssue(slot.value, at, dayFor)),
  };
}));
const shiftSegments = computed(() => [
  { id: "intake-section", name: "shift", legend: "Ca nhận bé", shifts: intakeShifts.value, problem: slot.value ? intakeProblem.value : "", pick: pickShift },
  ...(hotelMode.value ? [{ id: "checkout-section", name: "checkout-shift", legend: "Ca trả bé", shifts: returnShifts.value, problem: checkout.value ? returnProblem.value : "", pick: (maCa) => { checkout.value = { ...checkout.value, maCa }; } }] : []),
]);
// Starts on the first stay that can be booked, so the first screen already shows prices.
function pickDefaults() {
  if (slot.value) return;
  const days = Array.from({ length: nights(today, lastDay) + 1 }, (_, i) => dayFor(addDays(today, i))).filter(Boolean);
  const open = (day, fits = isBookable) => (day.ngayNghi ? [] : day.ca.filter(shift => fits(shift, day.ngay)));
  const hasRoom = ({ phong }) => !hotelMode.value || phong.some(({ suatConLai }) => suatConLai > 0);
  const from = days.find(day => open(day, canTake).length && hasRoom(day));
  if (!from) return;
  slot.value = { ngay: from.ngay, maCa: open(from, canTake).at(-1).maCa };
  const to = days.find(day => day.ngay > from.ngay && open(day).length);
  if (to) checkout.value = { ngay: to.ngay, maCa: open(to)[0].maCa };
}

async function goTo(target) {
  step.value = target;
  error.value = ""; errors.value = []; fieldErrors.value = {}; clientSummary.value = serverSummary.value = false; submitted.value = false;
  await nextTick();
  const heading = [heading1, heading2, heading3][target - 1].value;
  heading?.focus({ preventScroll: true });
  heading?.scrollIntoView?.({ block: "start" });
}

async function showError(e) { clientSummary.value = serverSummary.value = false; error.value = e.message || "Không thể xử lý yêu cầu."; errors.value = e.errors ?? []; await nextTick(); errorSummary.value?.focus(); }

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

watch([slot, checkout, hotelMode, pets], () => {
  inputSequence++;
  if (!uncertain.value) command = null;
  scheduleCheck();
}, { deep: true, flush: "sync" });

watch(stay, syncPlans);

// Reloaded availability can clear the last problem without any input change.
watch(canCheck, (ready) => { if (ready && availabilityState.value === "idle") scheduleCheck(); });

watch(contact, () => {
  if (!uncertain.value) command = null;
}, { deep: true, flush: "sync" });

// After the first submit, drop errors the user has fixed (inline and summary). Errors not yet
// reported (e.g. a pet added later) wait for the next submit; server summaries are left alone.
watch([pets, slot, checkout, hotelMode, contact], () => {
  if (!submitted.value) return;
  const list = validateForm();
  const fe = fieldMessages(list);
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

function petItems(pet) {
  const combo = combos.value.find(({ id }) => id === Number(pet.comboId));
  return [
    ...(combo ? [{ itemKey: `c${combo.id}`, maCombo: combo.id, name: combo.tenCombo, minutes: (combo.thanhPhan ?? []).reduce((sum, part) => sum + (part.thoiLuongPhut ?? 0), 0) }] : []),
    ...services.value.filter(({ id }) => pet.serviceIds.includes(id)).map(({ id, tenDichVu, thoiLuongPhut }) => ({ itemKey: `d${id}`, maDichVu: id, name: tenDichVu, minutes: thoiLuongPhut ?? 0 })),
  ].map(item => ({ ...item, petKey: pet.key, combo: Boolean(item.maCombo) }));
}
// One entry per Spa session, in the order they are sent. Spa-only orders do everything in the intake shift.
function petSessions(pet) {
  return petItems(pet).flatMap(item => (hasHotel.value ? pet.plans[item.itemKey]?.slots ?? [null] : [slot.value]).map((at, index) => ({ ...item, index, slot: at })));
}
const petOf = ({ petKey }) => pets.value.find(({ key }) => key === petKey);
const otherSessions = item => allSessions.value.filter(({ petKey, itemKey }) => petKey !== item.petKey || itemKey !== item.itemKey);
function replan(item, { count, gap, keep } = {}) {
  const plan = petOf(item).plans[item.itemKey];
  const kept = plan.slots.slice(0, count).slice(0, keep);
  count ??= plan.slots.length;
  gap ??= plan.gap;
  const slots = suggestSlots({ session: item, count, gap, kept: kept[0] ? kept : [], others: otherSessions(item), stay: stay.value, dayFor });
  petOf(item).plans[item.itemKey] = { gap, slots };
}
function moveSession(item, index, at) {
  petOf(item).plans[item.itemKey].slots[index] = at;
  if (index === 0) replan(item, { keep: 1 });
}
// Plans only what has no plan yet, so nothing the customer arranged moves on its own.
function syncPlans() {
  if (!stay.value) return;
  for (const pet of pets.value) {
    const items = petItems(pet);
    for (const key of Object.keys(pet.plans)) if (!items.some(({ itemKey }) => itemKey === key)) delete pet.plans[key];
    for (const item of items.filter(({ itemKey }) => !pet.plans[itemKey])) {
      pet.plans[item.itemKey] = { gap: 1, slots: [null] };
      replan(item);
    }
  }
}
function replanSessions() {
  const items = pets.value.flatMap(petItems);
  for (const item of items) petOf(item).plans[item.itemKey].slots.fill(null);
  for (const item of items) replan(item);
}
function describeIssue({ petKey, itemKey, index, message }) {
  const pet = petOf({ petKey });
  const at = pet.plans[itemKey]?.slots[index];
  const when = at ? ` (${shortDay(at.ngay)}, ${shiftLabel(at)})` : "";
  const { name } = petItems(pet).find(item => item.itemKey === itemKey);
  return { id: `pet-${petKey}-${itemKey}-${index}`, text: `${petLabel(pet, pets.value.indexOf(pet))} · ${name} buổi ${index + 1}${when}: ${message}` };
}
// Turns one entry of the server's CAPACITY_EXCEEDED errors[] into the step and control that fix it.
function capacityProblem({ field = "", message }) {
  const [, petIndex, sessionIndex] = field.match(/^thuCung\[(\d+)\]\.dichVu\[(\d+)\]/) ?? [];
  const session = hasHotel.value && petIndex && petSessions(pets.value[petIndex])[sessionIndex];
  if (session) {
    const { id, text } = describeIssue({ ...session, message });
    return { step: 2, id, message: text };
  }
  const id = field === "maKhungGioTra" ? "checkout-section" : field.endsWith(".maLoaiPhong") ? "room-section" : "date-slot-section";
  return { step: 1, id, message };
}
function needsMedicine(pet) {
  return pet.care.viec.includes("UONG_THUOC");
}
function careNote(pet) {
  const { tenThuoc, lieuThuoc, ghiChuThuoc } = pet.care;
  const parts = needsMedicine(pet) ? [tenThuoc, lieuThuoc, ghiChuThuoc] : [ghiChuThuoc];
  return parts.map(part => part.trim()).filter(Boolean).join(" · ");
}
function careErrors(pet) {
  const issues = [];
  if (!petRoom(pet) || !pet.care.viec.length) return issues;
  if (needsMedicine(pet)) {
    if (!pet.care.tenThuoc.trim()) issues.push(["name", "Nhập tên thuốc."]);
    if (!pet.care.lieuThuoc.trim()) issues.push(["dose", "Nhập liều và giờ uống."]);
  }
  if (!issues.length && careNote(pet).length > 500) {
    const field = pet.care.ghiChuThuoc.trim() ? "note" : "dose";
    issues.push([field, "Tên thuốc, liều và dặn dò sau khi ghép không được vượt quá 500 ký tự."]);
  }
  return issues;
}
function privateCare(pet) {
  if (!petRoom(pet) || !pet.care.viec.length) return undefined;
  const ghiChuThuoc = careNote(pet);
  return { viec: [...pet.care.viec], ...(ghiChuThuoc ? { ghiChuThuoc } : {}) };
}

function demand() {
  return {
    maKhungGio: selectedShift.value.maKhungGio,
    maKhungGioTra: hasHotel.value ? shiftOf(checkout.value).maKhungGio : undefined,
    ngayTra: hasHotel.value ? checkout.value.ngay : slot.value.ngay,
    maKhachHang: props.internalMode ? contact.value.maKhachHang : undefined,
    thuCung: pets.value.map((pet) => {
      const entry = {
        maThuCung: pet.maThuCung,
        giong: pet.giong,
        canNangKhaiBao: pet.canNangKhaiBao,
        ghiChuDiUng: pet.ghiChuDiUng,
        maLoaiPhong: petRoom(pet),
        dichVu: petSessions(pet).map(({ maCombo, maDichVu, slot: at }) => ({ ...(maCombo ? { maCombo } : { maDichVu }), maKhungGio: shiftOf(at).maKhungGio })),
        chamSocRieng: privateCare(pet),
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
  if (!clientSummary.value && !serverSummary.value) error.value = "";
  try {
    const response = await callOperation("checkAvailability", demand(), true);
    if (sequence !== inputSequence) return;
    if (response?.data) availabilityInfo.value = response.data;
    if (!response.success) throw new Error(response.message || "Chưa thể kiểm tra sức chứa.");
    if (!response.data.coTheDat) {
      availabilityState.value = "blocked";
      availabilityError.value = response.data.lyDo || "Chưa thể đặt ca này.";
      await load(); // the pickers were showing older numbers
      return;
    }
    availabilityState.value = minutesInsufficient.value ? "blocked" : "ok";
  }
  catch (e) {
    if (sequence === inputSequence) {
      availabilityState.value = "error";
      // Keep validation errors the user still has to fix; otherwise report as before.
      if (clientSummary.value || serverSummary.value) availabilityError.value = e.message || "Chưa thể kiểm tra sức chứa.";
      else await showError(e);
    }
  }
}
async function refresh() {
  availabilityState.value = "checking";
  await load();
  if (canCheck.value) await check();
  else scheduleCheck();
}
// Router scrollBehavior resets to top on hash navigation, so move focus manually.
async function focusField(id) {
  const el = document.getElementById(id);
  if (!el) return;
  const box = el.closest("details");
  if (box) box.open = true;
  const target = el.matches("input, select, textarea, button") ? el : el.querySelector(".day:not([disabled])") ?? el.querySelector("input:not([disabled]), select:not([disabled]), button:not([disabled])");
  el.scrollIntoView?.({ block: "center" });
  (target ?? el).focus?.();
}
const fieldMessages = list => Object.fromEntries(list.filter(item => item.field).map(({ field, fieldMessage }) => [field, fieldMessage]));

// Every mistake carries the step where it can be fixed.
function validateForm() {
  const list = [];
  const add = (step, id, message, field, fieldMessage) => list.push({ step, id, message, field, fieldMessage });
  if (intakeProblem.value) add(1, slot.value ? "intake-section" : "date-slot-section", intakeProblem.value);
  if (returnProblem.value) add(1, checkout.value?.ngay && !dayFor(checkout.value.ngay)?.ngayNghi ? "checkout-section" : "date-slot-section", returnProblem.value);
  if (hotelMode.value && !hasHotel.value) add(1, "room-section", "Chọn ít nhất một phòng.", "room-section", "Chọn ít nhất một phòng.");
  for (const { tenPhong, problem } of roomRows.value) if (problem) add(1, "room-section", `${tenPhong}: ${problem}`);
  pets.value.forEach((pet, i) => {
    const label = petLabel(pet, i);
    const nameId = `pet-${pet.key}-name`, weightId = `pet-${pet.key}-weight`;
    if (!pet.maThuCung && !String(pet.tenThuCung ?? "").trim()) add(2, nameId, `${label}: Nhập tên bé.`, nameId, "Nhập tên bé.");
    if (!(pet.canNangKhaiBao > 0)) add(2, weightId, `${label}: Nhập cân nặng lớn hơn 0.`, weightId, "Nhập cân nặng lớn hơn 0.");
    else if (!/^\d+(\.\d{1,2})?$/.test(String(pet.canNangKhaiBao))) add(2, weightId, `${label}: Cân nặng tối đa 2 chữ số thập phân`, weightId, "Cân nặng tối đa 2 chữ số thập phân");
    else if (pet.canNangKhaiBao > 150) add(2, weightId, `${label}: Cân nặng tối đa 150 kg`, weightId, "Cân nặng tối đa 150 kg");
    if (!petSessions(pet).length && !petRoom(pet)) add(2, `pet-${pet.key}-services`, `${label}: Chọn ít nhất một dịch vụ.`, `pet-${pet.key}-services`, "Chọn ít nhất một dịch vụ.");
    for (const issue of sessionIssues.value.filter(({ petKey }) => petKey === pet.key)) add(2, issue.id, issue.text);
    for (const [field, message] of careErrors(pet)) {
      const id = `pet-${pet.key}-medicine-${field}`;
      add(2, id, `${label}: ${message}`, id, message);
    }
  });
  const contactStep = props.internalMode ? 1 : 3;
  if (!String(contact.value.hoTen ?? "").trim()) add(contactStep, "contact-name", "Nhập họ tên.", "contact-name", "Nhập họ tên.");
  if (!/^[0-9]{10}$/.test(String(contact.value.soDienThoai ?? "").trim())) add(contactStep, "contact-phone", "Số điện thoại cần đúng 10 số.");
  if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(String(contact.value.email ?? "").trim())) add(contactStep, "contact-email", "Email chưa đúng, ví dụ ten@gmail.com.");
  return list.sort((a, b) => a.step - b.step);
}

// Opens the earliest step that has a problem. Links there work, later ones are listed as text.
async function showProblems(message, list) {
  step.value = list[0]?.step ?? 1;
  error.value = message;
  errors.value = list;
  clientSummary.value = true;
  await nextTick();
  errorSummary.value?.focus();
}

// The server asks for an email code only while otpEmail is on; its proof covers one phone + email pair.
const otpContact = ref(null);
let verified = null;
const proofFor = ({ soDienThoai, email }) =>
  verified?.soDienThoai === soDienThoai && verified.email === email ? verified.proof : undefined;
function useProof(result) {
  verified = result;
  if (!otpContact.value) return; // left the page while the code was being checked
  otpContact.value = null;
  submit();
}

async function submit() {
  submitted.value = true;
  if (busy.value || (step.value === 3 && availabilityState.value === "checking")) return;
  error.value = ""; errors.value = []; clientSummary.value = serverSummary.value = false;
  if (!uncertain.value) {
    const found = validateForm().filter(item => item.step <= step.value);
    if (found.length) {
      const list = found.filter(item => item.step === found[0].step);
      fieldErrors.value = fieldMessages(list);
      if (list.some(e => e.id === "contact-phone")) contactTouched.value.phone = true;
      if (list.some(e => e.id === "contact-email")) contactTouched.value.email = true;
      return showProblems("Còn vài chỗ cần sửa:", list);
    }
    // Pets that lost their room before anything was typed for them.
    if (step.value === 1 && hasHotel.value) {
      const kept = pets.value.filter(pet => petRoom(pet) || !isBlankPet(pet));
      if (kept.length < pets.value.length) pets.value = kept;
    }
    if (step.value < 3) return goTo(step.value + 1);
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
      const bookingProof = proofFor(contact.value);
      if (bookingProof) command.bookingProof = bookingProof;
    }
    busy.value = true;
    const response = props.internalMode
      ? await bookingService.createInternalBooking(command)
      : await createCustomerBooking(command);
    if (!response.success) throw response;
    uncertain.value = false; command = null; verified = null; emit("created", response.data);
  } catch (e) {
    if (busy.value && !props.internalMode && e.errorCode === "PROOF_SCOPE_INVALID") {
      uncertain.value = false; command = null; verified = null;
      otpContact.value = { soDienThoai: contact.value.soDienThoai, email: contact.value.email };
      return;
    }
    if (busy.value && (!e.errorCode || e.errorCode === "TEMPORARY_FAILURE")) uncertain.value = true;
    else if (busy.value) {
      uncertain.value = false;
      command = null;
      availabilityState.value = "idle";
      if (["CAPACITY_EXCEEDED", "INVALID_TRANSITION"].includes(e.errorCode)) await load();
      scheduleCheck();
    }
    if (e.errorCode === "CAPACITY_EXCEEDED") {
      const list = (e.errors ?? []).map(capacityProblem).sort((a, b) => a.step - b.step);
      return showProblems(e.message || "Không đủ chỗ cho lịch đã chọn.", list);
    }
    await showError(e);
    if (busy.value) serverSummary.value = true; // the capacity check that follows must not wipe it
  } finally { busy.value = false; }
}
const stayPeriod = () => ({ nights: nightCount.value, returnFrom: shiftOf(checkout.value).gioBatDau });
// Without a weight yet, prices start from the smallest size.
const smallestWeight = computed(() => Math.max(0.1, Math.min(...(catalog.value.khoangSize ?? []).map(({ tuKg }) => tuKg), 150)));
function petEstimate(pet, sessions = petSessions(pet)) {
  const roomId = petRoom(pet);
  if (roomId && !stay.value) throw new Error("Chưa chọn đủ ngày nhận và trả.");
  return estimateStay(
    { roomId, weight: pet.canNangKhaiBao > 0 ? pet.canNangKhaiBao : smallestWeight.value, sessions, privateCare: Boolean(privateCare(pet)) },
    roomId ? stayPeriod() : { nights: 0 },
    catalog.value,
  );
}
const bill = computed(() => {
  const lines = [];
  let sum = 0, atLeast = false;
  pets.value.forEach((pet, i) => {
    const add = (text, amount, rough = false) => {
      lines.push({ key: `${pet.key}-${lines.length}`, text: pets.value.length > 1 ? `${petLabel(pet, i)}: ${text}` : text, amount: amount === null ? "Chưa có giá" : `${rough ? "từ " : ""}${formatVnd(amount)}` });
      sum += amount ?? 0;
      atLeast ||= rough || amount === null;
    };
    for (const item of petItems(pet)) {
      const sessions = petSessions(pet).filter(({ itemKey }) => itemKey === item.itemKey);
      let spa = null;
      try { spa = petEstimate({ ...pet, roomId: "" }, sessions).spa; } catch { /* no price for this size */ }
      add(sessions.length > 1 ? `${item.name} × ${sessions.length} buổi` : item.name, spa, !(pet.canNangKhaiBao > 0));
    }
    if (!petRoom(pet) || !stay.value) return;
    const { room, surcharge, care } = petEstimate(pet, []);
    add(`${roomName(petRoom(pet))} ${nightCount.value ? `× ${nightCount.value} đêm` : "· gửi trong ngày"}`, room);
    if (surcharge) add("Phụ thu trả ca chiều", surcharge);
    if (care) add(`Chăm sóc riêng × ${careUnits.value}`, care);
  });
  return { lines, sum, total: sum > 0 ? `${atLeast ? "từ " : ""}${formatVnd(sum)}` : "Chưa có" };
});
function formatVnd(amount) {
  return `${new Intl.NumberFormat("vi-VN").format(amount)} đ`;
}
// The server answer wins; before a full check is possible the loaded numbers say what is already known.
const capacity = computed(() => {
  if (["blocked", "error"].includes(availabilityState.value)) {
    const minutes = minutesInsufficient.value && `Ca nhận chỉ còn ${availabilityInfo.value.phutConLai} phút làm Spa, đơn này cần ${intakeMinutes.value} phút. Hãy đổi ca hoặc bớt dịch vụ.`;
    return { ok: false, problems: [availabilityError.value || minutes || "Chưa kiểm tra được chỗ. Hãy thử lại."] };
  }
  const problems = [
    ...roomRows.value.filter(({ problem }) => problem).map(({ tenPhong, problem }) => `${tenPhong}: ${problem}`),
    ...sessionIssues.value.map(({ text }) => text),
  ];
  const known = hotelMode.value ? Boolean(stay.value) : !intakeProblem.value && hasSpa.value;
  return { ok: !problems.length && known, problems };
});
const estimatedDeposit = computed(() => {
  const policy = catalog.value?.chinhSachCoc;
  if (!hasHotel.value || !policy?.yeuCauCocHotel || !(policy?.tyLe > 0) || !(bill.value.sum > 0)) return 0;
  return estimateDeposit(bill.value.sum, policy.tyLe);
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
async function loadPage() {
  load().then(pickDefaults);
  try { const response = await catalogService.catalog(); if (response.success === false) throw response; catalog.value = response.data; applyPreselect(); }
  catch (e) { await showError(e); }
}
onMounted(loadPage);
// Back/Forward keeps the draft, but prices and free places may have changed meanwhile.
let away = false;
// A reload loses the draft; it holds a phone number, so it is not saved in the browser. Ask first instead.
function warnBeforeReload(event) {
  const { hoTen, soDienThoai, email } = contact.value;
  if (away || !(hoTen || email || soDienThoai !== (props.initialPhone || "") || !pets.value.every(isBlankPet))) return;
  event.preventDefault();
}
onMounted(() => window.addEventListener("beforeunload", warnBeforeReload));
onDeactivated(() => {
  away = true;
  if (checkTimer) clearTimeout(checkTimer);
  checkTimer = null;
  pendingRemoval.value = otpContact.value = null; // their dialogs live in <body> and would stay on screen
});
onActivated(() => {
  if (!away) return;
  away = false;
  loadPage();
  if (!uncertain.value) scheduleCheck();
});
onBeforeUnmount(() => {
  window.removeEventListener("beforeunload", warnBeforeReload);
  if (checkTimer) clearTimeout(checkTimer);
});
</script>
