using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SmartRep.Sales.Domain.Invoices;
using SmartRep.Sales.Domain.Pricing;
using SmartRep.Sales.Domain.Receipts;
using SmartRep.Sales.Domain.Returns;
using SmartRep.Sales.Infrastructure.Persistence;

namespace SmartRep.Sales.Infrastructure;

public sealed record DemoSalesCustomer(Guid Id, string Code, string Name, Guid BranchId, Guid? PriceListId, decimal CreditLimit, int PaymentTermDays);

/// <summary>مندوب في البيانات التجريبية. DiscountHabit: متوسط الخصم اليدوي الذي يمنحه (مندوب «كريم» يبيع كثيراً بهامش أقل).</summary>
public sealed record DemoSalesRep(Guid Id, string Name, Guid? TeamId, IReadOnlyList<DemoSalesCustomer> Customers, decimal DiscountHabit, int DailyInvoices);

/// <summary>
/// تاريخ مبيعات تجريبي لـ 95 يوماً (فواتير منقولة من «النظام السابق» كأرصدة افتتاحية للذمم، بلا أثر مخزني):
/// عملاء منتظمون في السداد، وآخرون متأخرون، وقلة متعثرة، فتظهر أعمار الديون واللوحات بشكل واقعي.
/// العمليات الحية بعد ذلك تمر بكل قواعد النظام (المخزون والائتمان والاعتماد).
/// استكمال: إن كان التاريخ المزروع ينتهي قبل أمس (بيئة تطوير قديمة) تُضاف الأيام الناقصة حتى أمس بالسلوك نفسه والترقيم
/// متصلاً، وتُسدَّد الديون السابقة في مواعيدها حسب سلوك عملائها — إضافةً فقط، بلا حذف ولا تعديل لما سبق.
/// </summary>
public sealed class SalesSeeder(SalesDbContext db)
{
    // 95 يوماً: يغطي دائماً الشهر قبل السابق كاملاً، وهو أساس أهداف الشهر السابق (كشف التحايل بحكم نهائي)
    private const int HistoryDays = 95;

