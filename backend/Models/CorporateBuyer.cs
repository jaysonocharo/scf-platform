using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ScfPlatform.Api.Models;

[Table("corporate_buyers")]
public class CorporateBuyer
{
    [Key]
    [Column("buyer_id")]
    public Guid BuyerId { get; set; } = Guid.NewGuid();

    [Required]
    [MaxLength(200)]
    [Column("company_name")]
    public string CompanyName { get; set; } = string.Empty;

    [Required]
    [MaxLength(20)]
    [Column("kra_pin")]
    public string KraPin { get; set; } = string.Empty;

    [Required]
    [MaxLength(100)]
    [Column("industry_sector")]
    public string IndustrySector { get; set; } = string.Empty;

    [Column("payment_terms_days")]
    public int PaymentTermsDays { get; set; } = 30;

    [Column("avg_delay_days", TypeName = "numeric(6,2)")]
    public decimal AvgDelayDays { get; set; } = 0.00m;

    [Column("settled_count")]
    public int SettledCount { get; set; } = 0;

    [Column("created_at")]
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}