using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions.Behaviors;
using SmartRep.Application.Abstractions.Messaging;

namespace SmartRep.Application.Abstractions;

public static class DependencyInjection
{
    /// <summary>
    /// يسجّل كل معالجات الأوامر والاستعلامات والمحققات الموجودة في مجمّع (Assembly) الوحدة،
    /// فلا يحتاج المطور لتسجيل أي معالج جديد يدوياً: يكفي أن يكتب الكلاس.
    /// </summary>
    public static IServiceCollection AddApplicationHandlers(this IServiceCollection services, Assembly assembly)
    {
        services.Scan(scan => scan.FromAssemblies(assembly)
            .AddClasses(c => c.AssignableTo(typeof(IQueryHandler<,>)), publicOnly: false)
                .AsImplementedInterfaces().WithScopedLifetime()
            .AddClasses(c => c.AssignableTo(typeof(ICommandHandler<>)), publicOnly: false)
                .AsImplementedInterfaces().WithScopedLifetime()
            .AddClasses(c => c.AssignableTo(typeof(ICommandHandler<,>)), publicOnly: false)
                .AsImplementedInterfaces().WithScopedLifetime()
            // معالجات أحداث النطاق والتكامل (تُستدعى من معالج الـ Outbox في الخلفية)
            .AddClasses(c => c.AssignableTo(typeof(Events.IDomainEventHandler<>)), publicOnly: false)
                .AsImplementedInterfaces().WithScopedLifetime());

        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);
        return services;
    }

    /// <summary>
    /// يلف كل المعالجات المسجلة بالمغلِّفات. يُستدعى مرة واحدة بعد تسجيل كل الوحدات.
    /// آخر مغلِّف يُسجَّل هو أول من يُنفَّذ، فيكون التسلسل: تسجيل ← تحقق ← المعالج.
    /// </summary>
    public static IServiceCollection DecorateApplicationHandlers(this IServiceCollection services)
    {
        services.TryDecorate(typeof(ICommandHandler<,>), typeof(ValidationDecorator.CommandHandler<,>));
        services.TryDecorate(typeof(ICommandHandler<>), typeof(ValidationDecorator.CommandBaseHandler<>));
        services.TryDecorate(typeof(IQueryHandler<,>), typeof(ValidationDecorator.QueryHandler<,>));

        services.TryDecorate(typeof(ICommandHandler<,>), typeof(LoggingDecorator.CommandHandler<,>));
        services.TryDecorate(typeof(ICommandHandler<>), typeof(LoggingDecorator.CommandBaseHandler<>));
        services.TryDecorate(typeof(IQueryHandler<,>), typeof(LoggingDecorator.QueryHandler<,>));
        return services;
    }
}
