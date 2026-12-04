using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartRep.Application.Abstractions.Events;
using SmartRep.SharedKernel.Domain;

namespace SmartRep.Infrastructure.Common.Persistence.Outbox;

/// <summary>
/// يقرأ رسائل الـ Outbox غير المعالجة لوحدة واحدة، ويستدعي معالجات كل حدث.
/// نجاح المعالجة يعلّم الرسالة «معالجة»، والفشل يسجّل الخطأ ويزيد عدد المحاولات لإعادتها لاحقاً.
/// معالجات كل رسالة تعمل في نطاق خدمات خاص بها: ما عدّله معالج فشل في منتصف عمله (كيان متتبَّع لم يُحفظ) يُرمى معه،
/// فلا يحفظه معالج الرسالة التالية في الدفعة نفسها.
/// </summary>
public sealed partial class OutboxProcessor<TContext>(
    TContext dbContext,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<OutboxProcessor<TContext>> logger)
    where TContext : DbContext, IModuleDbContext
{
    public const int BatchSize = 50;

    /// <summary>بعد هذا العدد من المحاولات الفاشلة تتوقف إعادة المحاولة وتحتاج الرسالة تدخلاً يدوياً.</summary>
    private const int MaxAttempts = 5;

    /// <summary>يعالج دفعة ويُعيد عدد ما نجح منها.</summary>
    public async Task<int> ProcessAsync(CancellationToken cancellationToken)
    {
        var succeeded = 0;
        var messages = await dbContext.OutboxMessages
            .Where(m => m.ProcessedOnUtc == null && m.Attempts < MaxAttempts)
            .OrderBy(m => m.OccurredOnUtc)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        foreach (var message in messages)
        {
            try
            {
                await DispatchAsync(message, cancellationToken);
                message.ProcessedOnUtc = timeProvider.GetUtcNow().UtcDateTime;
                message.Error = null;
                succeeded++;
            }
#pragma warning disable CA1031 // نلتقط كل الأخطاء عمداً: فشل رسالة واحدة يجب ألا يوقف معالجة البقية
            catch (Exception ex)
#pragma warning restore CA1031
            {
                message.Attempts++;
                message.Error = ex.Message.Length > 4000 ? ex.Message[..4000] : ex.Message;
                LogFailed(logger, message.Id, message.Type, ex);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return succeeded;
    }

    private async Task DispatchAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        // حماية: نقبل فقط أنواعاً تطبق IDomainEvent، فلا يمكن استغلال الجدول لإنشاء أنواع عشوائية
        var eventType = Type.GetType(message.Type, throwOnError: true)!;
        if (!typeof(IDomainEvent).IsAssignableFrom(eventType))
        {
            throw new InvalidOperationException($"النوع {eventType.Name} ليس حدث نطاق.");
        }

        var domainEvent = JsonSerializer.Deserialize(message.Content, eventType)!;
        var handlerType = typeof(IDomainEventHandler<>).MakeGenericType(eventType);

        await using var scope = scopeFactory.CreateAsyncScope();
        foreach (var handler in scope.ServiceProvider.GetServices(handlerType))
        {
            var task = (Task)handlerType.GetMethod(nameof(IDomainEventHandler<IDomainEvent>.Handle))!
                .Invoke(handler, [domainEvent, cancellationToken])!;
            await task;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox message {MessageId} of type {Type} failed")]
    private static partial void LogFailed(ILogger logger, Guid messageId, string type, Exception exception);
}

/// <summary>
/// خدمة خلفية (Hosted Service) تشغّل معالج الـ Outbox لوحدة معينة كل بضع ثوانٍ.
/// كل دورة تنشئ Scope جديداً لأن الـ DbContext يجب ألا يعيش طويلاً.
/// </summary>
public sealed partial class OutboxBackgroundService<TContext>(
    IServiceScopeFactory scopeFactory,
    ILogger<OutboxBackgroundService<TContext>> logger) : BackgroundService
    where TContext : DbContext, IModuleDbContext
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                // تفريغ متواصل ما دامت الدفعة ممتلئة ونجحت كلها (دفعة ERP أو ذروة ترحيل)، ثم انتظار الدورة التالية.
                // إن فشل شيء ننتظر الدورة: بعض المعالجات تفشل عمداً لتُعاد لاحقاً (شحنة قبل ترحيل طلبيتها)، فلا تُستنفد
                // محاولاتها في أجزاء من الثانية. كل دفعة في Scope جديد فلا يتضخم متتبع التغييرات
                int processed;
                do
                {
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var processor = scope.ServiceProvider.GetRequiredService<OutboxProcessor<TContext>>();
                    processed = await processor.ProcessAsync(stoppingToken);
                }
                while (processed == OutboxProcessor<TContext>.BatchSize && !stoppingToken.IsCancellationRequested);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
#pragma warning disable CA1031 // الخدمة الخلفية يجب ألا تتوقف نهائياً بسبب خطأ مؤقت (كانقطاع القاعدة)
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogCycleFailed(logger, typeof(TContext).Name, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox cycle for {Context} failed")]
    private static partial void LogCycleFailed(ILogger logger, string context, Exception exception);
}
