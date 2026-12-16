using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ScfPlatform.Api.Data;
using ScfPlatform.Api.DTOs;

namespace ScfPlatform.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "ADMIN")]
public class AdminController(AppDbContext db) : ControllerBase
{
    private static readonly HashSet<string> AllowedKycStatuses =
        ["PENDING", "VERIFIED", "REJECTED"];

    [HttpGet("users")]
    public async Task<ActionResult<IEnumerable<UserSummaryResponse>>> GetUsers(
        [FromQuery] string? kycStatus,
        [FromQuery] string? role)
    {
        var query = db.Users.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(kycStatus))
        {
            var normalizedStatus = kycStatus.Trim().ToUpperInvariant();
            query = query.Where(u => u.KycStatus == normalizedStatus);
        }

        if (!string.IsNullOrWhiteSpace(role))
        {
            var normalizedRole = role.Trim().ToUpperInvariant();
            query = query.Where(u => u.Role == normalizedRole);
        }

        var users = await query
            .OrderByDescending(u => u.CreatedAt)
            .Select(u => new UserSummaryResponse(
                u.UserId,
                u.Email,
                u.FullName,
                u.Role,
                u.KraPin,
                u.KycStatus,
                u.CreatedAt))
            .ToListAsync();

        return Ok(users);
    }

    [HttpPatch("users/{userId:guid}/kyc")]
    public async Task<ActionResult<UserSummaryResponse>> UpdateKycStatus(
        Guid userId,
        UpdateKycStatusRequest request)
    {
        var normalizedStatus = request.KycStatus.Trim().ToUpperInvariant();
        if (!AllowedKycStatuses.Contains(normalizedStatus))
        {
            return BadRequest(new
            {
                error = "KycStatus must be PENDING, VERIFIED, or REJECTED."
            });
        }

        var user = await db.Users.SingleOrDefaultAsync(u => u.UserId == userId);
        if (user is null)
            return NotFound(new { error = "User not found." });

        if (user.Role == "ADMIN")
            return BadRequest(new { error = "Cannot modify KYC status of an ADMIN account." });

        user.KycStatus = normalizedStatus;
        await db.SaveChangesAsync();

        return Ok(new UserSummaryResponse(
            user.UserId,
            user.Email,
            user.FullName,
            user.Role,
            user.KraPin,
            user.KycStatus,
            user.CreatedAt));
    }
}