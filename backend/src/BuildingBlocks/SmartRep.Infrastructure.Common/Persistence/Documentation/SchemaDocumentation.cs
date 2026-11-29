using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace SmartRep.Infrastructure.Common.Persistence.Documentation;

/// <summary>وصف كائن في القاعدة: schema (Table فارغ)، أو جدول (Column فارغ)، أو عمود.</summary>
public sealed record DbObjectDescription(string Schema, string? Table, string? Column, string? Text)
{
    public string FullName => Column is not null ? $"{Schema}.{Table}.{Column}" : Table is not null ? $"{Schema}.{Table}" : Schema;
}

/// <summary>نتيجة المزامنة: عدد الأوصاف المكتوبة أو المحدَّثة، والكائنات التي بقيت بلا وصف (يجب أن تكون صفراً).</summary>
public sealed record DocumentationResult(int Written, IReadOnlyList<string> Missing);

/// <summary>
/// توثيق قاعدة البيانات من الكود: يكتب وصفاً عربياً لكل schema وجدول وعمود في خاصية SQL Server القياسية
/// MS_Description، فيظهر في SSMS وأدوات التوثيق وقاموس البيانات.
///
/// مصدر الوصف بالترتيب: HasComment الصريح في إعداد الجدول، ثم تعليق /// على الصنف أو الخاصية في الكود،
/// ثم القاموس العربي للأعمدة المشتركة (<see cref="ArabicGlossary"/>)، ثم وصف المفتاح الأجنبي آلياً.
/// وأعمدة التعدادات (enum) يُلحق بوصفها قيمها المسموحة.
///
/// لماذا لا تُكتب الأوصاف داخل الـ Migrations؟ لأن تعديل تعليق في الكود سيعني حينها Migration جديدة، وإلا رفض
/// التطبيق الإقلاع (EF Core يمنع تشغيل نموذج فيه تغييرات لم تُرحَّل). المزامنة بعد الـ Migrations تحدّث ما تغيّر
/// فقط، وهي آمنة للتكرار، ولا تلمس بنية الجداول أبداً.
/// </summary>
public static class SchemaDocumentation
{
    private const string MigrationsHistoryTable = "__EFMigrationsHistory";

    /// <summary>الوصف المطلوب لكل كائن في schema الوحدة، محسوباً من نموذج EF وتعليقات الكود دون الاتصال بالقاعدة.</summary>
    public static IReadOnlyList<DbObjectDescription> Describe(DbContext context, string schema)
    {
        var model = context.GetService<IDesignTimeModel>().Model;
        var descriptions = new List<DbObjectDescription> { new(schema, null, null, ArabicGlossary.SchemaText(schema)) };

        var tables = model.GetRelationalModel().Tables
            .Where(t => t.Schema == schema && !t.IsExcludedFromMigrations)
            .OrderBy(t => t.Name, StringComparer.Ordinal);
        foreach (var table in tables)
        {
            var entityTypes = table.EntityTypeMappings.Select(m => m.TypeBase).OfType<IEntityType>().ToList();
            var mainType = entityTypes.FirstOrDefault(e => e.BaseType is null && !e.IsOwned()) ?? entityTypes.FirstOrDefault();
            descriptions.Add(new(schema, table.Name, null, mainType is null ? ArabicGlossary.TableText(table.Name) : TableText(mainType, table.Name)));

            foreach (var column in table.Columns)
            {
                var property = column.PropertyMappings.Select(m => m.Property).FirstOrDefault();
                var text = property is null ? ArabicGlossary.ColumnText(column.Name) : ColumnText(property);
                descriptions.Add(new(schema, table.Name, column.Name, text));
            }
        }

        // جدول سجل الـ Migrations لا يظهر في النموذج، لكنه موجود في كل schema
        descriptions.Add(new(schema, MigrationsHistoryTable, null, ArabicGlossary.TableText(MigrationsHistoryTable)));
        descriptions.Add(new(schema, MigrationsHistoryTable, "MigrationId", ArabicGlossary.ColumnText("MigrationId")));
        descriptions.Add(new(schema, MigrationsHistoryTable, "ProductVersion", ArabicGlossary.ColumnText("ProductVersion")));
        return descriptions;
    }

