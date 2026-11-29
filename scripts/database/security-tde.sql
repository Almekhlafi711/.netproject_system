/*
================================================================================
  تشفير قاعدة البيانات أثناء التخزين (Transparent Data Encryption - TDE)
================================================================================
  يشفّر ملفات القاعدة والسجلات والنسخ الاحتياطية على القرص (AES-256)، فمن يسرق ملف القاعدة أو
  نسخة احتياطية لا يستطيع قراءتها دون شهادة الخادم. التطبيق لا يتغير: التشفير وفك التشفير شفافان.

  ⚠ قبل التنفيذ:
    1) احفظ نسخة الشهادة ومفتاحها الخاص (الخطوة 3) خارج الخادم في مكان آمن. بدونها لا يمكن
       استعادة أي نسخة احتياطية مشفرة على خادم آخر، ولا استرجاعها إن فُقد الخادم.
    2) يُنفَّذ في الإنتاج بحساب مدير الخادم، وكلمات المرور من مخزن الأسرار عبر متغيرات sqlcmd:
       sqlcmd -S <server> -E -i security-tde.sql
              -v DatabaseName="SmartRep" MasterKeyPassword="..." CertBackupPassword="..." BackupDir="D:\SecureBackup"
  لا يُشغَّل على أجهزة التطوير.
================================================================================
*/
SET NOCOUNT ON;
USE master;

-- 1) المفتاح الرئيسي لقاعدة master (يحمي الشهادة)
IF NOT EXISTS (SELECT 1 FROM sys.symmetric_keys WHERE name = N'##MS_DatabaseMasterKey##')
    CREATE MASTER KEY ENCRYPTION BY PASSWORD = N'$(MasterKeyPassword)';

-- 2) شهادة الخادم التي تحمي مفتاح تشفير القاعدة
IF NOT EXISTS (SELECT 1 FROM sys.certificates WHERE name = N'SmartRepTdeCertificate')
    CREATE CERTIFICATE SmartRepTdeCertificate WITH SUBJECT = N'SmartRep TDE certificate';

-- 3) نسخة احتياطية من الشهادة ومفتاحها الخاص (إلزامية قبل تفعيل التشفير)
BACKUP CERTIFICATE SmartRepTdeCertificate
    TO FILE = N'$(BackupDir)\SmartRepTdeCertificate.cer'
    WITH PRIVATE KEY (
        FILE = N'$(BackupDir)\SmartRepTdeCertificate.pvk',
        ENCRYPTION BY PASSWORD = N'$(CertBackupPassword)');

-- 4) مفتاح تشفير القاعدة ثم تفعيل التشفير (يعمل في الخلفية دون إيقاف التطبيق)
USE [$(DatabaseName)];
IF NOT EXISTS (SELECT 1 FROM sys.dm_database_encryption_keys WHERE database_id = DB_ID())
    CREATE DATABASE ENCRYPTION KEY WITH ALGORITHM = AES_256 ENCRYPTION BY SERVER CERTIFICATE SmartRepTdeCertificate;

ALTER DATABASE [$(DatabaseName)] SET ENCRYPTION ON;

-- 5) متابعة التقدم: encryption_state = 3 يعني اكتمل التشفير
SELECT DB_NAME(database_id) AS database_name, encryption_state, percent_complete, key_algorithm, key_length
FROM sys.dm_database_encryption_keys
WHERE database_id = DB_ID();
