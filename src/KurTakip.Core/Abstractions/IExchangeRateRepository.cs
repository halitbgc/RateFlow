using KurTakip.Core.Models;

namespace KurTakip.Core.Abstractions;

/// <summary>Kur ve senkronizasyon verilerinin kalıcı depolaması.</summary>
public interface IExchangeRateRepository
{
    /// <summary>
    /// Bankanın son başarılı senkronizasyonundaki güncelleme tarihini döndürür; hiç yoksa null.
    /// Başarısız denemeler dikkate alınmaz.
    /// </summary>
    Task<DateTimeOffset?> GetLastSuccessfulUpdateAsync(string bankCode, CancellationToken cancellationToken);

    /// <summary>
    /// Snapshot'ı tek bir transaction içinde kaydeder: bilinmeyen para birimlerini pasif olarak ekler,
    /// adları günceller, aktif para birimlerinin kurlarını ekler ve başarılı senkronizasyon kaydını yazar.
    /// Herhangi bir adım başarısız olursa hiçbir değişiklik kalıcı olmaz.
    /// </summary>
    /// <returns>Kaydedilen kur sayısı.</returns>
    /// <exception cref="Exceptions.ExchangeRatePersistenceException">Kayıt başarısız olduğunda (transaction geri alınmıştır).</exception>
    Task<int> SaveRatesAsync(ExchangeRateResponse response, CancellationToken cancellationToken);

    /// <summary>Başarısız bir senkronizasyon denemesini kaydeder. Son başarılı tarihi etkilemez.</summary>
    Task RecordFailedSyncAsync(
        string bankCode,
        DateTimeOffset fetchedAt,
        DateTimeOffset? bankUpdateDate,
        string errorMessage,
        CancellationToken cancellationToken);

    /// <summary>Bankanın en son snapshot'ındaki kurlar (aktif para birimleri).</summary>
    Task<IReadOnlyList<CurrencyRateSnapshot>> GetLatestRatesAsync(string bankCode, CancellationToken cancellationToken);

    /// <summary>Bir para biriminin bankadaki kur geçmişi, yeniden eskiye.</summary>
    Task<IReadOnlyList<CurrencyRateSnapshot>> GetRateHistoryAsync(
        string bankCode,
        string currencyCode,
        DateTimeOffset? fromDate,
        DateTimeOffset? toDate,
        CancellationToken cancellationToken);
}