    /// <summary>
    /// يكتب الأوصاف في القاعدة: يضيف الناقص ويحدّث ما تغيّر نصه، ويتجاوز ما لم يتغير. الأعمدة التي تضيفها القاعدة
    /// نفسها (مثل أعمدة جداول Ledger المخفية) تُوصف من القاموس. يُعيد ما بقي بلا وصف ليظهر في السجل والاختبارات.
    /// </summary>
    public static async Task<DocumentationResult> SyncAsync(DbContext context, string schema, CancellationToken cancellationToken)
    {
        var wanted = Describe(context, schema).ToDictionary(d => Key(d.Table, d.Column), StringComparer.Ordinal);
        var connection = context.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        if (openedHere)
        {
            await context.Database.OpenConnectionAsync(cancellationToken);
        }

        try
        {
            var existing = await ReadExistingAsync(connection, schema, cancellationToken);
            var written = 0;
            var missing = new List<string>();
            foreach (var current in existing)
            {
                // الكائن موجود في القاعدة: وصفه من النموذج، وإلا (عمود أضافته القاعدة نفسها) من القاموس
                var text = wanted.TryGetValue(Key(current.Table, current.Column), out var description)
                    ? description.Text
                    : current.Column is not null ? ArabicGlossary.ColumnText(current.Column) : ArabicGlossary.TableText(current.Table ?? string.Empty);
                if (string.IsNullOrWhiteSpace(text))
                {
                    missing.Add(current.FullName);
                    continue;
                }

                if (!string.Equals(text, current.Text, StringComparison.Ordinal))
                {
                    await WriteAsync(connection, current with { Text = text }, exists: current.Text is not null, cancellationToken);
                    written++;
                }
            }

            return new DocumentationResult(written, missing);
        }
        finally
        {
            if (openedHere)
            {
                await context.Database.CloseConnectionAsync();
            }
        }
    }

    private static string? TableText(IEntityType entityType, string tableName) =>
        entityType.GetComment()
        ?? Shorten(XmlDocumentation.SummaryOf(entityType.ClrType), 500)
        ?? ArabicGlossary.TableText(tableName);

    private static string? ColumnText(IProperty property)
    {
        var member = (System.Reflection.MemberInfo?)property.PropertyInfo ?? property.FieldInfo;
        var text = property.GetComment()
            ?? Shorten(member is null ? null : XmlDocumentation.SummaryOf(member), 700)
            ?? ArabicGlossary.ColumnText(property.Name)
            ?? ForeignKeyText(property);
        if (text is null)
        {
            return null;
        }

        // عمود من نوع مملوك (Owned) يتكرر في الجدول نفسه، مثل مرفق التسليم ومرفق التسوية في العهدة:
        // يُسبق وصفه بوصف الخاصية المالكة فيتميز كل عمود عن نظيره
        if (property.DeclaringType is IEntityType { } owned && owned.IsOwned()
            && owned.FindOwnership()?.PrincipalToDependent?.PropertyInfo is { } ownerMember
            && XmlDocumentation.SummaryOf(ownerMember) is { } ownerText)
        {
            text = $"{ownerText.TrimEnd('.')}: {text}";
        }

        var values = EnumValues(property);
        return values is null ? text : $"{text} القيم المسموحة: {values}.";
    }

    /// <summary>عمود مفتاح أجنبي بلا تعليق: يُوصف بالجدول الذي يشير إليه.</summary>
    private static string? ForeignKeyText(IProperty property)
    {
        var principal = property.GetContainingForeignKeys().FirstOrDefault()?.PrincipalEntityType;
        var table = principal?.GetTableName();
        return table is null ? null : $"مرجع (مفتاح أجنبي) إلى السجل الأب في الجدول {principal!.GetSchema()}.{table}.";
    }

    /// <summary>قيم التعداد المخزّنة نصاً، مع معنى كل قيمة إن كُتب لها تعليق: «Posted = مرحّلة».</summary>
    private static string? EnumValues(IProperty property)
    {
        var enumType = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
        if (!enumType.IsEnum)
        {
            return null;
        }

        var values = Enum.GetNames(enumType).Select(name =>
        {
            var meaning = Shorten(XmlDocumentation.SummaryOf(enumType.GetField(name)!), 60);
            return meaning is null ? name : $"{name} = {meaning}";
        });
        return string.Join("، ", values);
    }

