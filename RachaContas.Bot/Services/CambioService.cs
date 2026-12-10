using System.Collections.Concurrent;
using System.Net.Http;
using System.Text.Json;

namespace RachaContas.Bot.Services;

/// <summary>
/// Cotação do dia via api.frankfurter.dev — gratuita, sem chave, sem cadastro.
/// Se ela não responder, tenta a segunda fonte de <see cref="Fontes"/>.
/// Cache em memória por (moeda, dia): a cotação só muda uma vez por dia, não
/// faz sentido bater na API de novo a cada despesa lançada no mesmo dia.
/// </summary>
public class CambioService(IHttpClientFactory httpClientFactory, ILogger<CambioService> logger)
{
    // Tentadas na ordem; as duas devolvem o mesmo JSON (rates.BRL) com as cotações do BCE.
    private static readonly string[] Fontes =
    [
        "https://api.frankfurter.dev/v1/latest",
        "https://allratestoday.com/api/compat/frankfurter/latest",
    ];

    private static readonly TimeSpan TempoLimite = TimeSpan.FromSeconds(10);

    private readonly ConcurrentDictionary<(string Moeda, DateOnly Dia), decimal> _cache = new();

    /// <returns>Quantos reais vale 1 unidade da moeda informada hoje, ou null se a busca falhar.</returns>
    public async Task<decimal?> ObterTaxaParaBrlAsync(string moeda, CancellationToken ct)
    {
        var chave = (Moeda: moeda.ToUpperInvariant(), Dia: DateOnly.FromDateTime(DateTime.UtcNow));
        if (_cache.TryGetValue(chave, out var cacheada))
            return cacheada;

        foreach (var fonte in Fontes)
        {
            try
            {
                var client = httpClientFactory.CreateClient();
                client.Timeout = TempoLimite;
                var json = await client.GetStringAsync($"{fonte}?base={chave.Moeda}&symbols=BRL", ct);

                if (ExtrairTaxaBRL(json) is { } valor)
                {
                    _cache[chave] = valor;
                    return valor;
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Falha buscando cotação de {Moeda} pra BRL em {Fonte}.", moeda, fonte);
            }
        }

        return null;
    }

    /// <summary>Extrai rates.BRL do JSON da Frankfurter — isolado do HTTP pra dar pra testar sem rede.</summary>
    public static decimal? ExtrairTaxaBRL(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("rates", out var rates) && rates.TryGetProperty("BRL", out var brl))
                return brl.GetDecimal();
        }
        catch (JsonException)
        {
            // payload inesperado — quem chama trata null como "não consegui converter agora".
        }

        return null;
    }
}
