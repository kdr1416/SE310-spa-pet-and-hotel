import { beforeEach, expect, it, vi } from "vitest";

const http = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn() }));
vi.mock("../../src/services/api/httpClient", () => ({ default: http }));

import { emailOutboxService } from "../../src/services/api/emailOutboxService";

beforeEach(() => {
  http.get.mockReset().mockResolvedValue({ success: true });
  http.post.mockReset().mockResolvedValue({ success: true });
});

it("sends only the filters that have a value", async () => {
  await emailOutboxService.list({
    trangThai: "DEAD", loai: "", maDon: undefined, tuNgay: "2026-12-01", denNgay: null, page: 2, size: 20,
  });
  expect(http.get).toHaveBeenCalledWith("/admin/email-outbox", {
    params: { trangThai: "DEAD", tuNgay: "2026-12-01", page: 2, size: 20 },
  });
});

it("posts the retry with a generated request id written back to the payload", async () => {
  const payload = { id: 7 };
  await emailOutboxService.retry(payload);
  expect(http.post).toHaveBeenCalledWith("/admin/email-outbox/7/retry", { requestId: expect.any(String) });
  expect(payload.requestId).toBe(http.post.mock.calls[0][1].requestId);

  await emailOutboxService.retry(payload);
  expect(http.post.mock.calls[1][1].requestId).toBe(payload.requestId);
});

it("rejects an invalid id before calling the API", () => {
  expect(() => emailOutboxService.retry({ id: 0 })).toThrow(
    expect.objectContaining({ errorCode: "VALIDATION_FAILED", errors: [expect.objectContaining({ field: "id" })] }),
  );
  expect(http.post).not.toHaveBeenCalled();
});