    public async Task SeedDemoAsync(
        Guid companyId,
        string branchCode,
        IReadOnlyList<DemoSalesRep> reps,
        IReadOnlyDictionary<Guid, IReadOnlyList<PriceInfo>> pricesByList,
        Guid defaultListId,
        IReadOnlyList<QuantityRule> rules,
        DateOnly today,
        CancellationToken cancellationToken)
    {
        var last = await db.Invoices.IgnoreQueryFilters().Where(i => i.CompanyId == companyId).MaxAsync(i => (DateOnly?)i.InvoiceDate, cancellationToken);
        if (last is { } l && l >= today.AddDays(-1))
        {
            return;
        }

        var catchUp = last is not null;
        var from = last?.AddDays(1) ?? today.AddDays(-HistoryDays);
        var random = new Random(catchUp ? last!.Value.DayNumber : 2026);
        var plans = new List<(DateOnly Date, int Minute, DemoSalesRep Rep, DemoSalesCustomer Customer, PaymentType Pay, IReadOnlyList<PricedLine> Lines)>();
        // ذمة تقريبية أثناء التوليد: الفواتير الآجلة الحديثة (الأقدم يُفترض سدادها) حتى لا يتجاوز العميل حده
        var recentCredit = new Dictionary<Guid, List<(DateOnly Date, decimal Amount)>>();

        // الاستكمال: الديون القائمة من التاريخ السابق (متتبَّعة لتُسدَّد)، والترقيم يكمل من آخر رقم رسمي
        var open = catchUp
            ? await db.Invoices.IgnoreQueryFilters().Where(i => i.CompanyId == companyId && i.Status == InvoiceStatus.Posted && i.Balance > 0).ToListAsync(cancellationToken)
            : [];
        foreach (var o in open.Where(o => o.PaymentType == PaymentType.Credit))
        {
            (recentCredit.TryGetValue(o.CustomerId, out var list) ? list : recentCredit[o.CustomerId] = []).Add((o.InvoiceDate, o.Balance));
        }

        var start = catchUp ? await LastNumbersAsync(branchCode, today.Year, cancellationToken) : new Dictionary<string, int>();

        for (var date = from; date < today; date = date.AddDays(1))
        {
            if (date.DayOfWeek == DayOfWeek.Friday)
            {
                continue;
            }

            foreach (var rep in reps.Where(r => r.Customers.Count > 0))
            {
                var visits = rep.Customers.OrderBy(_ => random.Next()).Take(Math.Min(rep.Customers.Count, rep.DailyInvoices + random.Next(-1, 2)));
                var minute = 8 * 60 + random.Next(0, 60);
                foreach (var customer in visits)
                {
                    minute += 35 + random.Next(0, 50);
                    var prices = pricesByList.GetValueOrDefault(customer.PriceListId ?? defaultListId) ?? pricesByList[defaultListId];
                    var big = customer.CreditLimit >= 1_000_000;
                    var lines = prices.OrderBy(_ => random.Next()).Take(2 + random.Next(0, big ? 6 : 4))
                        .Select(p =>
                        {
                            var qty = big ? 6 + random.Next(0, 22) : 1 + random.Next(0, 8);
                            var manual = Math.Round((decimal)random.NextDouble() * rep.DiscountHabit * 2, 0) / 2;
                            var line = PricingEngine.Price(p, qty, manual, rules);
                            return line.BelowMinPrice ? PricingEngine.Price(p, qty, 0, rules) : line;
                        })
                        .ToList();

                    var total = lines.Sum(l => l.LineTotal);
                    var history = recentCredit.TryGetValue(customer.Id, out var h) ? h : recentCredit[customer.Id] = [];
                    history.RemoveAll(x => x.Date < date.AddDays(-(customer.PaymentTermDays + 20)));
                    var credit = customer.PaymentTermDays > 0 && random.NextDouble() > 0.4 && history.Sum(x => x.Amount) + total <= customer.CreditLimit;
                    if (credit)
                    {
                        history.Add((date, total));
                    }

                    plans.Add((date, minute, rep, customer, credit ? PaymentType.Credit : PaymentType.Cash, lines));
                }
            }
        }

        // ترقيم رسمي متسلسل حسب التاريخ والوقت، كما لو صدرت الفواتير فعلاً في حينها
        var invoices = new List<(Invoice Invoice, DemoSalesRep Rep, DemoSalesCustomer Customer)>();
        var invoiceSeq = start.GetValueOrDefault("INV");
        foreach (var plan in plans.OrderBy(p => p.Date).ThenBy(p => p.Minute))
        {
            invoiceSeq++;
            var postedAt = plan.Date.ToDateTime(TimeOnly.MinValue).AddMinutes(plan.Minute).AddHours(-3);
            var invoice = Invoice.Migrated(
                Number("INV", branchCode, plan.Date.Year, invoiceSeq), Snapshot(companyId, plan.Customer), Seller(plan.Rep), plan.Pay, plan.Lines, plan.Date,
                DateTime.SpecifyKind(postedAt, DateTimeKind.Utc));
            invoices.Add((invoice, plan.Rep, plan.Customer));
        }

        // السداد: النقدي فوري، والآجل حسب سلوك العميل (منتظم، متأخر، متعثر). في الاستكمال تدخل معها الديون السابقة القائمة،
        // ولا يُسدَّد منها شيء قبل بداية الأيام المضافة (ما قبلها تاريخ مكتمل لا يُعدَّل)
        var payments = new List<(DateOnly Date, DemoSalesCustomer Customer, DemoSalesRep Rep, Invoice Invoice, decimal Amount, bool Automatic)>();
        var owners = reps.SelectMany(r => r.Customers.Select(c => (Rep: r, Customer: c))).ToDictionary(x => x.Customer.Id);
        var pending = invoices.Concat(open.Where(o => o.PaymentType == PaymentType.Credit && owners.ContainsKey(o.CustomerId)).Select(o => (Invoice: o, owners[o.CustomerId].Rep, owners[o.CustomerId].Customer)));
        foreach (var (invoice, rep, customer) in pending)
        {
            if (invoice.PaymentType == PaymentType.Cash)
            {
                payments.Add((invoice.InvoiceDate, customer, rep, invoice, invoice.Total, true));
                continue;
            }

            var index = reps.SelectMany(r => r.Customers).ToList().FindIndex(c => c.Id == customer.Id);
            var behaviour = index % 7 == 3 ? 2 : index % 4 == 1 ? 1 : 0; // 0 منتظم، 1 متأخر، 2 متعثر
            var delay = behaviour switch { 0 => random.Next(-4, 6), 1 => random.Next(10, 40), _ => random.Next(45, 120) };
            var payDate = invoice.DueDate.AddDays(delay);
            if (payDate < from)
            {
                payDate = from.AddDays(random.Next(0, 4));
            }

            if (payDate >= today || (behaviour == 2 && random.NextDouble() < 0.6))
            {
                continue;
            }

            if (payDate.DayOfWeek == DayOfWeek.Friday)
            {
                payDate = payDate.AddDays(1);
            }

            if (payDate >= today)
            {
                continue;
            }

            var partial = behaviour > 0 && random.NextDouble() < 0.35;
            var amount = partial ? Math.Round(invoice.Balance * (decimal)(0.4 + (random.NextDouble() * 0.3)), 0) : invoice.Balance;
            payments.Add((payDate, customer, rep, invoice, amount, false));
        }

        var receipts = new List<Receipt>();
        var receiptSeq = start.GetValueOrDefault("RCP");
        foreach (var group in payments.GroupBy(p => (p.Date, p.Customer.Id, p.Automatic, p.Automatic ? p.Invoice.Id : Guid.Empty))
                     .OrderBy(g => g.Key.Date).ThenBy(g => g.Min(p => p.Invoice.PostedAtUtc)))
        {
            receiptSeq++;
            var first = group.First();
            var method = first.Automatic ? PaymentMethod.Cash : (receiptSeq % 9) switch { 0 => PaymentMethod.Cheque, 4 => PaymentMethod.BankTransfer, _ => PaymentMethod.Cash };
            var reference = method switch
            {
                PaymentMethod.Cheque => string.Create(CultureInfo.InvariantCulture, $"CHQ-{410_000 + receiptSeq}"),
                PaymentMethod.BankTransfer => string.Create(CultureInfo.InvariantCulture, $"TRX-{78_000 + receiptSeq}"),
                _ => null,
            };
            var at = first.Automatic
                ? first.Invoice.PostedAtUtc!.Value
                : DateTime.SpecifyKind(group.Key.Date.ToDateTime(new TimeOnly(10, 0)).AddMinutes(random.Next(0, 360)).AddHours(-3), DateTimeKind.Utc);
            var receipt = Receipt.Create(
                Number("RCP", branchCode, group.Key.Date.Year, receiptSeq), Snapshot(companyId, first.Customer), Seller(first.Rep), group.Sum(p => p.Amount), method,
                reference, group.Select(p => (p.Invoice, p.Amount)).ToList(), group.Key.Date, at, null,
                first.Automatic ? $"سداد نقدي للفاتورة {first.Invoice.Number}" : null, first.Automatic);
            if (receipt.IsSuccess)
            {
                receipts.Add(receipt.Value);
            }
        }

        // مرتجعات قليلة معتمدة (تالف من النقل، انتهاء صلاحية)
        var returns = new List<SalesReturn>();
        var credits = new List<CreditNote>();
        var approver = new Actor(Guid.Empty, "مدير المبيعات (تجريبي)");
        var returnSeq = start.GetValueOrDefault("SRT");
        foreach (var (invoice, rep, _) in invoices.Where(x => x.Invoice.InvoiceDate >= today.AddDays(-25)).Where((_, i) => i % 23 == 7).Take(5))
        {
            var line = invoice.Lines.OrderByDescending(l => l.Quantity).First();
            var quantity = Math.Max(1, Math.Floor(line.Quantity / 4));
            var requested = SalesReturn.Request(
                invoice, Seller(rep), [new ReturnRequestLine(line.ProductId, quantity, returnSeq % 2 == 0 ? ItemCondition.Damaged : ItemCondition.Sound)],
                returnSeq % 2 == 0 ? "تلف في العبوات أثناء النقل" : "قرب انتهاء الصلاحية", new Dictionary<Guid, decimal>(), 60, invoice.InvoiceDate.AddDays(3),
                invoice.PostedAtUtc!.Value.AddDays(3));
            if (requested.IsFailure)
            {
                continue;
            }

            returnSeq++;
            var ret = requested.Value;
            var excess = ret.Approve(approver, Number("SRT", branchCode, invoice.InvoiceDate.Year, returnSeq), invoice, invoice.PostedAtUtc!.Value.AddDays(3).AddHours(2), null);
            if (excess.IsSuccess && excess.Value > 0)
            {
                var note = CreditNote.ForReturn(Number("CRN", branchCode, invoice.InvoiceDate.Year, start.GetValueOrDefault("CRN") + credits.Count + 1), ret, excess.Value, invoice.InvoiceDate.AddDays(3), invoice.PostedAtUtc!.Value.AddDays(3));
                credits.Add(note);
                ret.LinkCreditNote(note.Id);
            }

            returns.Add(ret);
        }

        db.Invoices.AddRange(invoices.Select(x => x.Invoice));
        db.Receipts.AddRange(receipts);
        db.Returns.AddRange(returns);
        db.CreditNotes.AddRange(credits);

        // تاريخ منقول من «النظام السابق»: لا أحداث له في الـ Outbox — الربحية تُرحّله كله عند التشغيل من دليل المبيعات
        // (ProfitBackfill)، وآلاف الأحداث المكررة كانت ستؤخر أحداث العمليات الحية خلفها
        foreach (var entry in db.ChangeTracker.Entries<SmartRep.SharedKernel.Domain.Entity>())
        {
            entry.Entity.ClearDomainEvents();
        }

        await db.SaveChangesAsync(cancellationToken);

        // تحريك التسلسلات الرسمية بعد آخر رقم مزروع، فيكمل النظام الترقيم بلا تكرار
        var year = today.Year;
        foreach (var (type, lastNumber) in new[] { ("INV", invoiceSeq), ("RCP", receiptSeq), ("SRT", returnSeq), ("CRN", start.GetValueOrDefault("CRN") + credits.Count) })
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                MERGE gov.DocumentSequences WITH (HOLDLOCK) AS target
                USING (SELECT {type} AS DocumentType, {branchCode} AS BranchCode, {year} AS [Year]) AS source
                   ON target.DocumentType = source.DocumentType AND target.BranchCode = source.BranchCode AND target.[Year] = source.[Year]
                WHEN MATCHED AND target.LastNumber < {lastNumber} THEN UPDATE SET LastNumber = {lastNumber}
                WHEN NOT MATCHED THEN INSERT (DocumentType, BranchCode, [Year], LastNumber) VALUES (source.DocumentType, source.BranchCode, source.[Year], {lastNumber});
                """, cancellationToken);
        }
    }

    /// <summary>آخر رقم رسمي صدر لكل نوع مستند في الفرع والسنة (ليكمل الاستكمال الترقيم بلا تكرار).</summary>
    private async Task<Dictionary<string, int>> LastNumbersAsync(string branchCode, int year, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, int>();
        foreach (var type in new[] { "INV", "RCP", "SRT", "CRN" })
        {
            result[type] = (int)await db.Database.SqlQuery<long>($"""
                SELECT LastNumber AS Value FROM gov.DocumentSequences WHERE DocumentType = {type} AND BranchCode = {branchCode} AND [Year] = {year}
                """).FirstOrDefaultAsync(cancellationToken);
        }

        return result;
    }

    private static string Number(string type, string branch, int year, int seq) => string.Create(CultureInfo.InvariantCulture, $"{type}-{branch}-{year}-{seq:D6}");

    private static CustomerSnapshot Snapshot(Guid companyId, DemoSalesCustomer c) =>
        new(c.Id, c.Code, c.Name, companyId, c.BranchId, c.PriceListId, c.CreditLimit, c.PaymentTermDays);

    private static SellerSnapshot Seller(DemoSalesRep r) => new(r.Id, r.Name, r.TeamId);
}
