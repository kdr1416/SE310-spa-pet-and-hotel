<template>
  <div class="flex min-h-screen flex-col">
    <PublicNavbar />
    <main id="main-content" class="flex-1">
      <!-- Keeps one unfinished booking in memory for Back/Forward; it is never written to the browser. -->
      <RouterView v-slot="{ Component, route }">
        <KeepAlive include="CustomerBookingView" :max="1">
          <component :is="Component" :key="route.path === '/booking' ? route.fullPath : undefined" />
        </KeepAlive>
      </RouterView>
    </main>
    <PublicFooter />
  </div>
</template>
<script setup>
import PublicNavbar from "@/components/public/PublicNavbar.vue";
import PublicFooter from "@/components/public/PublicFooter.vue";
</script>
