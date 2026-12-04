namespace SmartRep.Field.Domain.Finance;

/// <summary>مرفق موثّق (صورة إيصال، محضر تسليم) بعد فحص محتواه وحفظه.</summary>
public sealed record Attachment(string StorageKey, string FileName, string ContentType);
