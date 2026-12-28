import { ref } from "vue";
import { canAccess } from "@/utils/permissions";

// QA-W3-08: when session verification is only *temporarily* interrupted (network down, timeout, 5xx) the app hides
// the protected UI. Components under it unmount, but a logical command whose outcome is unknown must not be lost.
//
// Rules (security-relevant):
// - Memory only. Nothing here is ever written to localStorage/sessionStorage.
// - An entry is bound to the actor (maNhanVien) and the access token that created it and to the capability it needs.
// - An entry is NEVER replayed automatically; a new editor must claim it and the user retries explicitly.
// - Any logout, invalidation, token/actor change, lost capability or navigation drops it (and cancels in-flight results).
const entries = new Map();
export const heldCount = ref(0);

const sync = () => { heldCount.value = entries.size; };
function release(entry) { entry.command?.reset?.(); }

export function holdCommand(entry) {
  entries.get(entry.key)?.command !== entry.command && entries.get(entry.key) && release(entries.get(entry.key));
  entries.set(entry.key, entry); sync();
}
const matches = (entry, actor) => entry.actor.token === actor.token && entry.actor.id === actor.id;
// Entries of this actor/session, without taking them (used to reopen the owning dialog).
export function peekHeld(actor) { return [...entries.values()].filter((e) => matches(e, actor)); }
export function claimHeld(key, actor) {
  const entry = entries.get(key);
  if (!entry) return null;
  entries.delete(key); sync();
  if (matches(entry, actor)) return entry;
  release(entry); return null;
}
export function dropAllHeld() { for (const entry of entries.values()) release(entry); entries.clear(); sync(); }
// Called after auth/me verified the session: keep only entries of the very same session, actor and still-granted capability.
export function validateHeld(token, user) {
  for (const [key, entry] of entries) {
    if (entry.actor.token === token && entry.actor.id === user?.maNhanVien && canAccess(user, entry.capability)) continue;
    release(entry); entries.delete(key);
  }
  sync();
}
