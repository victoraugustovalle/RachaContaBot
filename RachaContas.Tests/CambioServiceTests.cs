using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using RachaContas.Bot.Services;
using Xunit;

namespace RachaContas.Tests;

public class CambioServiceTests
{
    [Fact]
    public void ExtraiTaxaBRL_DeJsonValido()
    {
        const string json = """{"amount":1.0,"base":"USD","date":"2026-07-14","rates":{"BRL":5.1233}}""";

        var taxa = CambioService.ExtrairTaxaBRL(json);

        Assert.Equal(5.1233m, taxa);
    }

    [Theory]
    [InlineData("")]
    [InlineData("não é json")]
    [InlineData("{\"rates\":{}}")]
    [InlineData("{\"base\":\"USD\"}")]
    public void JsonInvalidoOuSemBRL_RetornaNull(string json)
    {
        var taxa = CambioService.ExtrairTaxaBRL(json);

        Assert.Null(taxa);
    }

    [Fact]
    public async Task PrimeiraFonteFora_UsaASegundaEGuardaNoCache()
    {
        var handler = new HandlerFalso(req => req.RequestUri!.Host == "api.frankfurter.dev"
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"rates":{"BRL":5.5}}""") });
        var service = new CambioService(new FabricaFalsa(handler), NullLogger<CambioService>.Instance);

        Assert.Equal(5.5m, await service.ObterTaxaParaBrlAsync("usd", CancellationToken.None));
        Assert.Equal(5.5m, await service.ObterTaxaParaBrlAsync("USD", CancellationToken.None));
        Assert.Equal(2, handler.Chamadas);
    }

    [Fact]
    public async Task TodasAsFontesFora_RetornaNull()
    {
        var handler = new HandlerFalso(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var service = new CambioService(new FabricaFalsa(handler), NullLogger<CambioService>.Instance);

        Assert.Null(await service.ObterTaxaParaBrlAsync("USD", CancellationToken.None));
    }

    private sealed class FabricaFalsa(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class HandlerFalso(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public int Chamadas { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Chamadas++;
            return Task.FromResult(responder(request));
        }
    }
}
