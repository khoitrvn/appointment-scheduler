-- Demo queries: the seeded workshop, then what was booked (dealership local time).
-- Run: cat docs/demo.sql | docker compose exec -T postgres psql -U scheduler -d scheduler

-- 1. Which service types each bay supports (SupportedServiceTypes)
SELECT b.name AS service_bay, string_agg(st.code, ', ' ORDER BY st.code) AS supported_service_types
FROM service_bay b
JOIN service_bay_supported_type x ON x.service_bay_id = b.id
JOIN service_type st ON st.id = x.service_type_id
GROUP BY b.name ORDER BY b.name;

-- 2. Technician skills
SELECT t.name AS technician, string_agg(s.skill_code, ', ' ORDER BY s.skill_code) AS skills
FROM technician t
JOIN technician_skill s ON s.technician_id = t.id
GROUP BY t.name ORDER BY t.name;

-- 3. Service types: StandardDuration and RequiredSkills
SELECT st.code AS service_type, st.standard_duration, string_agg(r.skill_code, ', ' ORDER BY r.skill_code) AS required_skills
FROM service_type st
JOIN service_type_required_skill r ON r.service_type_id = st.id
GROUP BY st.code, st.standard_duration ORDER BY st.code;

-- 4. Appointments, with names instead of ids
SELECT to_char(a.service_start AT TIME ZONE d.timezone, 'Dy DD Mon HH24:MI') AS starts,
       to_char(a.service_end   AT TIME ZONE d.timezone, 'HH24:MI')          AS ends,
       st.code AS service_type, b.name AS service_bay, t.name AS technician, v.vin
FROM appointment a
JOIN dealership d    ON d.id  = a.dealership_id
JOIN service_type st ON st.id = a.service_type_id
JOIN service_bay b   ON b.id  = a.service_bay_id
JOIN technician t    ON t.id  = a.technician_id
JOIN vehicle v       ON v.id  = a.vehicle_id
ORDER BY a.service_start;
