<template>
  <a
    href="#main-content"
    class="sr-only z-50 rounded-lg bg-white p-3 focus:not-sr-only focus:fixed focus:left-3 focus:top-3"
    >Đến nội dung chính</a
  >
  <SessionUnavailableNotice v-if="protectedPending && auth.sessionStatus === 'unavailable'" :message="auth.sessionError" :busy="refreshing" :note="heldCount ? 'Thao tác đang chờ được giữ tạm trong bộ nhớ của tab này, không lưu vào máy và không tự gửi lại. Sau khi xác minh lại đúng phiên, bạn tự quyết định gửi lại.' : ''" @retry="refreshSession" />
  <main v-else-if="protectedPending" id="main-content" class="panel m-8" role="status">Đang xác minh phiên làm việc…</main>
  <RouterView v-else />
</template>
<script setup>
import { computed, ref, watch, onMounted, onBeforeUnmount } from "vue";
import { dropAllHeld, heldCount } from "@/composables/heldCommands";
import SessionUnavailableNotice from "@/components/shared/SessionUnavailableNotice.vue";
import { useRouter } from "vue-router";
import { useAuthStore } from "@/stores/auth";
import { useWorkspaceStore } from "@/stores/workspace";
import { IS_MOCK_ENABLED } from "@/services/api/httpClient";
const auth = useAuthStore(), workspace = useWorkspaceStore(), router = useRouter();
let sessionTimer;
const refreshing = ref(false);
// A command held while the session was unverifiable only survives on the page it came from.
watch(() => router.currentRoute?.value.path, () => dropAllHeld());
const snapshotKey = () => `${auth.sessionStatus}|${JSON.stringify(auth.user)}`;
const protectedPending = computed(() => !IS_MOCK_ENABLED && router.currentRoute?.value.meta.requiresAuth && auth.sessionStatus !== "ready");
async function refreshSession() {
  if (IS_MOCK_ENABLED || !auth.token) return;
  refreshing.value = true;
  const before = snapshotKey();
  try {
    await auth.refreshCurrentUser();
    // Re-run route guards only when the verified identity/capabilities changed (or were unverified),
    // so focus refreshes do not reset scroll position for an unchanged session.
    if (auth.sessionStatus === "ready" && snapshotKey() !== before)
      await router.replace({ path: router.currentRoute.value.path, query: router.currentRoute.value.query, hash: router.currentRoute.value.hash, force: true, replace: true });
    else if (!auth.token) await router.replace("/login");
  } catch { /* Store supplies the retry state. */ }
  finally { refreshing.value = false; }
}
function visible() { if (document.visibilityState === "visible") refreshSession(); }
function clearLocalSession() {
  workspace.resetPrivate();
  // Do not call logout here: another tab may already have written its new shared session.
  auth.invalidateCurrentSession();
}
function sessionChanged(event) {
  if (IS_MOCK_ENABLED || ![null, "petspa_auth_token", "petspa_auth_user"].includes(event.key)) return;
  clearLocalSession(); clearTimeout(sessionTimer);
  sessionTimer = setTimeout(async () => {
    await auth.initAuth();
    if (auth.sessionStatus === "unavailable") return;
    const home = !auth.isAuthenticated ? "/login" : auth.isAdmin ? "/admin/overview"
      : auth.can("BOOKING_READ") ? "/staff/overview" : auth.can("CARE_UPDATE") ? "/staff/care-tasks" : "/staff/settings";
    await router.replace(home);
    window.dispatchEvent(new Event("petspa-workspace-updated"));
  }, 0);
}
function unauthorized() { clearTimeout(sessionTimer); clearLocalSession(); router.replace("/login"); }
onMounted(() => { window.addEventListener("storage", sessionChanged); window.addEventListener("auth:unauthorized", unauthorized); window.addEventListener("auth:forbidden", refreshSession); window.addEventListener("focus", refreshSession); document.addEventListener("visibilitychange", visible); });
onBeforeUnmount(() => { clearTimeout(sessionTimer); window.removeEventListener("storage", sessionChanged); window.removeEventListener("auth:unauthorized", unauthorized); window.removeEventListener("auth:forbidden", refreshSession); window.removeEventListener("focus", refreshSession); document.removeEventListener("visibilitychange", visible); });
</script>
