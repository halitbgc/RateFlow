using System.Globalization;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using KurTakip.Core.Abstractions;
using KurTakip.Core.Exceptions;
using KurTakip.Core.Models;
using Microsoft.Extensions.Options;

namespace KurTakip.Infrastructure.Banks.DunyaKatilim;

/// <summary>
/// Dünya Katılım kur sayfası HTML'ini HtmlAgilityPack ile ayrıştırır.
/// </summary>
/// <remarks>
/// Beklenen yapı:
/// <code>
/// div.exchange-rate
///   h4                → "Son Güncelleme :7.12.2026 09:37:40"
///   table tbody tr    → td[1] "Amerikan doları (USD)", td[2] alış, td[3] satış, td[4] "% 0.21"
/// </code>
/// Para birimleri sabit bir listeye bağlı değildir; tablodaki her satır okunur.
/// Satırlardan biri bile hatalıysa kısmi veri döndürülmez, <see cref="ExchangeRateParseException"/> fırlatılır.
/// Sınıf durumsuzdur ve thread-safe'tir.
/// </remarks>
public sealed partial class DunyaKatilimHtmlParser : IExchangeRateParser
{
    private const int ExpectedCellCount = 4;

    /// <summary>Banka tarih formatı. Gün/ay tek veya iki haneli gelebilir (7.12.2026 / 07.12.2026).</summary>
    private static readonly string[] UpdateDateFormats = ["d.M.yyyy H:mm:ss", "dd.MM.yyyy HH:mm:ss"];

    /// <summary>Banka değerleri sabit olarak "6,134.0089" biçiminde: virgül binlik, nokta ondalık ayıracı.</summary>
    private static readonly CultureInfo BankNumberCulture = CultureInfo.InvariantCulture;

    private const NumberStyles BankNumberStyles =
        NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite |
        NumberStyles.AllowLeadingSign | NumberStyles.AllowThousands | NumberStyles.AllowDecimalPoint;

    private readonly TimeZoneInfo _bankTimeZone;

    public DunyaKatilimHtmlParser(IOptions<DunyaKatilimOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _bankTimeZone = TimeZoneInfo.FindSystemTimeZoneById(options.Value.TimeZoneId);
    }

    public ExchangeRateResponse Parse(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            throw new ExchangeRateParseException("HTML içeriği boş.");
        }

        var document = new HtmlDocument();
        document.LoadHtml(html);

        var container = document.DocumentNode.SelectSingleNode(XPaths.Container)
            ?? throw new ExchangeRateParseException("Kur tablosu bulunamadı: '.exchange-rate' elementi yok.");

        var bankUpdateDate = ParseUpdateDate(container);
        var rates = ParseRows(container);

        return new ExchangeRateResponse
        {
            BankUpdateDate = bankUpdateDate,
            Rates = rates,
        };
    }

    private DateTimeOffset ParseUpdateDate(HtmlNode container)
    {
        var header = container.SelectSingleNode(XPaths.UpdateDate)
            ?? throw new ExchangeRateParseException("Son güncelleme bilgisi bulunamadı: '.exchange-rate h4' elementi yok.");

        var text = GetText(header);
        var match = UpdateDateRegex().Match(text);
        if (!match.Success
            || !DateTime.TryParseExact(match.Value, UpdateDateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var localDateTime))
        {
            throw new ExchangeRateParseException($"Son güncelleme tarihi okunamadı: '{text}'.");
        }

        // Banka saati yerel (Türkiye) saattir; ofset o tarihteki kurala göre hesaplanır.
        // Böylece UTC'ye dönüşümde kayma olmaz ve datetimeoffset karşılaştırmaları doğru çalışır.
        var offset = _bankTimeZone.GetUtcOffset(localDateTime);
        return new DateTimeOffset(DateTime.SpecifyKind(localDateTime, DateTimeKind.Unspecified), offset);
    }

    private static List<ExchangeRateItem> ParseRows(HtmlNode container)
    {
        var rows = container.SelectNodes(XPaths.Rows);
        if (rows is null || rows.Count == 0)
        {
            throw new ExchangeRateParseException("Kur tablosunda hiç satır bulunamadı.");
        }

        var items = new List<ExchangeRateItem>(rows.Count);
        var errors = new List<string>();

        for (var i = 0; i < rows.Count; i++)
        {
            var rowNumber = i + 1;
            try
            {
                items.Add(ParseRow(rows[i]));
            }
            catch (FormatException ex)
            {
                errors.Add($"Satır {rowNumber}: {ex.Message}");
            }
        }

        if (errors.Count > 0)
        {
            throw new ExchangeRateParseException(
                $"Kur tablosunda {errors.Count} hatalı satır var: {string.Join(" | ", errors)}");
        }

        return items;
    }

    private static ExchangeRateItem ParseRow(HtmlNode row)
    {
        var cells = row.SelectNodes(XPaths.Cells);
        if (cells is null || cells.Count < ExpectedCellCount)
        {
            throw new FormatException($"Eksik satır: {ExpectedCellCount} hücre bekleniyordu, {cells?.Count ?? 0} bulundu.");
        }

        // İlk hücrede ikon <picture>/<img> alanları da var; sadece metin içeren <span> okunur.
        var nameNode = cells[0].SelectSingleNode(XPaths.CurrencyName) ?? cells[0];
        var nameText = GetText(nameNode);
        var nameMatch = CurrencyNameRegex().Match(nameText);
        if (!nameMatch.Success)
        {
            throw new FormatException($"Para birimi kodu okunamadı: '{nameText}'.");
        }

        var code = nameMatch.Groups["code"].Value.ToUpperInvariant();
        var name = nameMatch.Groups["name"].Value.Trim();

        return new ExchangeRateItem(
            CurrencyCode: code,
            CurrencyName: string.IsNullOrEmpty(name) ? code : name,
            BankBuy: ParseDecimal(GetText(cells[1]), code, "alış"),
            BankSell: ParseDecimal(GetText(cells[2]), code, "satış"),
            ChangeRate: ParseDecimal(GetText(cells[3]).Replace("%", string.Empty, StringComparison.Ordinal), code, "değişim"));
    }

    private static decimal ParseDecimal(string text, string code, string field)
    {
        if (decimal.TryParse(text, BankNumberStyles, BankNumberCulture, out var value))
        {
            return value;
        }

        throw new FormatException($"{code} {field} değeri sayıya çevrilemedi: '{text}'.");
    }

    /// <summary>Düğüm metnini HTML entity'leri (&amp;#x131; vb.) çözülmüş ve boşlukları sadeleştirilmiş olarak döndürür.</summary>
    private static string GetText(HtmlNode node) =>
        WhitespaceRegex().Replace(HtmlEntity.DeEntitize(node.InnerText), " ").Trim();

    [GeneratedRegex(@"\d{1,2}\.\d{1,2}\.\d{4}\s+\d{1,2}:\d{2}:\d{2}", RegexOptions.CultureInvariant)]
    private static partial Regex UpdateDateRegex();

    /// <summary>"Amerikan doları (USD)" → name: "Amerikan doları", code: "USD".</summary>
    [GeneratedRegex(@"^(?<name>.*?)\s*\(\s*(?<code>[A-Za-z0-9]{2,10})\s*\)$", RegexOptions.CultureInvariant)]
    private static partial Regex CurrencyNameRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    private static class XPaths
    {
        public const string Container = "//div[contains(concat(' ', normalize-space(@class), ' '), ' exchange-rate ')]";
        public const string UpdateDate = ".//h4";
        public const string Rows = ".//table//tbody/tr";
        public const string Cells = "./td";
        public const string CurrencyName = "./span";
    }
}
