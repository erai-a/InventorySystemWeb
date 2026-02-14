-- Run this script in MS Access (or via OleDb) to add an email column to Users table.
-- Note: Access SQL does not support IF NOT EXISTS. If the column already exists the ALTER will fail.

ALTER TABLE Users ADD COLUMN email TEXT(255);

-- If you prefer to create a full Users table, uncomment and adjust the following (careful: will fail if table exists):
-- CREATE TABLE Users (
--     user_id AUTOINCREMENT PRIMARY KEY,
--     full_name TEXT(255),
--     username TEXT(100),
--     [password] TEXT(255),
--     [role] TEXT(50),
--     email TEXT(255)
-- );
