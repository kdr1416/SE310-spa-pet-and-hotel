import { IS_MOCK_ENABLED } from "./httpClient";
import { mockCall } from "../mock/mockRepository";
import { callPhase2Operation, supportsPhase2Action } from "./phase2Adapter";
import {
  callSprint1Operation,
  isSprint1Mutation,
  supportsSprint1Action,
} from "./sprint1Adapter";
import {
  callSprint2Operation,
  isSprint2Mutation,
  supportsSprint2Action,
} from "./sprint2Adapter";

function notifyWorkspaceUpdated() {
  if (typeof window === "undefined") return;
  window.dispatchEvent(new Event("petspa-workspace-updated"));
  try {
    localStorage.setItem("petspa_workspace_update", `${Date.now()}:${Math.random()}`);
  } catch {
    // Storage may be disabled.
  }
}

export async function callOperation(action, payload = {}, isPublic = false) {
  if (!IS_MOCK_ENABLED && supportsPhase2Action(action)) {
    return callPhase2Operation(action, payload);
  }
  if (!IS_MOCK_ENABLED && supportsSprint2Action(action)) {
    const result = await callSprint2Operation(action, payload);
    if (!isPublic && result?.success === true && isSprint2Mutation(action)) {
      notifyWorkspaceUpdated();
    }
    return result;
  }
  if (!IS_MOCK_ENABLED && supportsSprint1Action(action)) {
    const result = await callSprint1Operation(action, payload);
    if (!isPublic && result.success === true && isSprint1Mutation(action)) {
      notifyWorkspaceUpdated();
    }
    return result;
  }

  // Never pass live data to the demo repository, even for newly added actions.
  if (!IS_MOCK_ENABLED) {
    throw {
      success: false,
      data: null,
      message: "Thao tác này chưa hỗ trợ dữ liệu từ Backend.",
      errorCode: "HYBRID_ENTITY_UNSUPPORTED",
      errors: [],
    };
  }

  let actor = null;
  if (!isPublic) {
    try {
      actor = JSON.parse(
        sessionStorage.getItem("petspa_mock_session") || "null",
      )?.id;
    } catch {
      actor = null;
    }
    if (!actor) throw new Error("Vui lòng đăng nhập lại.");
  }
  const data = await mockCall(action, payload, actor);
  if (!isPublic && !action.startsWith("get") && !supportsPhase2Action(action)) {
    notifyWorkspaceUpdated();
  }
  return { success: true, data, message: "Đã lưu dữ liệu mock.", errors: [] };
}

export const service = (actions, publicActions = []) =>
  Object.fromEntries(
    actions.map((action) => [
      action,
      (payload) =>
        callOperation(action, payload, publicActions.includes(action)),
    ]),
  );
