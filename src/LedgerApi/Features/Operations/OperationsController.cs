using LedgerApi.Domain;
using LedgerApi.Features.Rates;
using LedgerApi.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LedgerApi.Features.Operations;

[ApiController]
[Route("api/operations")]
public sealed class OperationsController(
    AppDbContext dbContext,
    NbuExchangeRateService exchangeRateService) : ControllerBase
{
    [HttpPost("deposit")]
    [EndpointCatalogMetadata("Deposits funds into a wallet, optionally using an idempotency key.", true)]
    public async Task<IActionResult> Deposit(
        DepositRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (request.WalletId < 1)
        {
            return BadRequest(new { error = "Wallet id must be positive." });
        }

        if (request.Amount <= 0m)
        {
            return BadRequest(new { error = "Amount must be greater than zero." });
        }

        idempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();

        if (idempotencyKey is not null)
        {
            var existingOperation = await FindByIdempotencyKeyAsync(idempotencyKey, cancellationToken);
            if (existingOperation is not null)
            {
                return Ok(existingOperation);
            }
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        if (idempotencyKey is not null)
        {
            var existingOperation = await FindByIdempotencyKeyAsync(idempotencyKey, cancellationToken);
            if (existingOperation is not null)
            {
                return Ok(existingOperation);
            }
        }

        var wallet = await dbContext.Wallets
            .SingleOrDefaultAsync(item => item.Id == request.WalletId, cancellationToken);
        if (wallet is null)
        {
            return NotFound(new { error = "Wallet not found." });
        }

        if (!wallet.IsActive)
        {
            return Conflict(new { error = "Inactive wallets cannot be used for new operations." });
        }

        wallet.Balance += request.Amount;
        var operation = new LedgerOperation
        {
            WalletId = wallet.Id,
            OperationType = LedgerOperationTypes.Deposit,
            Amount = request.Amount,
            CurrencyCode = wallet.CurrencyCode,
            Description = request.Description?.Trim(),
            IdempotencyKey = idempotencyKey
        };
        dbContext.LedgerOperations.Add(operation);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return CreatedAtAction(
            nameof(GetOperations),
            new { walletId = wallet.Id },
            ToDto(operation, wallet.Name));
    }

    [HttpPost("withdraw")]
    [EndpointCatalogMetadata("Withdraws funds when the wallet balance and active monthly limits allow it.", true)]
    public async Task<IActionResult> Withdraw(
        WithdrawRequest request,
        CancellationToken cancellationToken)
    {
        if (request.WalletId < 1)
        {
            return BadRequest(new { error = "Wallet id must be positive." });
        }

        if (request.Amount <= 0m)
        {
            return BadRequest(new { error = "Amount must be greater than zero." });
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var wallet = await dbContext.Wallets
            .SingleOrDefaultAsync(item => item.Id == request.WalletId, cancellationToken);
        if (wallet is null)
        {
            return NotFound(new { error = "Wallet not found." });
        }

        if (!wallet.IsActive)
        {
            return Conflict(new { error = "Inactive wallets cannot be used for new operations." });
        }

        if (wallet.Balance < request.Amount)
        {
            return UnprocessableEntity(new { error = "Insufficient wallet balance." });
        }

        var (monthStartUtc, nextMonthStartUtc) = LedgerOperationConventions.GetCurrentUtcMonthBounds();
        var outgoingAmounts = await dbContext.LedgerOperations
            .AsNoTracking()
            .Where(operation =>
                operation.WalletId == wallet.Id
                && LedgerOperationConventions.OutgoingOperationTypes.Contains(operation.OperationType)
                && operation.CreatedAtUtc >= monthStartUtc
                && operation.CreatedAtUtc < nextMonthStartUtc)
            .Select(operation => operation.Amount)
            .ToListAsync(cancellationToken);
        var currentMonthOutgoing = outgoingAmounts.Sum();

        var activeLimits = await dbContext.SpendingLimits
            .AsNoTracking()
            .Where(limit => limit.WalletId == wallet.Id && limit.IsActive)
            .Select(limit => limit.MonthlyLimit)
            .ToListAsync(cancellationToken);
        if (activeLimits.Any(limit => currentMonthOutgoing + request.Amount > limit))
        {
            return UnprocessableEntity(new { error = "The withdrawal would exceed an active monthly spending limit." });
        }

        wallet.Balance -= request.Amount;
        var operation = new LedgerOperation
        {
            WalletId = wallet.Id,
            OperationType = LedgerOperationTypes.Withdrawal,
            Amount = request.Amount,
            CurrencyCode = wallet.CurrencyCode,
            Description = request.Description?.Trim()
        };
        dbContext.LedgerOperations.Add(operation);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return CreatedAtAction(
            nameof(GetOperations),
            new { walletId = wallet.Id },
            ToDto(operation, wallet.Name));
    }

    [HttpPost("exchange")]
    [EndpointCatalogMetadata("Exchanges funds between wallets using NBU live or cached rates.", true)]
    public async Task<IActionResult> Exchange(
        ExchangeRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Amount <= 0m)
        {
            return BadRequest(new { error = "Amount must be greater than zero." });
        }

        if (request.FromWalletId < 1 || request.ToWalletId < 1)
        {
            return BadRequest(new { error = "Wallet ids must be positive." });
        }

        if (request.FromWalletId == request.ToWalletId)
        {
            return BadRequest(new { error = "Source and destination wallets must be different." });
        }

        var walletCurrencies = await dbContext.Wallets
            .AsNoTracking()
            .Where(wallet => wallet.Id == request.FromWalletId || wallet.Id == request.ToWalletId)
            .Select(wallet => new { wallet.Id, wallet.CurrencyCode, wallet.IsActive })
            .ToListAsync(cancellationToken);
        var fromCurrency = walletCurrencies.SingleOrDefault(wallet => wallet.Id == request.FromWalletId);
        var toCurrency = walletCurrencies.SingleOrDefault(wallet => wallet.Id == request.ToWalletId);
        if (fromCurrency is null || toCurrency is null)
        {
            return NotFound(new { error = "Source or destination wallet not found." });
        }

        if (!fromCurrency.IsActive || !toCurrency.IsActive)
        {
            return Conflict(new { error = "Inactive wallets cannot be used for new operations." });
        }

        var convertedAmount = await exchangeRateService.ConvertAsync(
            request.Amount,
            fromCurrency.CurrencyCode,
            toCurrency.CurrencyCode,
            cancellationToken);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var sourceWallet = await dbContext.Wallets
            .SingleOrDefaultAsync(wallet => wallet.Id == request.FromWalletId, cancellationToken);
        var destinationWallet = await dbContext.Wallets
            .SingleOrDefaultAsync(wallet => wallet.Id == request.ToWalletId, cancellationToken);
        if (sourceWallet is null || destinationWallet is null)
        {
            return NotFound(new { error = "Source or destination wallet not found." });
        }

        if (!sourceWallet.IsActive || !destinationWallet.IsActive)
        {
            return Conflict(new { error = "Inactive wallets cannot be used for new operations." });
        }

        if (sourceWallet.Balance < request.Amount)
        {
            return UnprocessableEntity(new { error = "Insufficient source wallet balance." });
        }

        var correlationId = Guid.NewGuid();
        sourceWallet.Balance -= request.Amount;
        destinationWallet.Balance += convertedAmount;

        var exchangeOut = new LedgerOperation
        {
            WalletId = sourceWallet.Id,
            OperationType = LedgerOperationTypes.ExchangeOut,
            Amount = request.Amount,
            CurrencyCode = sourceWallet.CurrencyCode,
            Description = request.Description?.Trim(),
            CorrelationId = correlationId
        };
        var exchangeIn = new LedgerOperation
        {
            WalletId = destinationWallet.Id,
            OperationType = LedgerOperationTypes.ExchangeIn,
            Amount = convertedAmount,
            CurrencyCode = destinationWallet.CurrencyCode,
            Description = request.Description?.Trim(),
            CorrelationId = correlationId
        };
        dbContext.LedgerOperations.AddRange(exchangeOut, exchangeIn);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return CreatedAtAction(
            nameof(GetOperations),
            new { walletId = sourceWallet.Id },
            new ExchangeOperationsResponseDto(
                correlationId,
                ToDto(exchangeOut, sourceWallet.Name),
                ToDto(exchangeIn, destinationWallet.Name)));
    }

    [HttpGet]
    [EndpointCatalogMetadata("Lists ledger operations, optionally filtered by wallet and operation type.", true)]
    public async Task<IActionResult> GetOperations(
        [FromQuery] int? walletId,
        [FromQuery] string? type,
        CancellationToken cancellationToken)
    {
        if (walletId is < 1)
        {
            return BadRequest(new { error = "Wallet id must be positive." });
        }

        var operations = dbContext.LedgerOperations
            .AsNoTracking()
            .AsQueryable();
        if (walletId.HasValue)
        {
            operations = operations.Where(operation => operation.WalletId == walletId.Value);
        }

        if (!string.IsNullOrWhiteSpace(type))
        {
            var operationType = type.Trim().ToUpperInvariant();
            operations = operations.Where(operation => operation.OperationType == operationType);
        }

        var response = await operations
            .OrderByDescending(operation => operation.CreatedAtUtc)
            .ThenByDescending(operation => operation.Id)
            .Select(operation => new LedgerOperationDto(
                operation.Id,
                operation.WalletId,
                operation.Wallet.Name,
                operation.OperationType,
                operation.Amount,
                operation.CurrencyCode,
                operation.Description,
                operation.CorrelationId,
                operation.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return Ok(response);
    }

    private async Task<LedgerOperationDto?> FindByIdempotencyKeyAsync(
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        return await dbContext.LedgerOperations
            .AsNoTracking()
            .Where(operation => operation.IdempotencyKey == idempotencyKey)
            .Select(operation => new LedgerOperationDto(
                operation.Id,
                operation.WalletId,
                operation.Wallet.Name,
                operation.OperationType,
                operation.Amount,
                operation.CurrencyCode,
                operation.Description,
                operation.CorrelationId,
                operation.CreatedAtUtc))
            .SingleOrDefaultAsync(cancellationToken);
    }

    private static LedgerOperationDto ToDto(LedgerOperation operation, string walletName)
    {
        return new LedgerOperationDto(
            operation.Id,
            operation.WalletId,
            walletName,
            operation.OperationType,
            operation.Amount,
            operation.CurrencyCode,
            operation.Description,
            operation.CorrelationId,
            operation.CreatedAtUtc);
    }
}
