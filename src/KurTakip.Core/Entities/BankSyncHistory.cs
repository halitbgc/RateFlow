namespace KurTakip.Core.Entities;

/// <summary>
/// Banka senkronizasyon denemelerinin geçmişi (başarılı ve başarısız).
/// Son başarılı güncelleme tarihi yalnızca <see cref="SyncStatus.Success"/> kayıtlarından okunur;
/// böylece başarısız denemeler son başarılı tarihi asla ezmez.
/// </summary>
public class BankSyncHistory
{
    public const int BankCodeMaxLength = 50;
    public const int StatusMaxLength = 30;
    public const int ErrorMessageMaxLength = 2000;

    public long Id { get; set; }

    public required string BankCode { get; set; }

    /// <summary>
    /// Bankanın bildirdiği son güncelleme tarihi.
    /// HTTP veya parse hatasında tarih okunamadığı için boş olabilir.
    /// </summary>
    public DateTimeOffset? LastUpdateDate { get; set; }

    /// <summary>Verinin bankadan çekildiği an.</summary>
    public DateTimeOffset FetchedAt { get; set; }

    public SyncStatus Status { get; set; }

    /// <summary>Kaydedilen kur sayısı (başarısız denemelerde 0).</summary>
    public int CurrencyCount { get; set; }

    public string? ErrorMessage { get; set; }
}
