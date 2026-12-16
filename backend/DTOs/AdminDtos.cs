using System.ComponentModel.DataAnnotations;

namespace ScfPlatform.Api.DTOs;

public record UpdateKycStatusRequest(
    [Required] string KycStatus
);

public record UserSummaryResponse(
    Guid UserId,
    string Email,
    string FullName,
    string Role,
    string? KraPin,
    string KycStatus,
    DateTimeOffset CreatedAt
); // omitting PasswordHash from API output