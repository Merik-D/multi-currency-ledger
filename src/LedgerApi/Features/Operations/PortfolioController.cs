using LedgerApi.Domain;
using LedgerApi.Features.Rates;
using LedgerApi.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LedgerApi.Features.Operations;

[ApiController]
[Route("api/portfolio")]
public sealed class PortfolioController(
    AppDbContext dbContext,
    NbuExchangeRateService exchangeRateService) : ControllerBase
{
    [HttpGet("summary")]
    [EndpointCatalogMetadata("Summarizes active wallet balances in a selected base currency.", true)]
    public async Task<IActionResult> GetSummary(
        [FromQuery] string baseCurrency = "UAH",
        CancellationToken cancellationToken = default)
    {
        if (!CurrencyCodes.TryNormalize(baseCurrency, out var normalizedBaseCurrency))
        {
            return BadRequest(new
            {
                error = $"Unsupported base currency. Supported values: {string.Join(", ", CurrencyCodes.All)}."
            });
        }

        var wallets = await dbContext.Wallets
            .AsNoTracking()
            .Where(wallet => wallet.IsActive)
            .OrderBy(wallet => wallet.Id)
            .Select(wallet => new
            {
                wallet.Id,
                wallet.Name,
                wallet.Balance,
                wallet.CurrencyCode
            })
            .ToListAsync(cancellationToken);

        var portfolioWallets = new List<PortfolioWalletDto>(wallets.Count);
        var totalValue = 0m;
        foreach (var wallet in wallets)
        {
            var valueInBaseCurrency = await exchangeRateService.ConvertAsync(
                wallet.Balance,
                wallet.CurrencyCode,
                normalizedBaseCurrency,
                cancellationToken);
            totalValue += valueInBaseCurrency;

            portfolioWallets.Add(new PortfolioWalletDto(
                wallet.Id,
                wallet.Name,
                wallet.Balance,
                wallet.CurrencyCode,
                valueInBaseCurrency));
        }

        return Ok(new PortfolioSummaryDto(
            normalizedBaseCurrency,
            totalValue,
            portfolioWallets));
    }
}
