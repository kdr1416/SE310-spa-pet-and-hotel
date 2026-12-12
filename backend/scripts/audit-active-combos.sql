-- Read-only pre-sale audit. IDs only; no customer or employee data.
SELECT c.id AS combo_id, part.dich_vu_id AS service_id,
       CASE WHEN part.combo_id IS NULL THEN 'EMPTY_COMPOSITION'
            WHEN service.id IS NULL THEN 'MISSING_SERVICE'
            ELSE 'INACTIVE_SERVICE' END AS reason
FROM combo AS c
LEFT JOIN chi_tiet_combo AS part ON part.combo_id = c.id
LEFT JOIN dich_vu AS service ON service.id = part.dich_vu_id
WHERE c.is_active
  AND (part.combo_id IS NULL OR service.id IS NULL OR NOT service.is_active)
ORDER BY c.id, part.dich_vu_id;
