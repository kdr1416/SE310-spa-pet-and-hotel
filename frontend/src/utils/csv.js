const FORMULA_PREFIX = /^[=+\-@\t\r]/;

/**
 * Định dạng một ô CSV an toàn:
 * - null / undefined -> ""
 * - Cột số (khai báo type === "number"): giữ nguyên số âm (-5, -0.05) không thêm tiền tố '
 * - Cột chuỗi: nếu bắt đầu bằng =, +, -, @, tab hoặc CR thì thêm tiền tố ' để chống CSV injection
 * - Nếu chứa dấu phẩy, ngoặc kép hoặc xuống dòng thì bọc trong "..." và escape " -> ""
 */
export function formatCsvCell(value, { type } = {}) {
  if (value === null || value === undefined) return "";

  const isNumericColumn = type === "number";
  let text = String(value);

  if (!isNumericColumn && FORMULA_PREFIX.test(text)) {
    text = `'${text}`;
  }

  if (/[",\r\n]/.test(text)) {
    text = `"${text.replace(/"/g, '""')}"`;
  }

  return text;
}

/**
 * Tạo nội dung CSV chuẩn UTF-8 BOM, ngăn cách dòng CRLF.
 * @param {Array<{ key: string, label: string, type?: 'string' | 'number', format?: (row: any) => any }>} columns
 * @param {Array<Record<string, any>>} rows
 * @returns {string}
 */
export function buildCsv(columns, rows) {
  const headerLine = columns.map((col) => formatCsvCell(col.label, { type: "string" })).join(",");
  const dataLines = (rows || []).map((row) =>
    columns
      .map((col) => {
        const raw = typeof col.format === "function" ? col.format(row) : row?.[col.key];
        return formatCsvCell(raw, { type: col.type });
      })
      .join(","),
  );

  return "\uFEFF" + [headerLine, ...dataLines].join("\r\n");
}

export function downloadCsv(filename, columns, rows) {
  const csvContent = buildCsv(columns, rows);
  const blob = new Blob([csvContent], { type: "text/csv;charset=utf-8;" });
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = filename;
  document.body.appendChild(link);
  link.click();
  document.body.removeChild(link);
  // Trì hoãn để trình duyệt kịp bắt đầu tải trước khi hủy URL
  setTimeout(() => URL.revokeObjectURL(url), 0);
}
