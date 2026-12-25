-- Schema cửa hàng online dùng để luyện SQL.
-- Cố ý CHỈ có khóa chính + khóa ngoại, KHÔNG có index phụ: phần luyện hiệu năng sẽ tự thêm.

ALTER DATABASE shop SET timezone TO 'Asia/Ho_Chi_Minh';
SET timezone TO 'Asia/Ho_Chi_Minh';

CREATE TABLE categories (
    id int PRIMARY KEY,
    name text NOT NULL,
    parent_id int REFERENCES categories (id)
);

CREATE TABLE products (
    id int PRIMARY KEY,
    category_id int NOT NULL REFERENCES categories (id),
    name text NOT NULL,
    price numeric(12, 2) NOT NULL CHECK (price > 0),
    created_at timestamptz NOT NULL
);

CREATE TABLE customers (
    id int PRIMARY KEY,
    full_name text NOT NULL,
    email text NOT NULL UNIQUE,
    city text,
    referred_by int REFERENCES customers (id),
    created_at timestamptz NOT NULL
);

CREATE TABLE employees (
    id int PRIMARY KEY,
    full_name text NOT NULL,
    department text NOT NULL,
    manager_id int REFERENCES employees (id),
    salary numeric(12, 2) NOT NULL,
    hired_at date NOT NULL
);

CREATE TABLE orders (
    id bigint PRIMARY KEY,
    customer_id int NOT NULL REFERENCES customers (id),
    employee_id int REFERENCES employees (id),
    status text NOT NULL CHECK (status IN ('pending', 'paid', 'shipped', 'cancelled', 'refunded')),
    shipping_city text NOT NULL,
    created_at timestamptz NOT NULL
);

CREATE TABLE order_items (
    order_id bigint NOT NULL REFERENCES orders (id),
    product_id int NOT NULL REFERENCES products (id),
    quantity int NOT NULL CHECK (quantity > 0),
    unit_price numeric(12, 2) NOT NULL,
    PRIMARY KEY (order_id, product_id)
);

CREATE TABLE payments (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    order_id bigint NOT NULL REFERENCES orders (id),
    amount numeric(14, 2) NOT NULL,
    method text NOT NULL,
    paid_at timestamptz NOT NULL
);

CREATE TABLE logins (
    customer_id int NOT NULL REFERENCES customers (id),
    login_at timestamptz NOT NULL
);
