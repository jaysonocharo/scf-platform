using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ScfPlatform.Api.Models;

[Table("invoices")]
public class Invoice
{
    [Key]
    [Column("invoice_id")]
    public Guid InvoiceId { get; set; } = Guid.NewGuid();

    [Required]
    [Column("sme_user_id")]
    public Guid SmeUserId { get; set; }

    [Required]
    [Column("buyer_id")]
    public Guid BuyerId { get; set; }

    [Required]
    [MaxLength(100)]
    [Column("invoice_number")]
    public string InvoiceNumber { get; set; } = string.Empty;

    [Column("face_value", TypeName = "numeric(14,2)")]
    public decimal FaceValue { get; set; }

    [Column("issue_date")]
    public DateOnly IssueDate { get; set; }

    [Column("due_date")]
    public DateOnly DueDate { get; set; }

    [Required]
    [StringLength(64, MinimumLength = 64)]
    [Column("etims_control_hash", TypeName = "character(64)")]
    public string EtimsControlHash { get; set; } = string.Empty;

    [Column("predicted_delay_days", TypeName = "numeric(6,2)")]
    public decimal? PredictedDelayDays { get; set; }

    [MaxLength(20)]
    [Column("risk_tier")]
    public string? RiskTier { get; set; }

    [Required]
    [MaxLength(30)]
    [Column("status")]
    public string Status { get; set; } = "DRAFT";

    [Column("settled_at")]
    public DateTimeOffset? SettledAt { get; set; }

    [Column("created_at")]
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    [ForeignKey(nameof(SmeUserId))]
    public User? SmeUser { get; set; }

    [ForeignKey(nameof(BuyerId))]
    public CorporateBuyer? Buyer { get; set; }
}