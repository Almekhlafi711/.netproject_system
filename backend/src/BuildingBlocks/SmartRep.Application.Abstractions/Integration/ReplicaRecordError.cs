namespace SmartRep.Application.Abstractions.Integration;

/// <summary>سجل لم يُطبَّق وسببه بالعربية (يظهر في سجل أخطاء المزامنة للمسؤول).</summary>
public sealed record ReplicaRecordError(string ExternalId, string Reason);
