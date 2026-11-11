-- Buổi 34: dữ liệu thử cho so sánh Relational / NoSQL (chạy lại được nhiều lần)
-- Chạy: docker cp src/15_Databases/lab34/setup.sql tickethub-db:/tmp/setup.sql
--       docker exec tickethub-db psql -U postgres -d lab34 -f /tmp/setup.sql

create extension if not exists unaccent;

drop table if exists events;

create table events (
    id serial primary key,
    title text not null,
    city text not null,
    attrs jsonb not null default '{}'   -- thuộc tính riêng từng loại sự kiện, không cố định cột
);

-- 200.000 sự kiện, 3 "hình dạng" attrs khác nhau trong cùng một cột
insert into events (title, city, attrs)
select (array['Concert', 'Hội thảo', 'Lễ hội', 'Triển lãm', 'Workshop'])[1 + g % 5]
           || ' ' || (array['mùa đông', 'công nghệ', 'ẩm thực', 'nghệ thuật', 'âm nhạc', '.NET', 'khởi nghiệp'])[1 + g % 7]
           || ' #' || g,
       (array['Hà Nội', 'TP.HCM', 'Đà Nẵng', 'Huế', 'Cần Thơ'])[1 + g % 5],
       case g % 3
           when 0 then jsonb_build_object('genre', 'rock', 'ageLimit', 18)
           when 1 then jsonb_build_object('speakers', jsonb_build_array('An', 'Bình'), 'online', true)
           else jsonb_build_object('foodStalls', g % 50)
       end
from generate_series(1, 200000) g;

-- Vài sự kiện có từ hiếm để thử tìm kiếm
insert into events (title, city) values
    ('Đêm nhạc acoustic Trịnh Công Sơn', 'Hà Nội'),
    ('Acoustic dưới hiên nhà', 'Huế'),
    ('Workshop guitar acoustic', 'TP.HCM');

-- Index B-tree thường trên title
create index ix_events_title on events (title);

analyze events;

select count(*) as so_su_kien from events;
