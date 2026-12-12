using LedgerApi.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace LedgerApi.Features.Rates;

[ApiController]
[Route("api/rates")]
public sealed class RatesController(NbuExchangeRateService exchangeRateService) : ControllerBase
{
    [HttpGet]
    [EndpointCatalogMetadata("Returns NBU exchange rates with a SQLite fallback.", true)]
    public async Task<IActionResult> GetRates(CancellationToken cancellationToken)
    {
        var rates = await exchangeRateService.GetRatesAsync(cancellationToken);
        return Ok(rates);
    }
}
