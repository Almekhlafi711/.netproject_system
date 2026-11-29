using System.Security.Cryptography;

namespace SmartRep.SharedKernel.Primitives;

/// <summary>
/// مولّد معرّفات GUID متسلسلة بترتيب SQL Server.
///
/// المشكلة: المفتاح الأساسي في SQL Server فهرس مجمّع (Clustered)؛ لو كانت المعرّفات عشوائية
/// تُدرج كل سجل جديد في منتصف الفهرس فيتفتت ويبطؤ الإدراج مع نمو الجداول (خصوصاً الفواتير ونقاط GPS).
/// حتى Guid الإصدار 7 لا يكفي، لأن SQL Server يرتّب الـ uniqueidentifier بآخر 6 بايتات أولاً.
///
/// الحل (نفس أسلوب EF Core): بايتات عشوائية آمنة للبداية، وعدّاد زمني متزايد في البايتات التي يرتب بها
/// SQL Server، فيُضاف كل سجل في نهاية الفهرس، مع بقاء المعرّف غير قابل للتخمين في أجزائه العشوائية.
/// </summary>
public static class SequentialGuid
{
    private static long _counter = DateTime.UtcNow.Ticks;

    public static Guid New()
    {
        Span<byte> bytes = stackalloc byte[16];
        RandomNumberGenerator.Fill(bytes);

        var counter = Interlocked.Increment(ref _counter);
        Span<byte> counterBytes = stackalloc byte[8];
        BitConverter.TryWriteBytes(counterBytes, counter);
        if (!BitConverter.IsLittleEndian)
        {
            counterBytes.Reverse();
        }

        // البايتات 8..15 هي ما يقارنه SQL Server أولاً (بدءاً من 10..15 ثم 8..9)
        bytes[08] = counterBytes[1];
        bytes[09] = counterBytes[0];
        bytes[10] = counterBytes[7];
        bytes[11] = counterBytes[6];
        bytes[12] = counterBytes[5];
        bytes[13] = counterBytes[4];
        bytes[14] = counterBytes[3];
        bytes[15] = counterBytes[2];

        return new Guid(bytes);
    }
}
