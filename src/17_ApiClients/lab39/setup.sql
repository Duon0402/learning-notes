-- Buổi 39: offset vs keyset pagination (chạy lại được nhiều lần)
-- Chạy: docker cp src/17_ApiClients/lab39/setup.sql tickethub-db:/tmp/setup39.sql
--       docker exec tickethub-db psql -U postgres -d lab39 -f /tmp/setup39.sql

drop table if exists events;

create table events (
    id uuid primary key default uuidv7(),
    title text not null,
    starts_at timestamptz not null
);

-- 200.000 sự kiện; nhiều sự kiện trùng giờ bắt đầu (mỗi giờ 20 sự kiện) để thấy cần cột phụ khi sắp xếp
insert into events (title, starts_at)
select 'Sự kiện #' || g,
       timestamptz '2027-01-01 00:00+00' + ((g / 20) * interval '1 hour')
from generate_series(1, 200000) g;

-- Index khớp đúng thứ tự sắp xếp (starts_at, id) — dùng cho cả hai kiểu phân trang
create index ix_events_starts_at_id on events (starts_at, id);

analyze events;

select count(*) as so_su_kien from events;
