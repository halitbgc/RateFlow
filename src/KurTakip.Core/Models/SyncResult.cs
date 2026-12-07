namespace KurTakip.Core.Models;

/// <summary>Bir bankanın tek bir senkronizasyon denemesinin sonucu.</summary>
public enum SyncOutcome
{
    /// <summary>Yeni snapshot kaydedildi.</summary>
    Success,

    /// <summary>Bankanın güncelleme tarihi değişmemiş (veya daha eski); kayıt yapılmadı.</summary>
    NoChange,

    /// <summary>Veri alınamadı, ayrıştırılamadı, doğrulanamadı veya kaydedilemedi.</summary>
    Failed,
}

public sealed record SyncResult(
    string BankCode,
    SyncOutcome Outcome,
    DateTimeOffset? BankUpdateDate = null,
    int ParsedCount = 0,
    int SavedCount = 0,
    string? ErrorMessage = null);
