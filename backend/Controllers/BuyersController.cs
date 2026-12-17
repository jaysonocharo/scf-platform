using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ScfPlatform.Api.Data;
using ScfPlatform.Api.DTOs;
using ScfPlatform.Api.Models;

namespace ScfPlatform.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class BuyersController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IEnumerable<CorporateBuyerResponse>>> GetBuyers(
        [FromQuery] string? sector,
        [FromQuery] string? search)
    {
        var query = db.CorporateBuyers.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(sector))
        {
            var trimmedSector = sector.Trim();
            query = query.Where(b => EF.Functions.ILike(b.IndustrySector, trimmedSector));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(b =>
                EF.Functions.ILike(b.CompanyName, pattern) ||
                EF.Functions.ILike(b.KraPin, pattern));
        }

        var buyers = await query
            .OrderBy(b => b.CompanyName)
            .Select(b => ToResponse(b))
            .ToListAsync();

        return Ok(buyers);
    }

    [HttpGet("{buyerId:guid}")]
    public async Task<ActionResult<CorporateBuyerResponse>> GetBuyerById(Guid buyerId)
    {
        var buyer = await db.CorporateBuyers
            .AsNoTracking()
            .SingleOrDefaultAsync(b => b.BuyerId == buyerId);

        if (buyer is null)
            return NotFound(new { error = "Corporate buyer not found." });

        return Ok(ToResponse(buyer));
    }

    [HttpPost]
    [Authorize(Roles = "ADMIN")]
    public async Task<ActionResult<CorporateBuyerResponse>> CreateBuyer(
        CreateCorporateBuyerRequest request)
    {
        var normalizedPin = request.KraPin.Trim().ToUpperInvariant();

        if (await db.CorporateBuyers.AnyAsync(b => b.KraPin == normalizedPin))
            return Conflict(new { error = "A corporate buyer with this KRA PIN already exists." });

        var buyer = new CorporateBuyer
        {
            CompanyName = request.CompanyName.Trim(),
            KraPin = normalizedPin,
            IndustrySector = request.IndustrySector.Trim(),
            AvgDelayDays = Math.Round(request.AvgDelayDays, 2),
            SettledCount = request.SettledCount
        };

        db.CorporateBuyers.Add(buyer);
        await db.SaveChangesAsync();

        return CreatedAtAction(
            nameof(GetBuyerById),
            new { buyerId = buyer.BuyerId },
            ToResponse(buyer));
    }

    [HttpPut("{buyerId:guid}")]
    [Authorize(Roles = "ADMIN")]
    public async Task<ActionResult<CorporateBuyerResponse>> UpdateBuyer(
        Guid buyerId,
        UpdateCorporateBuyerRequest request)
    {
        var buyer = await db.CorporateBuyers.SingleOrDefaultAsync(b => b.BuyerId == buyerId);
        if (buyer is null)
            return NotFound(new { error = "Corporate buyer not found." });

        var normalizedPin = request.KraPin.Trim().ToUpperInvariant();
        var pinTaken = await db.CorporateBuyers
            .AnyAsync(b => b.KraPin == normalizedPin && b.BuyerId != buyerId);

        if (pinTaken)
            return Conflict(new { error = "Another corporate buyer already uses this KRA PIN." });

        buyer.CompanyName = request.CompanyName.Trim();
        buyer.KraPin = normalizedPin;
        buyer.IndustrySector = request.IndustrySector.Trim();

        if (request.PaymentTermsDays.HasValue)
            buyer.PaymentTermsDays = request.PaymentTermsDays.Value;

        if (request.AvgDelayDays.HasValue)
            buyer.AvgDelayDays = Math.Round(request.AvgDelayDays.Value, 2);

        if (request.SettledCount.HasValue)
            buyer.SettledCount = request.SettledCount.Value;

        await db.SaveChangesAsync();

        return Ok(ToResponse(buyer));
    }

    private static CorporateBuyerResponse ToResponse(CorporateBuyer b) =>
        new(
            b.BuyerId,
            b.CompanyName,
            b.KraPin,
            b.IndustrySector,
            b.PaymentTermsDays,
            b.AvgDelayDays,
            b.SettledCount,
            b.CreatedAt);
}