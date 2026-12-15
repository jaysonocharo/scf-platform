using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ScfPlatform.Api.Data;
using ScfPlatform.Api.DTOs;
using ScfPlatform.Api.Models;
using ScfPlatform.Api.Services;

namespace ScfPlatform.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController(
    AppDbContext db,
    IPasswordHasher<User> hasher,
    TokenService tokenService) : ControllerBase
{
    [HttpPost("register")]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var normalizedRole = request.Role.Trim().ToUpperInvariant();
        var normalizedPin = string.IsNullOrWhiteSpace(request.KraPin)
            ? null
            : request.KraPin.Trim().ToUpperInvariant();

        if (normalizedRole is not ("SME" or "INVESTOR"))
            return BadRequest(new { error = "Role must be either SME or INVESTOR." });

        if (await db.Users.AnyAsync(u => u.Email == normalizedEmail))
            return Conflict(new { error = "An account with this email already exists." });

        if (normalizedPin is not null && await db.Users.AnyAsync(u => u.KraPin == normalizedPin))
            return Conflict(new { error = "An account with this KRA PIN already exists." });

        await using var tx = await db.Database.BeginTransactionAsync();

        var user = new User
        {
            Email = normalizedEmail,
            FullName = request.FullName.Trim(),
            Role = normalizedRole,
            KraPin = normalizedPin,
            KycStatus = "PENDING"
        };
        user.PasswordHash = hasher.HashPassword(user, request.Password);

        db.Users.Add(user);

        if (normalizedRole == "INVESTOR")
        {
            db.LedgerAccounts.AddRange(
                new LedgerAccount { UserId = user.UserId, AccountType = "INVESTOR_AVAILABLE", Currency = "KES" },
                new LedgerAccount { UserId = user.UserId, AccountType = "INVESTOR_ESCROW", Currency = "KES" }
            );
        }
        else
        {
            db.LedgerAccounts.Add(
                new LedgerAccount { UserId = user.UserId, AccountType = "SME_PAYOUT", Currency = "KES" }
            );
        }

        await db.SaveChangesAsync();
        await tx.CommitAsync();

        var (token, expiresAt) = tokenService.CreateToken(user);
        return Created(string.Empty, new AuthResponse(
            token, expiresAt, user.UserId, user.Email, user.FullName, user.Role, user.KycStatus));
    }

    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == normalizedEmail);

        if (user is null)
            return Unauthorized(new { error = "Invalid email or password." });

        var verification = hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed)
            return Unauthorized(new { error = "Invalid email or password." });

        var (token, expiresAt) = tokenService.CreateToken(user);
        return Ok(new AuthResponse(
            token, expiresAt, user.UserId, user.Email, user.FullName, user.Role, user.KycStatus));
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdClaim, out var userId))
            return Unauthorized();

        var user = await db.Users
            .Include(u => u.LedgerAccounts)
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.UserId == userId);

        if (user is null)
            return NotFound();

        return Ok(new
        {
            user.UserId,
            user.Email,
            user.FullName,
            user.Role,
            user.KraPin,
            user.KycStatus,
            Accounts = user.LedgerAccounts.Select(a => new { a.AccountId, a.AccountType, a.Currency })
        });
    }

    [Authorize(Roles = "ADMIN")]
    [HttpGet("admin-check")]
    public IActionResult AdminCheck()
    {
        return Ok(new { message = "Admin RBAC verified.", email = User.FindFirstValue(ClaimTypes.Email) });
    }
}