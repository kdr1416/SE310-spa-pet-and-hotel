<template>
  <MockScheduleWorkspace v-if="IS_MOCK_ENABLED" :admin="admin" v-bind="$attrs" />
  <LiveScheduleWorkspace v-else :admin="admin" v-bind="$attrs" />
</template>
<script setup>
import { IS_MOCK_ENABLED } from "@/services/api/httpClient";
import MockScheduleWorkspace from "./MockScheduleWorkspace.vue";
import LiveScheduleWorkspace from "./LiveScheduleWorkspace.vue";

defineProps({ admin: Boolean });
</script>
