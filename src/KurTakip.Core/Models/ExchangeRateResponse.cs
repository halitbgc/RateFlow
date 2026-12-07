namespace KurTakip.Core.Models;

/// <summary>
/// Tüm banka entegrasyonlarının döndürdüğü ortak model: bir bankanın tek bir güncellemesine ait kur snapshot'ı.
/// </summary>
public sealed record ExchangeRateResponse
{
    /// <summary>Verinin ait olduğu banka. Provider tarafından doldurulur.</summary>
    public string BankCode { get; init; } = string.Empty;

    /// <summary>Bankanın bildirdiği son güncelleme zamanı (bankanın yerel saat dilimi ofsetiyle).</summary>
    public required DateTimeOffset BankUpdateDate { get; init; }

    /// <summary>Verinin bankadan çekildiği an. Provider tarafından doldurulur.</summary>
    public DateTimeOffset FetchedAt { get; init; }

    public required IReadOnlyList<ExchangeRateItem> Rates { get; init; }
}
