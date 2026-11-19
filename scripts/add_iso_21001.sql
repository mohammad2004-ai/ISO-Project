INSERT INTO iso_standards (id, code, title_ar, title_en, version_year, is_active)
VALUES ('88888888-9999-9999-9999-999999999999', 'ISO_21001_2025', 'نظام إدارة المؤسسات التعليمية (ISO 21001:2025)', 'Educational Organizations Management Systems (ISO 21001:2025)', 2025, TRUE)
ON CONFLICT (code) DO NOTHING;

