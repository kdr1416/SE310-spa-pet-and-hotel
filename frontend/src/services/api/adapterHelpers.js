export function validationError(field, message, errorCode = "VALIDATION_FAILED") {
  return {
    success: false,
    data: null,
    message,
    errorCode,
    errors: [{ field, message }],
  };
}

export function ensureRequestId(payload) {
  payload.requestId = payload.requestId || crypto.randomUUID();
  return payload.requestId;
}

export function hasText(value) {
  return typeof value === "string" && Boolean(value.trim());
}

export function requirePositiveInt(value, field, message) {
  if (!Number.isInteger(value) || value <= 0) {
    throw validationError(field, message);
  }
  return value;
}

export function normalizePhone(phone) {
  const normalized = typeof phone === "string" ? phone.replace(/[\s-]/g, "") : "";
  if (!/^[0-9]{10}$/.test(normalized)) {
    throw validationError("soDienThoai", "Số điện thoại cần có 10 chữ số.");
  }
  return normalized;
}

export function normalizeLookupPhone(phone) {
  let normalized = typeof phone === "string" ? phone.replace(/[\s.-]/g, "") : "";
  if (normalized.startsWith("+84")) {
    normalized = `0${normalized.slice(3)}`;
  } else if (normalized.length === 11 && normalized.startsWith("84")) {
    normalized = `0${normalized.slice(2)}`;
  }
  if (!/^[0-9]{10}$/.test(normalized)) {
    throw validationError("soDienThoai", "Số điện thoại cần có 10 chữ số.");
  }
  return normalized;
}

export function buildMultipartFormData(dto, filesMap = new Map()) {
  const form = new FormData();
  form.append("payload", JSON.stringify(dto, (_key, value) => value ?? undefined));
  for (const [key, file] of filesMap) {
    if (file != null) form.append(key, file);
  }
  return form;
}
