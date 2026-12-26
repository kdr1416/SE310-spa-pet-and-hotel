<template>
  <fieldset class="grp" :disabled="disabled">
    <legend>Khách hàng</legend>

    <div class="g3">
      <label class="f">
        <span>Số điện thoại *</span>
        <input
          :value="modelValue.soDienThoai"
          id="contact-phone"
          data-testid="phone"
          class="field"
          type="tel"
          inputmode="numeric"
          required
          autocomplete="tel"
          pattern="[0-9]{10}"
          :aria-invalid="phoneError ? 'true' : undefined"
          :aria-describedby="phoneError ? 'counter-phone-error' : undefined"
          @input="onPhoneInput($event.target.value)"
          @blur="touched.phone = true"
        />
        <span v-if="phoneError" id="counter-phone-error" class="fe">{{ phoneError }}</span>
      </label>

      <label class="f">
        <span>Họ tên *</span>
        <input
          :value="modelValue.hoTen"
          id="contact-name"
          data-testid="name"
          class="field"
          required
          maxlength="100"
          autocomplete="name"
          @input="updateField('hoTen', $event.target.value)"
        />
      </label>

      <label class="f">
        <span>Email nhận xác nhận *</span>
        <input
          :value="modelValue.email"
          id="contact-email"
          data-testid="email"
          class="field"
          type="email"
          required
          autocomplete="email"
          :aria-invalid="emailError ? 'true' : undefined"
          :aria-describedby="emailError ? 'counter-email-error' : undefined"
          @input="updateField('email', $event.target.value)"
          @blur="touched.email = true"
        />
        <span v-if="emailError" id="counter-email-error" class="fe">{{ emailError }}</span>
      </label>
    </div>

    <p v-if="searching" role="status" class="mut mt-3">Đang tra cứu hồ sơ khách hàng…</p>
    <p v-else-if="lookupError" role="alert" class="fe mt-3">
      {{ lookupError }}
    </p>
    <p v-else-if="noMatch" role="status" class="mut mt-3">
      Khách mới — nhập họ tên và email
    </p>

    <div v-if="candidates.length > 1 && !matchedCustomer" class="mt-4 space-y-2">
      <p class="text-sm font-semibold">Số này có nhiều hồ sơ. Chọn đúng khách:</p>
      <div class="flex flex-wrap gap-2">
        <button
          v-for="cust in candidates"
          :key="cust.maKhachHang"
          type="button"
          class="btn"
          :data-testid="`pick-customer-${cust.maKhachHang}`"
          @click="pickCustomer(cust)"
        >
          <strong>{{ cust.hoTen }}</strong>
          <span v-if="cust.email" class="mut">{{ maskEmail(cust.email) }}</span>
          <CustomerRiskBadge :warning="cust.canhBao" :show-reason="false" />
        </button>
      </div>
    </div>

    <div v-if="matchedCustomer" class="mt-4 space-y-2">
      <CustomerRiskBadge :warning="matchedCustomer.canhBao" />
      <div class="flex flex-wrap items-center justify-between gap-2">
        <p class="text-sm font-semibold">
          {{ matchedCustomer.thuCung?.length ? "Chọn bé đã lưu" : "Khách chưa có hồ sơ thú cưng" }}
        </p>
        <button
          type="button"
          data-testid="new-pet"
          class="btn"
          @click="emit('add-new-pet')"
        >
          Thêm bé mới
        </button>
      </div>

      <div v-if="matchedCustomer.thuCung?.length" class="flex flex-wrap gap-2">
        <button
          v-for="pet in matchedCustomer.thuCung"
          :key="pet.maThuCung"
          type="button"
          class="btn"
          :data-testid="`pet-suggestion-${pet.maThuCung}`"
          :aria-pressed="selectedPetIds.includes(pet.maThuCung) ? 'true' : 'false'"
          @click="emit('toggle-pet', pet)"
        >
          <span v-if="selectedPetIds.includes(pet.maThuCung)" aria-hidden="true">✓</span>{{ pet.tenThuCung }} · {{ pet.loaiPet === "MEO" ? "Mèo" : "Chó" }}
        </button>
      </div>
    </div>
  </fieldset>
</template>

<script setup>
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from "vue";
import { bookingService } from "@/services/api/bookingService";
import CustomerRiskBadge from "./CustomerRiskBadge.vue";

const props = defineProps({
  modelValue: {
    type: Object,
    default: () => ({ soDienThoai: "", hoTen: "", email: "", maKhachHang: undefined }),
  },
  selectedPetIds: { type: Array, default: () => [] },
  disabled: { type: Boolean, default: false },
  canLookup: { type: Boolean, default: true },
});

