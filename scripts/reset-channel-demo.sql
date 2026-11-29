-- إعادة زرع بيانات قناة الموزعين والوكلاء التجريبية في قاعدة التطوير (SmartRep) — للتشغيل اليدوي بقرار المطوّر.
--
-- لماذا: الزرع الأول وزّع سلوك الشركاء بترتيب الرمز فأخذ الوكيل (A-0001) سلوك الموزع الأكبر، وكانت شروط الشركاء
-- غير واقعية (خصم تجاري 12% يتجاوز هامش الأصناف). صُحّحت البذرة في الكود، وهذا السكربت يزيل ما زُرع سابقاً
-- لقناة الشركاء فقط ثم يعيد الخادم زرعه وترحيل ربحيته تلقائياً عند التشغيل التالي.
--
-- النطاق: مستندات مخطط dist، وقيود الربحية التي قناتها ليست Direct، وتسلسلات أرقام مستندات القناة.
-- لا يمس فواتير المناديب ولا تحصيلاتهم ولا أي قيد للقناة المباشرة.
--
-- التشغيل (والخادم متوقف):
--   sqlcmd -S . -E -C -d SmartRep -f 65001 -i scripts/reset-channel-demo.sql
-- ثم شغّل الخادم كالمعتاد.

SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRAN;

DELETE FROM profit.ProfitEntries WHERE Channel <> 'Direct';
DELETE FROM profit.ProfitPostings
 WHERE Kind IN ('porder', 'preturn', 'promo', 'ship')
    OR (Kind = 'collect' AND SourceId IN (SELECT Id FROM dist.Receipts));
DELETE FROM profit.ProfitAlerts WHERE RepId IS NULL;

DELETE FROM dist.ReceiptAllocations;
DELETE FROM dist.Receipts;
DELETE FROM dist.ReturnLines;
DELETE FROM dist.Returns;
DELETE FROM dist.Shipments;
DELETE FROM dist.Campaigns;
DELETE FROM dist.OrderLines;
DELETE FROM dist.Orders;
DELETE FROM dist.OutboxMessages;
DELETE FROM gov.DocumentSequences WHERE DocumentType IN ('PO', 'SHP', 'PRC', 'PRT', 'PRM');

-- شروط الشركاء المصححة (مطابقة لـ CustomersSeeder)
UPDATE crm.Partners SET TradeDiscountPercent = 7, CreditLimit = 150000000 WHERE Code = 'D-0001';
UPDATE crm.Partners SET TradeDiscountPercent = 5, CreditLimit = 40000000 WHERE Code = 'D-0002';
UPDATE crm.Partners SET TradeDiscountPercent = 5, CreditLimit = 8000000 WHERE Code = 'A-0001';
DELETE t FROM crm.PartnerIncentiveTiers t JOIN crm.Partners p ON p.Id = t.PartnerId WHERE p.Code IN ('D-0001', 'D-0002', 'A-0001');
INSERT INTO crm.PartnerIncentiveTiers (Id, PartnerId, MinQuantity, BonusPercent)
SELECT NEWID(), p.Id, v.MinQ, v.Bonus
  FROM crm.Partners p
  JOIN (VALUES ('D-0001', 2000, 0.5), ('D-0001', 5000, 1.0), ('D-0001', 8000, 1.5),
               ('D-0002', 1500, 0.5), ('D-0002', 3000, 1.0),
               ('A-0001', 1000, 1.0)) v(Code, MinQ, Bonus) ON v.Code = p.Code;

COMMIT;
