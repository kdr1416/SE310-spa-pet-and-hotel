<template>
  <Dialog
    :visible="!!contact"
    modal
    header="Nhập mã xác nhận"
    :closable="!verifying"
    :close-on-escape="!verifying"
    :style="{ width: 'min(92vw, 26rem)' }"
    @update:visible="v => { if (!v) close(); }"
  >
    <form v-if="contact" class="space-y-4" data-testid="otp-form" novalidate @submit.prevent="verify">
      <p v-if="challenge" class="text-sm">Đã gửi mã 6 số tới <strong class="break-all">{{ contact.email }}</strong>. Thư có thể mất khoảng một phút, nhớ xem cả mục Spam.</p>
      <p v-else-if="sending" class="text-sm">Đang gửi mã tới <strong class="break-all">{{ contact.email }}</strong>…</p>
      <div>
        <label for="otp-code" class="mb-1 block text-sm font-bold">Mã xác nhận</label>
        <input
          id="otp-code"
          :value="code"
          data-testid="otp-code"
          class="field w-full"
          inputmode="numeric"
          autocomplete="one-time-code"
          autofocus
          :aria-invalid="error ? 'true' : undefined"
          :aria-describedby="error ? 'otp-error' : undefined"
          @input="onInput"
        />
      </div>
      <p v-if="error" id="otp-error" role="alert" class="text-sm text-rose-700">{{ error }}</p>
      <div class="flex flex-wrap justify-end gap-2">
        <button type="button" class="btn" data-testid="otp-close" :disabled="verifying" @click="close">Sửa thông tin</button>
        <button type="button" class="btn" data-testid="otp-resend" :disabled="sending || verifying || wait > 0" @click="send">{{ wait > 0 ? `Gửi lại mã (${wait}s)` : "Gửi lại mã" }}</button>
        <button type="submit" class="btn-primary" :disabled="!challenge || sending || verifying">{{ verifying ? "Đang kiểm tra…" : "Xác nhận" }}</button>
      </div>
    </form>
  </Dialog>
</template>

<script setup>
import { onBeforeUnmount, ref, watch } from "vue";
import Dialog from "primevue/dialog";
import { bookingService } from "@/services/api/bookingService";

// contact = { soDienThoai, email } while the dialog is open, null when closed.
const props = defineProps({ contact: { type: Object, default: null } });
const emit = defineEmits(["close", "verified"]);

const code = ref(""), error = ref(""), sending = ref(false), verifying = ref(false), wait = ref(0), challenge = ref(null);
let owner = "", requestId = null, sendSequence = 0, timer = null;

const close = () => { if (!verifying.value) emit("close"); };

function onInput(event) {
  // Mail apps may paste "123 456".
  code.value = event.target.value = event.target.value.replace(/\D/g, "").slice(0, 6);
}

function countDown(seconds) {
  clearTimeout(timer);
  wait.value = seconds;
  if (seconds > 0) timer = setTimeout(() => countDown(seconds - 1), 1000);
}

async function send() {
  const sequence = ++sendSequence;
  const { soDienThoai, email } = props.contact;
  // Kept after a lost reply, so the retry replays the same code instead of hitting the resend limit.
  requestId ??= crypto.randomUUID();
  sending.value = true;
  error.value = "";
  try {
    const { data } = await bookingService.sendBookingOtp({ requestId, soDienThoai, email });
    if (sequence !== sendSequence) return;
    challenge.value = data;
    requestId = null;
    code.value = "";
    countDown(data.guiLaiSau);
  } catch (e) {
    if (sequence !== sendSequence) return;
    if (e.errorCode && e.errorCode !== "TEMPORARY_FAILURE") requestId = null;
    error.value = e.message || "Chưa gửi được mã. Hãy thử lại.";
  } finally {
    if (sequence === sendSequence) sending.value = false;
  }
}

async function verify() {
  if (!challenge.value || sending.value || verifying.value) return;
  if (code.value.length !== 6) { error.value = "Nhập đủ 6 số trong email."; return; }
  const contact = props.contact;
  verifying.value = true;
  error.value = "";
  try {
    const { data } = await bookingService.verifyBookingOtp({ challengeId: challenge.value.challengeId, maOtp: code.value });
    challenge.value = null; // a code works once
    emit("verified", { ...contact, proof: data.proof });
  } catch (e) {
    error.value = e.message || "Chưa kiểm tra được mã. Hãy thử lại.";
  } finally { verifying.value = false; }
}

watch(() => props.contact, (contact) => {
  if (!contact) return;
  code.value = error.value = "";
  const key = `${contact.soDienThoai}|${contact.email}`;
  if (key === owner && (sending.value || (challenge.value && Date.parse(challenge.value.hetHanAt) > Date.now()))) return;
  if (key !== owner) { requestId = null; countDown(0); }
  owner = key;
  challenge.value = null;
  send();
});
onBeforeUnmount(() => clearTimeout(timer));
</script>
