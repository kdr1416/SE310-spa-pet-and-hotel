import { service } from "./operationClient";
export const financeService = service([
  "getFinance",
  "updatePrice",
  "updateSurcharge",
  "listDeposits",
  "confirmDepositReceipt",
  "listRefunds",
  "createDepositRefund",
  "confirmRefund",
]);
