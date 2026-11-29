-- إعادة بناء الأهداف التجريبية للشهر الماضي والجاري في قاعدة التطوير (SmartRep) — للتشغيل اليدوي بقرار المطوّر.
--
-- لماذا: الزرع يبني هدف كل شهر من مبيعات الشهر السابق له (بسياسة الهامش). في قاعدة تطوير زُرعت أهدافها قبل أن يُستكمل
-- تاريخ المبيعات حتى اليوم (وضع اللحاق)، بُني الهدف على شهر ناقص فصار أصغر من حجم البيع الحقيقي، وظهر الإنجاز فوق 200%.
-- في قاعدة جديدة لا يحدث هذا: تاريخ المبيعات يُزرع أولاً ثم الأهداف.
--
-- النطاق: أهداف الشهر الماضي والجاري التي زرعها الخادم فقط (CreatedBy فارغ) وسطورها، وفي شهر كل أهدافه مزروعة؛
-- شهر فيه هدف وضعه مستخدم من الشاشة لا يُمس. لا يمس المبيعات ولا الربحية؛ تقرير سلامة الأهداف يقرأ الأهداف الجديدة مباشرة.
--
-- التشغيل (والخادم متوقف):
--   sqlcmd -S . -E -C -d SmartRep -f 65001 -i scripts/rebase-demo-targets.sql
-- ثم شغّل الخادم: يعيد زرع الشهرين من مبيعات مكتملة (ويترك آخر هدف للشهر الجاري مسودة كالمعتاد).

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @today date = CAST(DATEADD(HOUR, 3, SYSUTCDATETIME()) AS date);
DECLARE @current date = DATEFROMPARTS(YEAR(@today), MONTH(@today), 1);
DECLARE @months TABLE (Month date PRIMARY KEY);
INSERT INTO @months (Month)
SELECT m.Month FROM (VALUES (DATEADD(MONTH, -1, @current)), (@current)) AS m(Month)
 WHERE NOT EXISTS (SELECT 1 FROM planning.SalesTargets u WHERE u.Month = m.Month AND u.CreatedBy IS NOT NULL);

BEGIN TRAN;

DELETE l FROM planning.TargetLines l
  JOIN planning.SalesTargets t ON t.Id = l.SalesTargetId
 WHERE t.Month IN (SELECT Month FROM @months);

DELETE FROM planning.SalesTargets WHERE Month IN (SELECT Month FROM @months);

COMMIT;

SELECT CONVERT(char(7), Month, 126) AS RebasedMonth FROM @months;