const emit = defineEmits(["update:modelValue", "toggle-pet", "add-new-pet", "customer-changed"]);

const searching = ref(false);
const lookupError = ref("");
const noMatch = ref(false);
const candidates = ref([]);
const matchedCustomer = ref(null);
const touched = reactive({ phone: false, email: false });

let lookupTimer = null;
let lookupSequence = 0;

const phoneError = computed(() => {
  if (!touched.phone) return "";
  const val = String(props.modelValue?.soDienThoai || "").trim();
  return /^[0-9]{10}$/.test(val) ? "" : "Số điện thoại cần đúng 10 số.";
});

const emailError = computed(() => {
  if (!touched.email) return "";
  const val = String(props.modelValue?.email || "").trim();
  return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(val) ? "" : "Email chưa đúng, ví dụ ten@gmail.com.";
});

function maskEmail(email) {
  const [local, domain] = String(email || "").split("@");
  if (!domain) return email;
  return `${local.slice(0, 2)}***@${domain}`;
}

function updateField(field, value) {
  emit("update:modelValue", { ...props.modelValue, [field]: value });
}

function pickCustomer(customer) {
  matchedCustomer.value = customer;
  emit("customer-changed");
  emit("update:modelValue", {
    soDienThoai: customer.soDienThoai ?? props.modelValue.soDienThoai,
    hoTen: customer.hoTen ?? "",
    email: customer.email ?? "",
    maKhachHang: customer.maKhachHang,
  });
}

function scheduleLookup(phone) {
  if (lookupTimer) {
    clearTimeout(lookupTimer);
    lookupTimer = null;
  }
  lookupSequence++;
  lookupError.value = "";
  noMatch.value = false;
  candidates.value = [];
  matchedCustomer.value = null;

  if (!props.canLookup || !/^[0-9]{10}$/.test(phone)) {
    searching.value = false;
    return;
  }

  const seq = lookupSequence;
  searching.value = true;
  lookupTimer = setTimeout(async () => {
    lookupTimer = null;
    try {
      const res = await bookingService.lookupCustomer({ soDienThoai: phone });
      if (seq !== lookupSequence) return;
      if (res?.success === false) throw res;
      const list = Array.isArray(res?.data) ? res.data : [];
      candidates.value = list;
      if (list.length === 0) {
        noMatch.value = true;
        emit("update:modelValue", { ...props.modelValue, maKhachHang: undefined });
      } else if (list.length === 1) {
        const cust = list[0];
        matchedCustomer.value = cust;
        emit("update:modelValue", {
          soDienThoai: phone,
          hoTen: cust.hoTen ?? "",
          email: cust.email ?? "",
          maKhachHang: cust.maKhachHang,
        });
      } else {
        const preselected = list.find((c) => c.maKhachHang === props.modelValue?.maKhachHang);
        if (preselected) {
          matchedCustomer.value = preselected;
          emit("update:modelValue", {
            soDienThoai: phone,
            hoTen: preselected.hoTen ?? "",
            email: preselected.email ?? "",
            maKhachHang: preselected.maKhachHang,
          });
        } else {
          emit("update:modelValue", { ...props.modelValue, maKhachHang: undefined });
        }
      }
    } catch (e) {
      if (seq !== lookupSequence) return;
      lookupError.value = e?.message || "Không tra cứu được khách hàng.";
      emit("update:modelValue", { ...props.modelValue, maKhachHang: undefined });
    } finally {
      if (seq === lookupSequence) searching.value = false;
    }
  }, 300);
}

function onPhoneInput(value) {
  const cleaned = String(value ?? "");
  emit("customer-changed");
  emit("update:modelValue", {
    ...props.modelValue,
    soDienThoai: cleaned,
    maKhachHang: undefined,
  });
  scheduleLookup(cleaned.trim());
}

watch(
  () => props.modelValue?.soDienThoai,
  (nextPhone, prevPhone) => {
    if (nextPhone === prevPhone) return;
    if (matchedCustomer.value?.soDienThoai === nextPhone) return;
    const trimmed = String(nextPhone || "").trim();
    if (/^[0-9]{10}$/.test(trimmed) && !searching.value && !matchedCustomer.value && !candidates.value.length && !noMatch.value) {
      scheduleLookup(trimmed);
    }
  },
);

onMounted(() => {
  const initial = String(props.modelValue?.soDienThoai || "").trim();
  if (/^[0-9]{10}$/.test(initial)) {
    scheduleLookup(initial);
  }
});

onBeforeUnmount(() => {
  if (lookupTimer) clearTimeout(lookupTimer);
});
</script>
