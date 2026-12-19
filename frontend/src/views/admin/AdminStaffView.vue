<template>
  <MockAdminStaffView v-if="IS_MOCK_ENABLED" />
  <EmployeePermissionsPanel v-else />
</template>
<script setup>
import { IS_MOCK_ENABLED } from "@/services/api/httpClient";
import MockAdminStaffView from "@/views/admin/MockAdminStaffView.vue";
import EmployeePermissionsPanel from "@/components/admin/EmployeePermissionsPanel.vue";
</script>