    /// <summary>يقصّ النص الطويل عند آخر جملة كاملة قبل الحد، فيبقى الوصف مقروءاً في أدوات القاعدة.</summary>
    private static string? Shorten(string? text, int maxLength)
    {
        if (text is null || text.Length <= maxLength)
        {
            return text;
        }

        var sentenceEnd = text.LastIndexOf(". ", maxLength, StringComparison.Ordinal);
        return sentenceEnd > maxLength / 3 ? text[..(sentenceEnd + 1)] : text[..maxLength].TrimEnd() + "…";
    }

    private static string Key(string? table, string? column) => $"{table}|{column}";

    /// <summary>كل كائنات الـ schema الموجودة فعلاً في القاعدة مع وصفها الحالي (أو null إن لم يُوصف).</summary>
    private static async Task<List<DbObjectDescription>> ReadExistingAsync(DbConnection connection, string schema, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT CAST(NULL AS sysname) AS TableName, CAST(NULL AS sysname) AS ColumnName,
                   (SELECT CAST(ep.value AS nvarchar(4000)) FROM sys.extended_properties ep
                    WHERE ep.class = 3 AND ep.major_id = SCHEMA_ID(@schema) AND ep.name = N'MS_Description') AS Description
            WHERE SCHEMA_ID(@schema) IS NOT NULL
            UNION ALL
            SELECT t.name, NULL, CAST(ep.value AS nvarchar(4000))
            FROM sys.tables t
            LEFT JOIN sys.extended_properties ep
                ON ep.class = 1 AND ep.major_id = t.object_id AND ep.minor_id = 0 AND ep.name = N'MS_Description'
            WHERE t.schema_id = SCHEMA_ID(@schema)
            UNION ALL
            SELECT t.name, c.name, CAST(ep.value AS nvarchar(4000))
            FROM sys.columns c
            JOIN sys.tables t ON t.object_id = c.object_id
            LEFT JOIN sys.extended_properties ep
                ON ep.class = 1 AND ep.major_id = c.object_id AND ep.minor_id = c.column_id AND ep.name = N'MS_Description'
            WHERE t.schema_id = SCHEMA_ID(@schema);
            """;

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        AddParameter(command, "@schema", schema, DbType.String);

        var rows = new List<DbObjectDescription>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new DbObjectDescription(
                schema,
                reader.IsDBNull(0) ? null : reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2)));
        }

        return rows;
    }

    /// <summary>إضافة الوصف أو تحديثه بالإجراءات القياسية في SQL Server، والقيم كلها معاملات (لا نصوص مدمجة في SQL).</summary>
    private static async Task WriteAsync(DbConnection connection, DbObjectDescription item, bool exists, CancellationToken cancellationToken)
    {
        const string sql = """
            IF @column IS NOT NULL
            BEGIN
                IF @exists = 1
                    EXEC sys.sp_updateextendedproperty @name = N'MS_Description', @value = @text,
                        @level0type = N'SCHEMA', @level0name = @schema, @level1type = N'TABLE', @level1name = @table, @level2type = N'COLUMN', @level2name = @column;
                ELSE
                    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = @text,
                        @level0type = N'SCHEMA', @level0name = @schema, @level1type = N'TABLE', @level1name = @table, @level2type = N'COLUMN', @level2name = @column;
            END
            ELSE IF @table IS NOT NULL
            BEGIN
                IF @exists = 1
                    EXEC sys.sp_updateextendedproperty @name = N'MS_Description', @value = @text,
                        @level0type = N'SCHEMA', @level0name = @schema, @level1type = N'TABLE', @level1name = @table;
                ELSE
                    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = @text,
                        @level0type = N'SCHEMA', @level0name = @schema, @level1type = N'TABLE', @level1name = @table;
            END
            ELSE
            BEGIN
                IF @exists = 1
                    EXEC sys.sp_updateextendedproperty @name = N'MS_Description', @value = @text, @level0type = N'SCHEMA', @level0name = @schema;
                ELSE
                    EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = @text, @level0type = N'SCHEMA', @level0name = @schema;
            END
            """;

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        AddParameter(command, "@schema", item.Schema, DbType.String);
        AddParameter(command, "@table", item.Table, DbType.String);
        AddParameter(command, "@column", item.Column, DbType.String);
        AddParameter(command, "@text", item.Text, DbType.String);
        AddParameter(command, "@exists", exists, DbType.Boolean);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void AddParameter(DbCommand command, string name, object? value, DbType type)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.DbType = type;
        parameter.Value = value ?? DBNull.Value;
        if (type == DbType.String)
        {
            parameter.Size = 4000;
        }

        command.Parameters.Add(parameter);
    }
}
