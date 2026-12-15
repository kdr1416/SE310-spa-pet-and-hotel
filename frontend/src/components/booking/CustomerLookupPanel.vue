<template>
  <section v-if="auth.can('CUSTOMER_LOOKUP')" class="panel space-y-4">
    <h3>Tra cứu hồ sơ khách hàng theo số điện thoại</h3>
    <form data-testid="customer-lookup-form" class="flex flex-wrap items-end gap-3" @submit.prevent="search">
      <label class="label">Số điện thoại (10 chữ số)
        <input v-model="phone" data-testid="lookup-phone" class="field" type="tel" pattern="[0-9]{10}" required />
      </label>
      <button type="submit" class="btn" :disabled="searching">{{ searching ? "Đang tìm…" : "Tìm khách" }}</button>
    </form>
    <p v-if="error" role="alert" class="text-sm text-red-800">{{ error }}</p>
    <p v-if="message" role="status" class="text-sm">{{ message }}</p>
    <div v-for="customer in customers" :key="customer.maKhachHang" class="rounded-xl border border-primary-100 p-3 space-y-3">
      <div class="flex flex-wrap items-center justify-between gap-2">
        <div>
          <strong>{{ customer.hoTen }}</strong> · {{ customer.soDienThoai }} · {{ customer.email }}
          <CustomerRiskBadge class="ml-2" :warning="customer.canhBao" />
        </div>
        <button type="button" class="btn-primary" :data-testid="`select-customer-${customer.maKhachHang}`" @click="selectCustomer(customer)">
          Chọn tạo đơn
        </button>
      </div>
      <ul v-if="customer.thuCung?.length" class="space-y-2 text-sm">
        <li v-for="pet in customer.thuCung" :key="pet.maThuCung" class="flex flex-wrap items-center justify-between gap-2 border-t border-primary-100 pt-2">
          <span>{{ pet.tenThuCung }} ({{ pet.loaiPet }}) · {{ pet.giong || "Chưa rõ giống" }} · {{ pet.canNang }}kg · Dị ứng: {{ pet.ghiChuDiUng || "Không" }}</span>
          <button type="button" class="btn text-xs" :data-testid="`edit-pet-${pet.maThuCung}`" @click="startEdit(pet)">Sửa thú cưng</button>
        </li>
      </ul>
    </div>
    <form v-if="editingPet" data-testid="edit-pet-form" class="rounded-xl border border-primary-200 p-3 space-y-3" @submit.prevent="savePet">
      <h4>Cập nhật thú cưng #{{ editingPet.maThuCung }}</h4>
      <fieldset :disabled="editBusy" class="grid gap-3 sm:grid-cols-2">
        <label class="label">Tên thú cưng<input v-model="petForm.tenThuCung" data-testid="edit-pet-name" class="field" maxlength="150" /></label>
        <label class="label">Giống<input v-model="petForm.giong" data-testid="edit-pet-breed" class="field" maxlength="150" /></label>
        <label class="label">Cân nặng (kg)<input v-model.number="petForm.canNang" data-testid="edit-pet-weight" class="field" type="number" min="0.1" max="150" step="0.1" /></label>
        <label class="label">Loại lông<input v-model="petForm.loaiLong" class="field" maxlength="100" /></label>
        <label class="label">Ghi chú dị ứng<input v-model="petForm.ghiChuDiUng" data-testid="edit-pet-allergy" class="field" maxlength="2000" /></label>
        <label class="label">Ngày sinh<input v-model="petForm.ngaySinh" class="field" type="date" /></label>
      </fieldset>
      <div class="flex gap-2">
        <button type="submit" class="btn-primary" :disabled="editBusy">{{ editUncertain ? "Thử lại cập nhật" : "Lưu thông tin thú cưng" }}</button>
        <button type="button" class="btn" :disabled="editBusy" @click="editingPet = null">Đóng</button>
      </div>
    </form>
  </section>
</template>
<script setup>
import { ref } from "vue";
import { useAuthStore } from "@/stores/auth";
import { bookingService } from "@/services/api/bookingService";
import { useSpaCommand } from "@/composables/useSpaCommand";
import CustomerRiskBadge from "./CustomerRiskBadge.vue";

const emit = defineEmits(["select"]);
const auth = useAuthStore();
const editCmd = useSpaCommand();
const { busy: editBusy, uncertain: editUncertain } = editCmd;
const phone = ref(""), searching = ref(false), customers = ref([]), error = ref(""), message = ref("");
const editingPet = ref(null);
const petForm = ref({ tenThuCung: "", giong: "", canNang: null, loaiLong: "", ghiChuDiUng: "", ngaySinh: "" });

async function search() {
  searching.value = true; error.value = ""; message.value = "";
  try {
    const res = await bookingService.lookupCustomer({ soDienThoai: phone.value });
    if (!res.success) throw res;
    customers.value = res.data ?? [];
    if (!customers.value.length) message.value = "Chưa có hồ sơ khách hàng với số điện thoại này.";
  } catch (e) {
    error.value = e.message || "Không tra cứu được khách hàng.";
  } finally {
    searching.value = false;
  }
}

function selectCustomer(customer) {
  emit("select", { soDienThoai: customer.soDienThoai ?? "", maKhachHang: customer.maKhachHang });
}

function startEdit(pet) {
  editingPet.value = pet;
  petForm.value = {
    tenThuCung: pet.tenThuCung ?? "",
    giong: pet.giong ?? "",
    canNang: pet.canNang ?? null,
    loaiLong: pet.loaiLong ?? "",
    ghiChuDiUng: pet.ghiChuDiUng ?? "",
    ngaySinh: pet.ngaySinh ?? "",
  };
}

async function savePet() {
  if (!editingPet.value || editBusy.value) return;
  error.value = ""; message.value = "";
  try {
    const res = await editCmd.run(
      { petId: editingPet.value.maThuCung, ...petForm.value },
      bookingService.updatePet,
    );
    const updated = res.data;
    customers.value = customers.value.map((c) => ({
      ...c,
      thuCung: (c.thuCung ?? []).map((p) => (p.maThuCung === updated.maThuCung ? updated : p)),
    }));
    editingPet.value = null;
    message.value = "Đã cập nhật thông tin thú cưng.";
  } catch (e) {
    error.value = e.message || "Không thể cập nhật thú cưng.";
  }
}
</script>
