/*
================================================================================
  أمن قاعدة بيانات SmartRep: أدوار بأقل الصلاحيات (Principle of Least Privilege)
================================================================================
  الفكرة: لا يتصل التطبيق بالقاعدة بحساب مدير. كل جهة تأخذ ما تحتاجه فقط:

    smartrep_app        حساب التطبيق وقت التشغيل: قراءة وكتابة بيانات الوحدات فقط،
                        بلا أي صلاحية على البنية (لا CREATE/ALTER/DROP)، ولا تعديل أو حذف
                        لسجل التدقيق ونسخ الأرشيف.
    smartrep_migrator   حساب النشر: يطبّق الـ Migrations ومزامنة الأوصاف والزرع الأولي.
                        يُستخدم عند النشر فقط، ولا يُضبط في إعدادات التطبيق الدائمة.
    smartrep_reporting  حساب التقارير وأدوات BI: قراءة فقط، دون أسرار الدخول، وبيانات
                        الاتصال الشخصية تظهر مقنّعة (Dynamic Data Masking).

  آمن للتكرار: يُنفَّذ بعد كل نشر دون أن يكرر شيئاً.
  التنفيذ: sqlcmd -S <server> -d SmartRep -E -i security-least-privilege.sql
  ثم ربط الحسابات بالأدوار (القسم 6) بكلمات مرور من مخزن الأسرار، لا من هذا الملف.

  ملاحظة للإنتاج: مع هذه الأدوار يُضبط Seed:MigrateOnStartup=false في التطبيق، وتُطبَّق
  الـ Migrations بحساب smartrep_migrator ضمن خطوة النشر.
================================================================================
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

-- ---------------------------------------------------------------------------
-- 1) الأدوار
-- ---------------------------------------------------------------------------
IF DATABASE_PRINCIPAL_ID(N'smartrep_app') IS NULL CREATE ROLE smartrep_app;
IF DATABASE_PRINCIPAL_ID(N'smartrep_migrator') IS NULL CREATE ROLE smartrep_migrator;
IF DATABASE_PRINCIPAL_ID(N'smartrep_reporting') IS NULL CREATE ROLE smartrep_reporting;

-- ---------------------------------------------------------------------------
-- 2) التطبيق والتقارير: الصلاحيات على مستوى schema كل وحدة
--    (منح على الـ schema لا على كل جدول، فالجداول الجديدة في الـ Migrations القادمة مشمولة تلقائياً)
-- ---------------------------------------------------------------------------
DECLARE @modules TABLE (name sysname PRIMARY KEY);
INSERT INTO @modules (name) VALUES
    (N'org'), (N'identity'), (N'gov'), (N'notify'), (N'catalog'), (N'crm'), (N'planning'),
    (N'field'), (N'inv'), (N'sales'), (N'dist'), (N'profit'), (N'erp');

DECLARE @schema sysname, @sql nvarchar(max);
DECLARE schema_cursor CURSOR LOCAL FAST_FORWARD FOR
    SELECT m.name FROM @modules m WHERE SCHEMA_ID(m.name) IS NOT NULL;
OPEN schema_cursor;
FETCH NEXT FROM schema_cursor INTO @schema;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'GRANT SELECT, INSERT, UPDATE, DELETE, EXECUTE ON SCHEMA::' + QUOTENAME(@schema) + N' TO smartrep_app;';
    EXEC sys.sp_executesql @sql;
    SET @sql = N'GRANT SELECT ON SCHEMA::' + QUOTENAME(@schema) + N' TO smartrep_reporting;';
    EXEC sys.sp_executesql @sql;
    FETCH NEXT FROM schema_cursor INTO @schema;
END
CLOSE schema_cursor;
DEALLOCATE schema_cursor;

-- مهام الخلفية (Hangfire): التطبيق يقرأ ويكتب طوابيرها فقط، والجداول يُنشئها حساب النشر
IF SCHEMA_ID(N'hangfire') IS NOT NULL
    GRANT SELECT, INSERT, UPDATE, DELETE, EXECUTE ON SCHEMA::hangfire TO smartrep_app;

-- ---------------------------------------------------------------------------
-- 3) سجل التدقيق ونسخ الأرشيف وحركات المخزون: إضافة فقط
--    الجدولان الأولان من نوع Ledger للإضافة فقط أصلاً، وحركات المخزون يحميها مشغّل (F5.3)؛ كلها تمنع التعديل
--    والحذف حتى على المدير، وهذا المنع الصريح طبقة ثانية توضّح القصد لمن يراجع الصلاحيات.
-- ---------------------------------------------------------------------------
IF OBJECT_ID(N'gov.AuditLogs') IS NOT NULL DENY UPDATE, DELETE ON OBJECT::gov.AuditLogs TO smartrep_app;
IF OBJECT_ID(N'gov.ArchiveVersions') IS NOT NULL DENY UPDATE, DELETE ON OBJECT::gov.ArchiveVersions TO smartrep_app;
IF OBJECT_ID(N'inv.Movements') IS NOT NULL DENY UPDATE, DELETE ON OBJECT::inv.Movements TO smartrep_app;

-- ---------------------------------------------------------------------------
-- 4) التقارير: لا وصول لأسرار الدخول إطلاقاً
-- ---------------------------------------------------------------------------
IF OBJECT_ID(N'identity.RefreshTokens') IS NOT NULL DENY SELECT ON OBJECT::[identity].RefreshTokens TO smartrep_reporting;
IF OBJECT_ID(N'identity.UserTokens') IS NOT NULL DENY SELECT ON OBJECT::[identity].UserTokens TO smartrep_reporting;
IF OBJECT_ID(N'gov.IdempotentRequests') IS NOT NULL DENY SELECT ON OBJECT::gov.IdempotentRequests TO smartrep_reporting;
IF OBJECT_ID(N'identity.Users') IS NOT NULL
    DENY SELECT ON OBJECT::[identity].Users (PasswordHash, SecurityStamp, ConcurrencyStamp) TO smartrep_reporting;
IF OBJECT_ID(N'erp.ApiClients') IS NOT NULL
    DENY SELECT ON OBJECT::erp.ApiClients (SecretHash) TO smartrep_reporting;

-- ---------------------------------------------------------------------------
-- 5) إخفاء بيانات الاتصال الشخصية عن حساب التقارير (Dynamic Data Masking)
--    التطبيق وحساب النشر يريانها كاملة (UNMASK)، والتقارير ترى مثل: xxxx567
-- ---------------------------------------------------------------------------
DECLARE @masks TABLE (table_name nvarchar(256), column_name sysname, mask nvarchar(100));
INSERT INTO @masks VALUES
    (N'crm.Customers', N'Phone', N'partial(0,"xxxx",3)'),
    (N'crm.Customers', N'TaxNumber', N'partial(0,"xxxx",2)'),
    (N'crm.Customers', N'CommercialRegister', N'partial(0,"xxxx",2)'),
    (N'crm.Partners', N'Phone', N'partial(0,"xxxx",3)'),
    (N'crm.TargetCustomers', N'Phone', N'partial(0,"xxxx",3)'),
    (N'identity.Users', N'PhoneNumber', N'partial(0,"xxxx",3)'),
    (N'identity.Users', N'Email', N'email()'),
    (N'identity.Users', N'NormalizedEmail', N'email()');

DECLARE @table nvarchar(256), @column sysname, @mask nvarchar(100);
DECLARE mask_cursor CURSOR LOCAL FAST_FORWARD FOR SELECT table_name, column_name, mask FROM @masks;
OPEN mask_cursor;
FETCH NEXT FROM mask_cursor INTO @table, @column, @mask;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF COLUMNPROPERTY(OBJECT_ID(@table), @column, 'ColumnId') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM sys.masked_columns WHERE object_id = OBJECT_ID(@table) AND name = @column)
    BEGIN
        SET @sql = N'ALTER TABLE ' + QUOTENAME(PARSENAME(@table, 2)) + N'.' + QUOTENAME(PARSENAME(@table, 1))
                 + N' ALTER COLUMN ' + QUOTENAME(@column) + N' ADD MASKED WITH (FUNCTION = ''' + REPLACE(@mask, N'''', N'''''') + N''');';
        EXEC sys.sp_executesql @sql;
    END
    FETCH NEXT FROM mask_cursor INTO @table, @column, @mask;
END
CLOSE mask_cursor;
DEALLOCATE mask_cursor;

GRANT UNMASK TO smartrep_app;
GRANT UNMASK TO smartrep_migrator;

-- ---------------------------------------------------------------------------
-- 6) حساب النشر: تعديل البنية (Migrations) وأوصاف الجداول والزرع
-- ---------------------------------------------------------------------------
ALTER ROLE db_ddladmin ADD MEMBER smartrep_migrator;
ALTER ROLE db_datareader ADD MEMBER smartrep_migrator;
ALTER ROLE db_datawriter ADD MEMBER smartrep_migrator;
GRANT ENABLE LEDGER TO smartrep_migrator;       -- إنشاء جداول Ledger (التدقيق والأرشيف)
GRANT VIEW DEFINITION TO smartrep_migrator;     -- قراءة الأوصاف الحالية لمزامنتها

COMMIT TRANSACTION;

/*
-- ---------------------------------------------------------------------------
-- 7) ربط الحسابات بالأدوار (يُنفَّذ مرة لكل بيئة، وكلمات المرور من مخزن الأسرار عبر متغيرات sqlcmd)
-- ---------------------------------------------------------------------------
-- على مستوى الخادم (master):
CREATE LOGIN [smartrep_app_login]       WITH PASSWORD = N'$(AppPassword)',       CHECK_POLICY = ON;
CREATE LOGIN [smartrep_migrator_login]  WITH PASSWORD = N'$(MigratorPassword)',  CHECK_POLICY = ON;
CREATE LOGIN [smartrep_report_login]    WITH PASSWORD = N'$(ReportingPassword)', CHECK_POLICY = ON;

-- في قاعدة SmartRep:
CREATE USER [smartrep_app_user]      FOR LOGIN [smartrep_app_login];
CREATE USER [smartrep_migrator_user] FOR LOGIN [smartrep_migrator_login];
CREATE USER [smartrep_report_user]   FOR LOGIN [smartrep_report_login];
ALTER ROLE smartrep_app       ADD MEMBER [smartrep_app_user];
ALTER ROLE smartrep_migrator  ADD MEMBER [smartrep_migrator_user];
ALTER ROLE smartrep_reporting ADD MEMBER [smartrep_report_user];

-- سلسلة اتصال التطبيق في الإنتاج (اتصال مشفر وشهادة موثوقة، بلا TrustServerCertificate):
-- Server=<host>;Database=SmartRep;User Id=smartrep_app_login;Password=<من مخزن الأسرار>;Encrypt=True;
*/
