-- 排班系統：建立資料庫與帳號
-- 用 PostgreSQL 的超級使用者（postgres）在 psql 執行：
--   psql -U postgres -f docs/setup-db.sql
-- 執行時會詢問兩個帳號的密碼；密碼不會寫進任何檔案。

-- 畫面提示用英文，避免 Windows 主控台（Big5）顯示亂碼。
\prompt 'Password for schedule_app (read/write): ' app_password
\prompt 'Password for schedule_readonly (read-only): ' ro_password

CREATE ROLE schedule_app LOGIN PASSWORD :'app_password';
CREATE ROLE schedule_readonly LOGIN PASSWORD :'ro_password';

CREATE DATABASE schedule OWNER schedule_app ENCODING 'UTF8' TEMPLATE template0;

\connect schedule

-- 唯讀帳號：只能查詢，之後 schedule_app 建立的新表也自動開放查詢
GRANT CONNECT ON DATABASE schedule TO schedule_readonly;
GRANT USAGE ON SCHEMA public TO schedule_readonly;
GRANT SELECT ON ALL TABLES IN SCHEMA public TO schedule_readonly;
ALTER DEFAULT PRIVILEGES FOR ROLE schedule_app IN SCHEMA public GRANT SELECT ON TABLES TO schedule_readonly;

\echo 'Done: database schedule, roles schedule_app and schedule_readonly created.'
\echo 'Next: README step 3'
