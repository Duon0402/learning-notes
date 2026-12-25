-- Dữ liệu giả, sinh cố định (setseed) để mọi lần dựng lại cho cùng kết quả.
-- Quy mô: 100k khách, 2k sản phẩm, 1M đơn, ~2,5M dòng order_items, ~276k lượt đăng nhập.
-- Có cài sẵn vài "bẫy" cho bài tập: khách chưa mua, sản phẩm chưa bán, email trùng khác hoa thường,
-- city NULL, employee_id NULL trong orders, giá đồng hạng trong cùng danh mục.

SET timezone TO 'Asia/Ho_Chi_Minh';
SELECT setseed(0.42);

-- Danh mục: 6 gốc, mỗi gốc 4 danh mục con (id 7..30). Sản phẩm chỉ nằm ở danh mục con.
INSERT INTO categories (id, name, parent_id)
SELECT g, (ARRAY['Điện thoại', 'Laptop', 'Phụ kiện', 'Sách', 'Thời trang', 'Gia dụng'])[g], NULL
FROM generate_series(1, 6) g;

INSERT INTO categories (id, name, parent_id)
SELECT 6 + g,
       (ARRAY['Điện thoại', 'Laptop', 'Phụ kiện', 'Sách', 'Thời trang', 'Gia dụng'])[(g - 1) / 4 + 1] || ' - nhóm ' || ((g - 1) % 4 + 1),
       (g - 1) / 4 + 1
FROM generate_series(1, 24) g;

-- Sản phẩm: giá làm tròn 10.000đ nên hay đồng hạng. Sản phẩm 1951..2000 không bao giờ được bán.
INSERT INTO products (id, category_id, name, price, created_at)
SELECT g,
       7 + (g % 24),
       'Sản phẩm ' || g,
       (round(random() * 1999) + 1) * 10000,
       timestamptz '2023-01-01' + random() * interval '1000 days'
FROM generate_series(1, 2000) g;

-- Khách hàng. 5% không có city. 20% được giới thiệu bởi một khách tạo trước.
INSERT INTO customers (id, full_name, email, city, referred_by, created_at)
SELECT g,
       (ARRAY['Nguyễn', 'Trần', 'Lê', 'Phạm', 'Hoàng', 'Vũ', 'Đặng', 'Bùi', 'Đỗ', 'Ngô'])[1 + floor(random() * 10)::int]
           || ' ' || (ARRAY['Văn', 'Thị', 'Minh', 'Quốc', 'Thu', 'Đức', 'Ngọc', 'Hữu'])[1 + floor(random() * 8)::int]
           || ' ' || (ARRAY['An', 'Bình', 'Chi', 'Dũng', 'Giang', 'Hà', 'Hùng', 'Lan', 'Long', 'Mai', 'Nam', 'Phương', 'Quân', 'Sơn', 'Trang', 'Tú'])[1 + floor(random() * 16)::int],
       'user' || g || '@mail.vn',
       CASE WHEN random() < 0.05 THEN NULL
            ELSE (ARRAY['Hà Nội', 'Hà Nội', 'Hồ Chí Minh', 'Hồ Chí Minh', 'Đà Nẵng', 'Hải Phòng', 'Cần Thơ', 'Huế', 'Nha Trang', 'Vinh'])[1 + floor(random() * 10)::int]
       END,
       NULL,
       timestamptz '2023-01-01' + (g / 100000.0) * interval '1080 days' + random() * interval '1 day'
FROM generate_series(1, 99700) g;

-- 300 khách đăng ký lại bằng email khác hoa thường (User12@Mail.VN ↔ user12@mail.vn).
INSERT INTO customers (id, full_name, email, city, referred_by, created_at)
SELECT 99700 + g, c.full_name, 'User' || c.id || '@Mail.VN', c.city, NULL,
       c.created_at + interval '30 days'
FROM generate_series(1, 300) g
JOIN customers c ON c.id = g * 300;

UPDATE customers c
SET referred_by = 1 + floor(random() * (c.id - 1))::int
WHERE c.id > 1000 AND c.id <= 99700 AND random() < 0.2;

