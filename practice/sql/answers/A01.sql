-- A01. Doanh thu theo từng tháng năm 2025: tháng, số đơn, doanh thu. Sắp theo tháng.
-- Chạy trong psql: \i /answers/A01.sql

SELECT 
    DATE_TRUNC('month', o.created_at) as month,
    COUNT(o) as total_order,
    SUM(i.unit_price * i.quantity) as revenue
FROM orders o
JOIN order_items i ON o.id = i.order_id
WHERE created_at >= '2025-01-01'
    AND created_at < '2026-01-01'
GROUP BY DATE_TRUNC('month', o.created_at)
ORDER BY DATE_TRUNC('month', o.created_at);