using SmartRep.SharedKernel.Results;

namespace SmartRep.Application.Abstractions.Messaging;

/// <summary>
/// أمر (Command): طلب يغيّر حالة النظام، مثل «أنشئ فرعاً» أو «رحّل الفاتورة».
/// فصل الأوامر عن الاستعلامات (CQRS) يسمح بتحسين كل جانب على حدة:
/// الأوامر تمر بالتحقق وقواعد العمل، والاستعلامات يُتحقق من فلاترها ثم تقرأ مباشرة بأسرع طريقة.
/// </summary>
#pragma warning disable CA1040 // واجهة علامة (Marker) مقصودة لتمييز الأوامر في التسجيل التلقائي
public interface ICommand;

/// <summary>أمر يعيد قيمة عند النجاح (مثل معرّف السجل الجديد).</summary>
public interface ICommand<TResponse>;
#pragma warning restore CA1040

public interface ICommandHandler<in TCommand>
    where TCommand : ICommand
{
    Task<Result> Handle(TCommand command, CancellationToken cancellationToken);
}

public interface ICommandHandler<in TCommand, TResponse>
    where TCommand : ICommand<TResponse>
{
    Task<Result<TResponse>> Handle(TCommand command, CancellationToken cancellationToken);
}
