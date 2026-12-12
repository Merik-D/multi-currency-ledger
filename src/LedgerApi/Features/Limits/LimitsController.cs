using LedgerApi.Domain;
using LedgerApi.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LedgerApi.Features.Limits;

[ApiController]
[Route("api/limits")]
public sealed class LimitsController(AppDbContext dbContext) : ControllerBase
{
    private const decimal MaximumMonthlyLimit = 99999999999999.9999m;

    [HttpGet]
    [EndpointCatalogMetadata("Lists spending limits with their wallet details.", true)]
    public async Task<IActionResult> GetLimits(CancellationToken cancellationToken)
    {
        var limits = await dbContext.SpendingLimits
            .AsNoTracking()
            .OrderBy(limit => limit.Id)
            .Select(limit => new LimitResponseDto(
                limit.Id,
                limit.WalletId,
                limit.Wallet.Name,
                limit.Wallet.CurrencyCode,
                limit.MonthlyLimit,
                limit.IsActive,
                limit.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return Ok(limits);
    }

    [HttpPost]
    [EndpointCatalogMetadata("Creates a spending limit for an existing wallet.", true)]
    public async Task<IActionResult> CreateLimit(
        CreateLimitRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsValidMonthlyLimit(request.MonthlyLimit))
        {
            return BadRequest(new
            {
                error = "Monthly limit must be positive and have at most four decimal places."
            });
        }

        var wallet = await dbContext.Wallets
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == request.WalletId, cancellationToken);
        if (wallet is null)
        {
            return NotFound(new { error = "Wallet not found." });
        }

        var limit = new SpendingLimit
        {
            WalletId = wallet.Id,
            MonthlyLimit = request.MonthlyLimit,
            IsActive = true
        };

        dbContext.SpendingLimits.Add(limit);
        await dbContext.SaveChangesAsync(cancellationToken);

        return CreatedAtAction(
            nameof(GetLimits),
            value: ToResponse(limit, wallet));
    }

    [HttpPut("{id}")]
    [EndpointCatalogMetadata("Updates a spending limit.", true)]
    public async Task<IActionResult> UpdateLimit(
        int id,
        UpdateLimitRequest request,
        CancellationToken cancellationToken)
    {
        if (id < 1)
        {
            return BadRequest(new { error = "Limit id must be positive." });
        }

        if (!IsValidMonthlyLimit(request.MonthlyLimit))
        {
            return BadRequest(new
            {
                error = "Monthly limit must be positive and have at most four decimal places."
            });
        }

        var limit = await dbContext.SpendingLimits
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (limit is null)
        {
            return NotFound();
        }

        var wallet = await dbContext.Wallets
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == request.WalletId, cancellationToken);
        if (wallet is null)
        {
            return NotFound(new { error = "Wallet not found." });
        }

        limit.WalletId = wallet.Id;
        limit.MonthlyLimit = request.MonthlyLimit;
        limit.IsActive = request.IsActive!.Value;
        await dbContext.SaveChangesAsync(cancellationToken);

        return Ok(ToResponse(limit, wallet));
    }

    [HttpDelete("{id}")]
    [EndpointCatalogMetadata("Deletes a spending limit.", true)]
    public async Task<IActionResult> DeleteLimit(int id, CancellationToken cancellationToken)
    {
        if (id < 1)
        {
            return BadRequest(new { error = "Limit id must be positive." });
        }

        var limit = await dbContext.SpendingLimits
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (limit is null)
        {
            return NotFound();
        }

        dbContext.SpendingLimits.Remove(limit);
        await dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private static LimitResponseDto ToResponse(SpendingLimit limit, Wallet wallet)
    {
        return new LimitResponseDto(
            limit.Id,
            wallet.Id,
            wallet.Name,
            wallet.CurrencyCode,
            limit.MonthlyLimit,
            limit.IsActive,
            limit.CreatedAtUtc);
    }

    private static bool IsValidMonthlyLimit(decimal monthlyLimit)
    {
        return monthlyLimit > 0m
            && monthlyLimit <= MaximumMonthlyLimit
            && decimal.Round(monthlyLimit, 4) == monthlyLimit;
    }
}