-- Nhân viên: 1 CEO, 5 trưởng phòng, 54 nhân viên bán hàng.
INSERT INTO employees (id, full_name, department, manager_id, salary, hired_at)
VALUES (1, 'Phạm Quốc Bảo', 'Ban giám đốc', NULL, 90000000, '2020-01-02');

INSERT INTO employees (id, full_name, department, manager_id, salary, hired_at)
SELECT 1 + g,
       'Trưởng phòng ' || g,
       (ARRAY['Bán hàng miền Bắc', 'Bán hàng miền Nam', 'Bán hàng miền Trung', 'Bán hàng online', 'Khách hàng doanh nghiệp'])[g],
       1,
       40000000 + g * 1000000,
       date '2020-03-01' + g * 30
FROM generate_series(1, 5) g;

INSERT INTO employees (id, full_name, department, manager_id, salary, hired_at)
SELECT 6 + g,
       'Nhân viên ' || g,
       (ARRAY['Bán hàng miền Bắc', 'Bán hàng miền Nam', 'Bán hàng miền Trung', 'Bán hàng online', 'Khách hàng doanh nghiệp'])[(g - 1) % 5 + 1],
       2 + (g - 1) % 5,
       (round(random() * 15) + 12) * 1000000,
       date '2021-01-01' + floor(random() * 1500)::int
FROM generate_series(1, 54) g;

-- Đơn hàng: khách lệch (khách id nhỏ mua nhiều), khách 95001..100000 không mua. 30% đơn không có nhân viên.
WITH s AS MATERIALIZED (
    SELECT g, 1 + floor(power(random(), 2) * 95000)::int AS cid, random() AS r_emp, random() AS r_status, random() AS r_time
    FROM generate_series(1, 1000000) g
)
INSERT INTO orders (id, customer_id, employee_id, status, shipping_city, created_at)
SELECT s.g,
       c.id,
       CASE WHEN s.r_emp < 0.3 THEN NULL ELSE 7 + floor(s.r_emp * 1000)::int % 54 END,
       (ARRAY['pending', 'paid', 'shipped', 'shipped', 'shipped', 'shipped', 'cancelled', 'refunded'])[1 + floor(s.r_status * 8)::int],
       coalesce(c.city, 'Hà Nội'),
       c.created_at + s.r_time * (timestamptz '2026-01-01' - c.created_at)
FROM s
JOIN customers c ON c.id = s.cid;

-- Dòng đơn: 1–4 sản phẩm khác nhau mỗi đơn, chỉ trong sản phẩm 1..1950.
WITH o AS MATERIALIZED (
    SELECT id, 1 + floor(random() * 4)::int AS n, floor(random() * 1950)::int AS p0
    FROM orders
)
INSERT INTO order_items (order_id, product_id, quantity, unit_price)
SELECT o.id, p.id, 1 + floor(random() * 3)::int, p.price
FROM o
CROSS JOIN LATERAL generate_series(0, o.n - 1) k
JOIN products p ON p.id = (o.p0 + k * 37) % 1950 + 1;

-- Thanh toán: mỗi đơn paid / shipped / refunded có đúng một lần thanh toán bằng tổng tiền đơn.
INSERT INTO payments (order_id, amount, method, paid_at)
SELECT o.id,
       t.total,
       (ARRAY['card', 'bank_transfer', 'cod', 'ewallet'])[1 + floor(random() * 4)::int],
       o.created_at + random() * interval '2 days'
FROM orders o
JOIN (SELECT order_id, sum(quantity * unit_price) AS total FROM order_items GROUP BY order_id) t ON t.order_id = o.id
WHERE o.status IN ('paid', 'shipped', 'refunded');

-- Đăng nhập: 5.000 khách đầu, quý 4/2025, mỗi ngày 60% có đăng nhập; 10% ngày đăng nhập thêm lần nữa.
INSERT INTO logins (customer_id, login_at)
SELECT c.id, d + random() * interval '20 hours'
FROM customers c
CROSS JOIN LATERAL generate_series(timestamp '2025-10-01', timestamp '2025-12-31', interval '1 day') d
WHERE c.id <= 5000 AND random() < 0.6;

INSERT INTO logins (customer_id, login_at)
SELECT customer_id, login_at + interval '2 hours'
FROM logins
WHERE random() < 0.1;

ANALYZE;
