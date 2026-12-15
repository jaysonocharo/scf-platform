using System.ComponentModel.DataAnnotations;

namespace ScfPlatform.Api.DTOs;

public record RegisterRequest(
    [Required, EmailAddress] string Email,
    [Required, MinLength(8)] string Password,
    [Required, MaxLength(150)] string FullName,
    [Required] string Role,
    [MaxLength(20)] string? KraPin
);

public record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Password
);

public record AuthResponse(
    string Token,
    DateTimeOffset ExpiresAt,
    Guid UserId,
    string Email,
    string FullName,
    string Role,
    string KycStatus
);