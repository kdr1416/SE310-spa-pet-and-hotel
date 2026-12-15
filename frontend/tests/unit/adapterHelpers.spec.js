import { describe, expect, it } from "vitest";
import { normalizeLookupPhone, normalizePhone } from "../../src/services/api/adapterHelpers";

describe("adapterHelpers phone normalization", () => {
  it("normalizeLookupPhone strips spaces, dashes, dots and converts +84/84 prefix to 0", () => {
    expect(normalizeLookupPhone("+84 901-234.567")).toBe("0901234567");
    expect(normalizeLookupPhone("84901234567")).toBe("0901234567");
    expect(normalizeLookupPhone("090.123.4567")).toBe("0901234567");
    expect(normalizeLookupPhone(" 0901 234 567 ")).toBe("0901234567");
  });

  it("normalizeLookupPhone throws validationError for invalid length or non-digits", () => {
    expect(() => normalizeLookupPhone("090123")).toThrow();
    expect(() => normalizeLookupPhone("+84 90123")).toThrow();
    expect(() => normalizeLookupPhone("abc")).toThrow();
  });

  it("keeps normalizePhone strict (rejects +84 and dots)", () => {
    expect(normalizePhone("0901-234 567")).toBe("0901234567");
    expect(() => normalizePhone("+84901234567")).toThrow();
    expect(() => normalizePhone("090.123.4567")).toThrow();
  });
});
