using KurTakip.Core.Models;

namespace KurTakip.Core.Abstractions;

/// <summary>Kur senkronizasyon iş akışı. Worker yalnızca bu servisi çağırır.</summary>
public interface IExchangeRateSyncService
{
    /// <summary>
    /// Kayıtlı tüm bankaları sırayla senkronize eder. Bir bankanın hatası diğerlerini etkilemez.
    /// Yalnızca iptal durumunda istisna fırlatır.
    /// </summary>
    Task<IReadOnlyList<SyncResult>> SyncAllAsync(CancellationToken cancellationToken);
}
