<template>
  <fieldset class="panel space-y-4" :disabled="disabled">
    <legend class="text-sm font-semibold">0. Khách hàng tại quầy</legend>

    <div class="grid gap-4 sm:grid-cols-3">
      <label class="label">
        Số điện thoại *
        <input
          :value="modelValue.soDienThoai"
          data-testid="phone"
          class="field min-h-[44px] tabular-nums"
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
        <span v-if="phoneError" id="counter-phone-error" class="mt-1 text-xs text-red-700">{{ phoneError }}</span>
      </label>

      <label class="label">
        Họ và tên *
        <input
          :value="modelValue.hoTen"
          data-testid="name"
          class="field min-h-[44px]"
          required
          maxlength="100"
          autocomplete="name"
          @input="updateField('hoTen', $event.target.value)"
        />
      </label>

      <label class="label">
        Email *
        <input
          :value="modelValue.email"
          data-testid="email"
          class="field min-h-[44px]"
          type="email"
          required
          autocomplete="email"
          :aria-invalid="emailError ? 'true' : undefined"
          :aria-describedby="emailError ? 'counter-email-error' : undefined"
          @input="updateField('email', $event.target.value)"
          @blur="touched.email = true"
        />
        <span v-if="emailError" id="counter-email-error" class="mt-1 text-xs text-red-700">{{ emailError }}</span>
      </label>
    </div>

    <p v-if="searching" role="status" class="text-xs text-stone-600">Đang tra cứu hồ sơ khách hàng…</p>
    <p v-else-if="lookupError" role="alert" class="rounded-lg border border-red-200 bg-red-50 px-3 py-2 text-xs text-red-800">
      {{ lookupError }}
    </p>
    <p v-else-if="noMatch" role="status" class="text-xs text-stone-600">
      Khách mới — nhập họ tên và email
    </p>

    <div v-if="candidates.length > 1 && !matchedCustomer" class="space-y-2 rounded-lg border border-stone-200 bg-stone-50 p-3">
      <p class="text-xs font-semibold text-zinc-900">Có nhiều hồ sơ trùng SĐT — chọn khách hàng:</p>
      <div class="flex flex-wrap gap-2">
        <button
          v-for="cust in candidates"
          :key="cust.maKhachHang"
          type="button"
          class="min-h-[44px] rounded-lg border border-stone-300 bg-white px-3 py-2 text-left text-xs hover:border-orange-400 focus-visible:outline-2 focus-visible:outline-teal-600"
          :data-testid="`pick-customer-${cust.maKhachHang}`"
          @click="pickCustomer(cust)"
        >
          <strong class="text-zinc-900">{{ cust.hoTen }}</strong>
          <span v-if="cust.email" class="ml-1.5 text-stone-600">{{ maskEmail(cust.email) }}</span>
          <CustomerRiskBadge class="ml-1.5" :warning="cust.canhBao" :show-reason="false" />
        </button>
      </div>
    </div>

    <div v-if="matchedCustomer" class="space-y-2 rounded-lg border border-stone-200 bg-stone-50/70 p-3">
      <CustomerRiskBadge :warning="matchedCustomer.canhBao" />
      <div class="flex flex-wrap items-center justify-between gap-2">
        <p class="text-xs font-semibold text-zinc-900">
          Thú cưng đã lưu của {{ matchedCustomer.hoTen }} (chọn con đến hôm nay):
        </p>
        <button
          type="button"
          data-testid="new-pet"
          class="btn min-h-[44px] text-xs focus-visible:outline-2 focus-visible:outline-teal-600"
          @click="emit('add-new-pet')"
        >
          + Thú cưng mới
        </button>
      </div>

      <div v-if="matchedCustomer.thuCung?.length" class="flex flex-wrap gap-2">
        <button
          v-for="pet in matchedCustomer.thuCung"
          :key="pet.maThuCung"
          type="button"
          class="min-h-[44px] rounded-lg border px-3 py-2 text-xs transition-colors focus-visible:outline-2 focus-visible:outline-teal-600"
          :data-testid="`pet-suggestion-${pet.maThuCung}`"
          :aria-pressed="selectedPetIds.includes(pet.maThuCung) ? 'true' : 'false'"
          :class="selectedPetIds.includes(pet.maThuCung)
            ? 'border-orange-700 bg-orange-50 text-zinc-900'
            : 'border-stone-200 bg-white hover:border-orange-400'"
          @click="emit('toggle-pet', pet)"
        >
          {{ pet.tenThuCung }} · {{ pet.loaiPet === "MEO" ? "Mèo" : "Chó" }}
        </button>
      </div>
      <p v-else class="text-xs text-stone-600">Khách hàng chưa có hồ sơ thú cưng. Nhập thông tin thú cưng bên dưới.</p>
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
  return /^[0-9]{10}$/.test(val) ? "" : "Số điện thoại phải gồm đúng 10 chữ số.";
});

const emailError = computed(() => {
  if (!touched.email) return "";
  const val = String(props.modelValue?.email || "").trim();
  return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(val) ? "" : "Email chưa đúng định dạng.";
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
