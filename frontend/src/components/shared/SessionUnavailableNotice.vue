<template>
  <main id="main-content" class="panel mx-auto my-12 max-w-xl space-y-4" aria-labelledby="session-unavailable-title">
    <h1 id="session-unavailable-title">Chưa xác minh được phiên làm việc</h1>
    <p role="alert">{{ message }}</p>
    <p v-if="note" data-testid="held-note" class="muted">{{ note }}</p>
    <button class="btn-primary" :disabled="busy" @click="$emit('retry')">{{ busy ? 'Đang xác minh…' : 'Thử lại' }}</button>
  </main>
</template>
<script setup>
defineProps({ message: String, busy: Boolean, note: { type: String, default: "" } });
defineEmits(['retry']);
</script>
