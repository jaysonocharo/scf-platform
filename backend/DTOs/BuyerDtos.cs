using System.ComponentModel.DataAnnotations;

namespace ScfPlatform.Api.DTOs;

public record CreateCorporateBuyerRequest(
    [Required, MaxLength(200)] string CompanyName,
    [Required, MaxLength(20)] string KraPin,
    [Required, MaxLength(100)] string IndustrySector,
    [Range(1, 180)] int PaymentTermsDays = 30,
    [Range(-9999.99, 9999.99)] decimal AvgDelayDays = 0.00m,
    [Range(0, int.MaxValue)] int SettledCount = 0
);

public record UpdateCorporateBuyerRequest(
    [Required, MaxLength(200)] string CompanyName,
    [Required, MaxLength(20)] string KraPin,
    [Required, MaxLength(100)] string IndustrySector,
    [Range(1, 180)] int? PaymentTermsDays = null,
    [Range(-9999.99, 9999.99)] decimal? AvgDelayDays = null,
    [Range(0, int.MaxValue)] int? SettledCount = null
);

public record CorporateBuyerResponse(
    Guid BuyerId,
    string CompanyName,
    string KraPin,
    string IndustrySector,
    int PaymentTermsDays,
    decimal AvgDelayDays,
    int SettledCount,
    DateTimeOffset CreatedAt
);