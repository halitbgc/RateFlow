using KurTakip.Core.Models;

namespace KurTakip.Core.Abstractions;

/// <summary>Bir bankanın ham yanıtını ortak modele dönüştürür.</summary>
public interface IExchangeRateParser
{
    /// <summary>
    /// HTML içeriğini ayrıştırır. Dönen modelde <see cref="ExchangeRateResponse.BankCode"/>
    /// ve <see cref="ExchangeRateResponse.FetchedAt"/> doldurulmaz; bunlar provider'ın sorumluluğundadır.
    /// </summary>
    /// <exception cref="Exceptions.ExchangeRateParseException">İçerik beklenen yapıda değilse.</exception>
    ExchangeRateResponse Parse(string html);
}
