namespace KurTakip.Core.Entities;

/// <summary>
/// Senkronizasyon denemesinin sonucu. Veritabanında metin olarak saklanır.
/// Değişiklik olmayan kontroller tabloya yazılmaz, sadece loglanır.
/// </summary>
public enum SyncStatus
{
    Success = 1,
    Failed = 2,
}
