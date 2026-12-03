-- 本地显示名：作者没给名字（或名字不可读）时，允许用户自己起一个。
-- 与 display_name（从模组文件读到的作者原名）分开存，扫描不会覆盖；清空即回到自动取名。
ALTER TABLE mod ADD COLUMN user_display_name TEXT;
