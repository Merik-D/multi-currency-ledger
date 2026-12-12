using LedgerApi.Domain;
using LedgerApi.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LedgerApi.Features.Wallets;

[ApiController]
[Route("api/wallets")]
public sealed class WalletsController(AppDbContext dbContext) : ControllerBase
{
    private static readonly string[] OutgoingOperationTypes =
    [
        LedgerOperationTypes.Withdrawal,
        LedgerOperationTypes.ExchangeDebit
    ];

    [HttpGet]
    [EndpointCatalogMetadata("Lists wallets with this month's outgoing totals and active spending limits.", true)]
    public async Task<IActionResult> GetWallets(CancellationToken cancellationToken)
    {
        var wallets = await dbContext.Wallets
            .AsNoTracking()
            .OrderBy(wallet => wallet.Id)
            .ToListAsync(cancellationToken);

        if (wallets.Count == 0)
        {
            return Ok(Array.Empty<WalletResponseDto>());
        }

        var walletIds = wallets.Select(wallet => wallet.Id).ToArray();
        var (monthStartUtc, nextMonthStartUtc) = GetCurrentUtcMonthBounds();
        var outgoingOperations = await dbContext.LedgerOperations
            .AsNoTracking()
            .Where(operation =>
                walletIds.Contains(operation.WalletId)
                && OutgoingOperationTypes.Contains(operation.OperationType)
                && operation.CreatedAtUtc >= monthStartUtc
                && operation.CreatedAtUtc < nextMonthStartUtc)
            .Select(operation => new { operation.WalletId, operation.Amount })
            .ToListAsync(cancellationToken);

        var outgoingTotals = outgoingOperations
            .GroupBy(operation => operation.WalletId)
            .ToDictionary(group => group.Key, group => group.Sum(operation => operation.Amount));

        var activeLimits = await dbContext.SpendingLimits
            .AsNoTracking()
            .Where(limit => walletIds.Contains(limit.WalletId) && limit.IsActive)
            .OrderBy(limit => limit.Id)
            .Select(limit => new
            {
                limit.WalletId,
                Dto = new ActiveSpendingLimitDto(limit.Id, limit.MonthlyLimit, limit.CreatedAtUtc)
            })
            .ToListAsync(cancellationToken);

        var limitsByWallet = activeLimits
            .GroupBy(limit => limit.WalletId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<ActiveSpendingLimitDto>)
                group.Select(limit => limit.Dto).ToArray());

        var response = wallets.Select(wallet => new WalletResponseDto(
            wallet.Id,
            wallet.Name,
            wallet.CurrencyCode,
            wallet.Balance,
            wallet.IsActive,
            wallet.CreatedAtUtc,
            outgoingTotals.GetValueOrDefault(wallet.Id),
            limitsByWallet.GetValueOrDefault(wallet.Id) ?? Array.Empty<ActiveSpendingLimitDto>()));

        return Ok(response);
    }

    [HttpGet("{id}")]
    [EndpointCatalogMetadata("Returns wallet details, this month's outgoing total, and active spending limits.", true)]
    public async Task<IActionResult> GetWallet(int id, CancellationToken cancellationToken)
    {
        if (id < 1)
        {
            return BadRequest(new { error = "Wallet id must be positive." });
        }

        var wallet = await dbContext.Wallets
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (wallet is null)
        {
            return NotFound();
        }

        return Ok(await CreateResponseAsync(wallet, cancellationToken));
    }

    [HttpPost]
    [EndpointCatalogMetadata("Creates a wallet with a supported currency.", true)]
    public async Task<IActionResult> CreateWallet(
        CreateWalletRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return BadRequest(new { error = "Wallet name is required." });
        }

        if (!CurrencyCodes.TryNormalize(request.CurrencyCode, out var currencyCode))
        {
            return BadRequest(new
            {
                error = $"Unsupported currency code. Supported values: {string.Join(", ", CurrencyCodes.All)}."
            });
        }

        var wallet = new Wallet
        {
            Name = request.Name.Trim(),
            CurrencyCode = currencyCode,
            Balance = 0m
        };

        dbContext.Wallets.Add(wallet);
        await dbContext.SaveChangesAsync(cancellationToken);

        var response = await CreateResponseAsync(wallet, cancellationToken);
        return CreatedAtAction(nameof(GetWallet), new { id = wallet.Id }, response);
    }

    [HttpPut("{id}")]
    [EndpointCatalogMetadata("Updates a wallet's name and active status.", true)]
    public async Task<IActionResult> UpdateWallet(
        int id,
        UpdateWalletRequest request,
        CancellationToken cancellationToken)
    {
        if (id < 1)
        {
            return BadRequest(new { error = "Wallet id must be positive." });
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return BadRequest(new { error = "Wallet name is required." });
        }

        var wallet = await dbContext.Wallets
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (wallet is null)
        {
            return NotFound();
        }

        wallet.Name = request.Name.Trim();
        wallet.IsActive = request.IsActive!.Value;
        await dbContext.SaveChangesAsync(cancellationToken);

        return Ok(await CreateResponseAsync(wallet, cancellationToken));
    }

    [HttpDelete("{id}")]
    [EndpointCatalogMetadata("Deletes a zero-balance wallet without ledger history.", true)]
    public async Task<IActionResult> DeleteWallet(int id, CancellationToken cancellationToken)
    {
        if (id < 1)
        {
            return BadRequest(new { error = "Wallet id must be positive." });
        }

        var wallet = await dbContext.Wallets
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (wallet is null)
        {
            return NotFound();
        }

        if (wallet.Balance != 0m)
        {
            return Conflict(new { error = "A wallet with a non-zero balance cannot be deleted." });
        }

        var hasLedgerHistory = await dbContext.LedgerOperations
            .AnyAsync(operation => operation.WalletId == id, cancellationToken);
        if (hasLedgerHistory)
        {
            return Conflict(new { error = "A wallet with ledger history cannot be deleted." });
        }

        dbContext.Wallets.Remove(wallet);
        await dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private async Task<WalletResponseDto> CreateResponseAsync(
        Wallet wallet,
        CancellationToken cancellationToken)
    {
        var (monthStartUtc, nextMonthStartUtc) = GetCurrentUtcMonthBounds();
        var outgoingAmounts = await dbContext.LedgerOperations
            .AsNoTracking()
            .Where(operation =>
                operation.WalletId == wallet.Id
                && OutgoingOperationTypes.Contains(operation.OperationType)
                && operation.CreatedAtUtc >= monthStartUtc
                && operation.CreatedAtUtc < nextMonthStartUtc)
            .Select(operation => operation.Amount)
            .ToListAsync(cancellationToken);

        var activeLimits = await dbContext.SpendingLimits
            .AsNoTracking()
            .Where(limit => limit.WalletId == wallet.Id && limit.IsActive)
            .OrderBy(limit => limit.Id)
            .Select(limit => new ActiveSpendingLimitDto(limit.Id, limit.MonthlyLimit, limit.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return new WalletResponseDto(
            wallet.Id,
            wallet.Name,
            wallet.CurrencyCode,
            wallet.Balance,
            wallet.IsActive,
            wallet.CreatedAtUtc,
            outgoingAmounts.Sum(),
            activeLimits);
    }

    private static (DateTime MonthStartUtc, DateTime NextMonthStartUtc) GetCurrentUtcMonthBounds()
    {
        var now = DateTime.UtcNow;
        var monthStartUtc = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        return (monthStartUtc, monthStartUtc.AddMonths(1));
    }
}
