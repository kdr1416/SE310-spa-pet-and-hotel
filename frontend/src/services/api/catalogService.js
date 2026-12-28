import { service } from "./operationClient";
export const catalogService = service(
  ["catalog", "getBookingOptions", "getStayAvailability", "getFurConditions"],
  ["catalog", "getBookingOptions", "getStayAvailability"],
);
