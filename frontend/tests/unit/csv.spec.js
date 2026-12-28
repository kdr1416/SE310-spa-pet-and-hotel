import { describe, expect, it } from "vitest";
import { buildCsv, formatCsvCell } from "../../src/utils/csv";

describe("utils/csv (AC7.7)", () => {
  it("prefixes formula-like strings with apostrophe but preserves negative numbers", () => {
    expect(formatCsvCell("=SUM(A1)", { type: "string" })).toBe("'=SUM(A1)");
    expect(formatCsvCell("-abc", { type: "string" })).toBe("'-abc");
    expect(formatCsvCell("+84901234567", { type: "string" })).toBe("'+84901234567");
    expect(formatCsvCell("@x", { type: "string" })).toBe("'@x");

    expect(formatCsvCell(-5, { type: "number" })).toBe("-5");
    expect(formatCsvCell(-0.05, { type: "number" })).toBe("-0.05");
    expect(formatCsvCell("-5", { type: "number" })).toBe("-5");
    expect(formatCsvCell("-0.05", { type: "number" })).toBe("-0.05");
  });

  it("prefixes strings starting with tab or CR (R7.0) and still quotes when needed", () => {
    expect(formatCsvCell("\t=1+1", { type: "string" })).toBe("'\t=1+1");
    expect(formatCsvCell("\r=1", { type: "string" })).toBe('"\'\r=1"');
  });

  it("decides numeric columns by declared type, not by value typeof", () => {
    expect(formatCsvCell(-5)).toBe("'-5");
    expect(formatCsvCell(-5, { type: "number" })).toBe("-5");
  });

  it("handles null, commas, newlines, and double quotes", () => {
    expect(formatCsvCell(null)).toBe("");
    expect(formatCsvCell(undefined)).toBe("");
    expect(formatCsvCell("a,b")).toBe('"a,b"');
    expect(formatCsvCell("line1\nline2")).toBe('"line1\nline2"');
    expect(formatCsvCell('a"b')).toBe('"a""b"');
  });

  it("builds CSV with UTF-8 BOM, Vietnamese headers, and CRLF line endings", () => {
    const columns = [
      { key: "ky", label: "Kỳ báo cáo", type: "string" },
      { key: "doanhThu", label: "Doanh thu (VND)", type: "number" },
      { key: "ghiChu", label: "Ghi chú", type: "string" },
    ];
    const rows = [
      { ky: "2026-12-01", doanhThu: 1500000, ghiChu: "=1+1" },
      { ky: "2026-12-02", doanhThu: -5, ghiChu: null },
      { ky: "2026-12-03", doanhThu: -0.05, ghiChu: 'Có "phẩy", xuống\ndòng' },
    ];

    const csv = buildCsv(columns, rows);
    expect(csv.startsWith("\uFEFF")).toBe(true);

    const lines = csv.slice(1).split("\r\n");
    expect(lines).toEqual([
      "Kỳ báo cáo,Doanh thu (VND),Ghi chú",
      "2026-12-01,1500000,'=1+1",
      "2026-12-02,-5,",
      '2026-12-03,-0.05,"Có ""phẩy"", xuống\ndòng"',
    ]);
  });
});
